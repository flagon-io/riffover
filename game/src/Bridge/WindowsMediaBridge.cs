#if WINDOWS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Control;

namespace Riffover.Bridge;

/// <summary>
/// Talks to whichever music app is playing through Windows' System Media Transport Controls
/// (SMTC). No app APIs, no logins: we read what Windows already shows in the media flyout and
/// send the same play/pause/skip commands your keyboard's media keys would.
///
/// Session choice, in order: the app the game has locked onto mid-song, the app pinned in
/// Settings, Windows' current session, the first session that's playing, any session at all.
///
/// Runs a small polling loop on a background thread and publishes immutable snapshots.
/// </summary>
public sealed class WindowsMediaBridge : IMediaBridge
{
    private const int PollIntervalMs = 50;
    private const int PropertiesEveryNPolls = 5;

    // Safety net: re-list sessions this often even if no SessionsChanged event arrives.
    private const int SessionRefreshPolls = 40;

    private readonly CancellationTokenSource _cts = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private volatile GlobalSystemMediaTransportControlsSession? _session;
    private volatile MediaSnapshot _current = MediaSnapshot.None;
    private volatile string? _lastError;
    private volatile string? _pinned;
    private volatile string? _locked;
    private volatile bool _sessionsDirty = true;
    private GlobalSystemMediaTransportControlsSession[] _sessions = Array.Empty<GlobalSystemMediaTransportControlsSession>();
    private volatile string[] _sessionAppIds = Array.Empty<string>();
    private Task? _loop;

    private string _sessionAppId = "";
    private string _title = "", _artist = "", _album = "";
    private double _lastDuration = -1;

    // Some apps publish a new track's timeline before its title/artist. After a duration
    // change, re-read metadata every poll for a while so a stale title is corrected fast.
    private const int FastPropsPolls = 40; // 2s at 50ms
    private int _fastPropsUntil = -1;

    private readonly TimelineCheck _timeline = new();

    public string Name => "Windows media controls";
    public bool IsAvailable => _manager != null;
    public string? LastError => _lastError;
    public MediaSnapshot Current => _current;
    public IReadOnlyList<string> SessionAppIds => _sessionAppIds;

    public string? PinnedAppId
    {
        get => _pinned;
        set => _pinned = string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public string? LockedAppId
    {
        get => _locked;
        set => _locked = string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public void Start()
    {
        PlayerApps.NameLookup ??= WindowsAppNames.Lookup;
        _loop ??= Task.Run(() => RunAsync(_cts.Token));
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.SessionsChanged += (_, _) => _sessionsDirty = true;
            _manager.CurrentSessionChanged += (_, _) => _sessionsDirty = true;
        }
        catch (Exception ex)
        {
            _lastError = $"Windows media controls unavailable: {ex.Message}";
            return;
        }

        var tick = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await PollOnceAsync(tick);
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
            }

            tick++;
            try
            {
                await Task.Delay(PollIntervalMs, ct);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private async Task PollOnceAsync(int tick)
    {
        if (_sessionsDirty || tick % SessionRefreshPolls == 0)
        {
            _sessionsDirty = false;
            _sessions = _manager!.GetSessions().ToArray();
            _sessionAppIds = _sessions.Select(s => s.SourceAppUserModelId ?? "").Where(id => id.Length > 0).Distinct().ToArray();
        }

        var session = SelectSession(out var missing);
        _session = session;

        if (session == null)
        {
            _current = MediaSnapshot.None;
            ResetTrack("");
            _lastError = missing != null
                ? $"{PlayerApps.DisplayName(missing)} isn't open (or hasn't played anything yet)."
                : "No music app is playing. Start a song in your music app.";
            return;
        }

        var appId = session.SourceAppUserModelId ?? "";
        if (appId != _sessionAppId)
        {
            ResetTrack(appId);
        }

        var timeline = session.GetTimelineProperties();
        var playback = session.GetPlaybackInfo();
        var duration = (timeline.EndTime - timeline.StartTime).TotalSeconds;

        // Track metadata is an async call, so don't hammer it. Refresh on a slow cadence,
        // or immediately when the duration changes (which almost always means a new track).
        var durationChanged = Math.Abs(duration - _lastDuration) > 0.5;
        if (durationChanged)
        {
            _fastPropsUntil = tick + FastPropsPolls;
        }

        if (durationChanged || tick <= _fastPropsUntil || tick % PropertiesEveryNPolls == 0 || _title.Length == 0)
        {
            var props = await session.TryGetMediaPropertiesAsync();
            _title = props?.Title ?? "";
            _artist = props?.Artist ?? "";
            _album = props?.AlbumTitle ?? "";
            _lastDuration = duration;
        }

        var state = MapState(playback?.PlaybackStatus);
        var position = timeline.Position.TotalSeconds;
        var timelineOk = _timeline.Update(
            $"{appId}\n{_artist}\n{_title}", state, position, duration, timeline.LastUpdatedTime, DateTimeOffset.UtcNow);

        _current = new MediaSnapshot(
            AppId: appId,
            Title: _title,
            Artist: _artist,
            Album: _album,
            State: state,
            PositionSec: position,
            DurationSec: duration,
            PositionUpdatedAt: timeline.LastUpdatedTime,
            CanSeek: playback?.Controls?.IsPlaybackPositionEnabled ?? false,
            TimelineOk: timelineOk);

        _lastError = null;
    }

    private void ResetTrack(string appId)
    {
        _sessionAppId = appId;
        _title = _artist = _album = "";
        _lastDuration = -1;
        _fastPropsUntil = -1;
    }

    /// <summary>Lock, then pin, then Windows' current session, then any playing, then any.</summary>
    private GlobalSystemMediaTransportControlsSession? SelectSession(out string? missing)
    {
        missing = null;
        var sessions = _sessions;

        foreach (var wanted in new[] { _locked, _pinned })
        {
            if (wanted == null)
            {
                continue;
            }

            var match = sessions.FirstOrDefault(s => string.Equals(s.SourceAppUserModelId, wanted, StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                missing = wanted;
            }

            return match;
        }

        var current = _manager!.GetCurrentSession();
        if (current != null)
        {
            return current;
        }

        foreach (var s in sessions)
        {
            try
            {
                if (s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    return s;
                }
            }
            catch (Exception)
            {
                // A session can close while we look at it.
            }
        }

        return sessions.FirstOrDefault();
    }

    private static PlaybackState MapState(GlobalSystemMediaTransportControlsSessionPlaybackStatus? status) => status switch
    {
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => PlaybackState.Playing,
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => PlaybackState.Paused,
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => PlaybackState.Stopped,
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed => PlaybackState.Stopped,
        _ => PlaybackState.Unknown,
    };

    public Task<bool> PlayAsync() => RunCommand(s => s.TryPlayAsync().AsTask());

    public Task<bool> PauseAsync() => RunCommand(s => s.TryPauseAsync().AsTask());

    public Task<bool> SeekAsync(double positionSec) =>
        RunCommand(s => s.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(positionSec).Ticks).AsTask());

    private const double AtTopSec = 3;

    public async Task<bool> RestartAsync()
    {
        var before = Current;
        if (!before.HasTrack)
        {
            return false;
        }

        bool SameTrack(MediaSnapshot s) =>
            s.HasTrack && s.AppId == before.AppId && s.Title == before.Title && s.Artist == before.Artist;
        bool AtTop(MediaSnapshot s) => s.EstimatePosition(DateTimeOffset.UtcNow) <= AtTopSec;

        // Many apps report seeking as unsupported, or accept it and ignore it, so check it landed.
        if (before.CanSeek && await SeekAsync(0)
            && await WaitForAsync(s => SameTrack(s) && AtTop(s), 1000))
        {
            return true;
        }

        if (!await RunCommand(s => s.TrySkipPreviousAsync().AsTask()))
        {
            return false;
        }

        // Most apps restart the song; some go to the previous track. Metadata can trail the
        // timeline, so wait for a change and then a moment more before deciding which happened.
        await WaitForAsync(s => !SameTrack(s) || AtTop(s), 1500);
        await Task.Delay(500);
        if (SameTrack(Current))
        {
            return AtTop(Current);
        }

        // Went back a track: Next returns to our song, from the top.
        if (!await RunCommand(s => s.TrySkipNextAsync().AsTask()))
        {
            return false;
        }

        return await WaitForAsync(s => SameTrack(s) && AtTop(s), 2500);
    }

    private async Task<bool> WaitForAsync(Func<MediaSnapshot, bool> condition, int timeoutMs)
    {
        var until = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < until)
        {
            if (condition(Current))
            {
                return true;
            }

            await Task.Delay(PollIntervalMs);
        }

        return condition(Current);
    }

    private Task<bool> RunCommand(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> command)
    {
        var session = _session;
        if (session == null)
        {
            return Task.FromResult(false);
        }

        // Hop off the Godot main thread; WinRT calls can block briefly.
        return Task.Run(async () =>
        {
            try
            {
                return await command(session);
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                return false;
            }
        });
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _loop?.Wait(500);
        }
        catch (AggregateException)
        {
            // Shutting down; nothing useful to do.
        }

        _cts.Dispose();
    }
}
#endif
