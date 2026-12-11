using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Riffover.Platform;

namespace Riffover.Bridge;

/// <summary>
/// Follows and controls the music app on macOS. macOS has no public now-playing API for other apps, so this asks players
/// directly with Apple events, through the scripting terms players share (<see cref="MacPlayers"/>): any running app
/// whose scripting dictionary has a player state, a position and a current track. Riffover keeps no list of apps.
///
/// A monitor (a JavaScript for Automation script under <c>/usr/bin/osascript</c>, running as long as the game does)
/// lists the players every second and reads each one the game may ask every 200 ms, one JSON line per read. Play, pause,
/// seek and skip each run a short osascript of their own.
///
/// macOS asks the player before Riffover may control an app (Privacy &amp; Security → Automation). The game never asks at
/// launch: it follows the players it's already allowed to, and <see cref="Engage"/> (called where the music app is
/// needed: STUDIO and the cue screen) shows macOS's dialog for the rest.
/// </summary>
public sealed class MacMediaBridge : IMediaBridge
{
    private const string Osascript = "/usr/bin/osascript";
    private const int RecheckSeconds = 5;

    /// <summary>A player that hasn't answered in this long is taken as hung: the monitor restarts without it.</summary>
    public const double HangSeconds = 3;

    /// <summary>How long a hung player is left out before the monitor asks it again.</summary>
    public const double BenchSeconds = 30;

    /// <summary>Each player's process, by bundle id, for the recorder (<see cref="Audio.MacAudioRecorder"/>).</summary>
    private static readonly ConcurrentDictionary<string, int> Pids = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each player's name as macOS shows it, by bundle id, for <see cref="PlayerApps"/>.</summary>
    private static readonly ConcurrentDictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);

    private readonly CancellationTokenSource _cts = new();
    private readonly TimelineCheck _timeline = new();
    private readonly Dictionary<string, DateTimeOffset> _startedPlaying = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _wasPlaying = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (AutomationConsent Consent, DateTimeOffset At)> _consent = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _allowedFile = Path.Combine(Path.GetTempPath(), $"riffover-players-{Environment.ProcessId}.txt");
    private readonly object _gate = new();
    private volatile HashSet<string> _allowed = new(StringComparer.OrdinalIgnoreCase);
    private Task? _loop;
    private Process? _monitor;
    private volatile bool _running;
    private volatile MediaSnapshot _current = MediaSnapshot.None;
    private volatile string? _lastError;
    private volatile string? _pinned;
    private volatile string? _locked;
    private volatile string[] _appIds = Array.Empty<string>();
    private volatile string? _following;
    private volatile IReadOnlyList<MacPlayer> _players = Array.Empty<MacPlayer>();
    private int _asking;
    private volatile string? _askingId;
    private long _askingSince;
    private volatile bool _restartNow;

    /// <summary>Players that stopped answering, and until when they're left out.</summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _benched = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>A player's process, or null. Set once the bridge has seen the player.</summary>
    public static int? ProcessOf(string? appId) => appId != null && Pids.TryGetValue(appId, out var pid) ? pid : null;

    public string Name => "macOS players (Apple events)";
    public bool IsAvailable => _running;
    public string? LastError => _lastError;
    public MediaSnapshot Current => _current;
    public IReadOnlyList<string> SessionAppIds => _appIds;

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
        PlayerApps.NameLookup ??= id => Names.TryGetValue(id, out var name) ? name : null;
        WriteAllowed();
        _loop ??= Task.Run(() => RunAsync(_cts.Token));
    }

    /// <summary>
    /// The music app is needed now (STUDIO, a cue screen): ask macOS, once per app, to let Riffover control the players
    /// it hasn't been allowed to yet. The dialog is macOS's; this waits for it off the main thread.
    /// </summary>
    public void Engage()
    {
        if (Interlocked.Exchange(ref _asking, 1) == 1)
        {
            return;
        }

        var toAsk = _players.Where(p => _consent.TryGetValue(p.Id, out var c) && c.Consent == AutomationConsent.NotAsked).ToList();
        if (toAsk.Count == 0)
        {
            Interlocked.Exchange(ref _asking, 0);
            return;
        }

        Task.Run(() =>
        {
            try
            {
                foreach (var p in toAsk)
                {
                    Note(p.Id, MacAutomation.Check(p.Id, askIfNeeded: true));
                }
            }
            finally
            {
                Interlocked.Exchange(ref _asking, 0);
            }
        });
    }

    // ---- The monitor ------------------------------------------------------------------------------------------------

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var started = DateTimeOffset.UtcNow;
            var error = await RunMonitorOnceAsync(ct);
            _running = false;
            _current = MediaSnapshot.None;
            if (ct.IsCancellationRequested)
            {
                break;
            }

            if (_restartNow)
            {
                _restartNow = false; // a hung player: straight back without it (its error is already set)
                continue;
            }

            _lastError = string.IsNullOrWhiteSpace(error) ? "Lost touch with the music apps; trying again." : $"Can't follow the music app: {error}";
            // Quickly back after a hiccup, slowly if it keeps failing at once.
            var wait = DateTimeOffset.UtcNow - started < TimeSpan.FromSeconds(5) ? 10_000 : 1_000;
            try
            {
                await Task.Delay(wait, ct);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>Runs the monitor until it exits; its last error line, if any.</summary>
    private async Task<string?> RunMonitorOnceAsync(CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Osascript)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in new[] { "-l", "JavaScript", "-e", MonitorScript, _allowedFile })
        {
            psi.ArgumentList.Add(arg);
        }

        string? lastError = null;
        try
        {
            using var process = Process.Start(psi) ?? throw new InvalidOperationException("osascript didn't start");
            _monitor = process;
            process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    lastError = e.Data.Trim();
                }
            };
            process.BeginErrorReadLine();
            using var stop = ct.Register(() => Kill(process));
            _askingId = null;
            using var watch = new CancellationTokenSource();
            var watchdog = Task.Run(() => WatchForHangAsync(process, watch.Token));
            try
            {
                while (await process.StandardOutput.ReadLineAsync(ct) is { } line)
                {
                    if (MacPlayers.AskingOf(line) is { } asking)
                    {
                        Interlocked.Exchange(ref _askingSince, Stopwatch.GetTimestamp());
                        _askingId = asking;
                    }
                    else if (MacPlayers.Parse(line) is { } tick)
                    {
                        _askingId = null;
                        _running = true;
                        OnTick(tick, DateTimeOffset.UtcNow);
                    }
                }
            }
            finally
            {
                watch.Cancel();
                await watchdog;
            }

            await process.WaitForExitAsync(CancellationToken.None);
            return lastError;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
        finally
        {
            _monitor = null;
        }
    }

    /// <summary>
    /// Watches the monitor while it asks a player: one that hasn't answered in <see cref="HangSeconds"/> (a hung app;
    /// Apple events wait up to two minutes) is left out for <see cref="BenchSeconds"/>, and the monitor restarts without
    /// it, so the other players are still followed.
    /// </summary>
    private async Task WatchForHangAsync(Process process, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(250, ct);
            }
            catch (TaskCanceledException)
            {
                return;
            }

            if (_askingId is not { } id || Stopwatch.GetElapsedTime(Interlocked.Read(ref _askingSince)).TotalSeconds < HangSeconds)
            {
                continue;
            }

            _benched[id] = DateTimeOffset.UtcNow.AddSeconds(BenchSeconds);
            _askingId = null;
            WriteAllowed();
            if (string.Equals(_following, id, StringComparison.OrdinalIgnoreCase))
            {
                _current = MediaSnapshot.None;
            }

            _lastError = $"{PlayerApps.DisplayName(id)} isn't answering. Riffover tries it again in half a minute.";
            _restartNow = true;
            Kill(process);
            return;
        }
    }

    private void OnTick(MacTick tick, DateTimeOffset now)
    {
        foreach (var (id, until) in _benched)
        {
            if (now >= until && _benched.TryRemove(id, out _))
            {
                WriteAllowed(); // back on the list: the next read asks it again
            }
        }

        _players = tick.Players;
        _appIds = tick.Players.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var p in tick.Players)
        {
            Pids[p.Id] = p.Pid;
            if (!Names.TryGetValue(p.Id, out var known) || known != p.Name)
            {
                Names[p.Id] = p.Name;
                PlayerApps.ClearCache();
            }

            // Whether the game may ask it: checked without asking (never a dialog), again every few seconds until allowed,
            // since the player can turn it on in System Settings meanwhile.
            if (!_consent.TryGetValue(p.Id, out var c) || c.Consent != AutomationConsent.Granted && now - c.At > TimeSpan.FromSeconds(RecheckSeconds))
            {
                Note(p.Id, MacAutomation.Check(p.Id, askIfNeeded: false));
            }
        }

        var allowed = _allowed;
        var players = tick.Players.Where(p => allowed.Contains(p.Id))
            .Select(p => (AppId: p.Id, Playing: tick.States.TryGetValue(p.Id, out var s) && MacPlayers.StateOf(s.State) == PlaybackState.Playing))
            .ToList();
        foreach (var (id, playing) in players)
        {
            if (playing && !_wasPlaying.GetValueOrDefault(id))
            {
                _startedPlaying[id] = now;
            }

            _wasPlaying[id] = playing;
        }

        var appId = Mpris.Choose(players, _startedPlaying, _locked, _pinned, out var missing);
        _following = appId;
        if (appId == null)
        {
            _current = MediaSnapshot.None;
            _lastError = WhyNone(tick.Players, missing);
            return;
        }

        if (_benched.ContainsKey(appId))
        {
            _current = MediaSnapshot.None;
            _lastError = $"{PlayerApps.DisplayName(appId)} isn't answering. Riffover tries it again in half a minute.";
            return;
        }

        if (!tick.States.TryGetValue(appId, out var state))
        {
            return; // allowed since the monitor last read: its state comes with the next line
        }

        if (state.Error != null)
        {
            _current = MediaSnapshot.None;
            _lastError = MacPlayers.ErrorText(PlayerApps.DisplayName(appId), state.Error);
            return;
        }

        var timelineOk = _timeline.Update($"{appId}\n{state.Artist}\n{state.Title}", MacPlayers.StateOf(state.State),
            state.Position, MacPlayers.Seconds(state.Duration), now, now);
        _current = MacPlayers.ToSnapshot(appId, state, now, timelineOk);
        _lastError = null;
    }

    /// <summary>Why no player is followed: the pinned or locked one isn't open, none is allowed yet, or none is open.</summary>
    private string WhyNone(IReadOnlyList<MacPlayer> open, string? missing)
    {
        if (missing != null)
        {
            var name = PlayerApps.DisplayName(missing);
            return open.Any(p => string.Equals(p.Id, missing, StringComparison.OrdinalIgnoreCase))
                ? WhyNotAllowed(missing, name)
                : $"{name} isn't open (or hasn't played anything yet).";
        }

        if (open.Count == 0)
        {
            return "No music app is open. Start a song in your music app.";
        }

        var first = open[0];
        return WhyNotAllowed(first.Id, first.Name);
    }

    private string WhyNotAllowed(string id, string name) =>
        _consent.TryGetValue(id, out var c) && c.Consent == AutomationConsent.Denied
            ? MacPlayers.ErrorText(name, "-1743")
            : $"Riffover needs your OK to follow {name}: choose OK when macOS asks (in STUDIO).";

    /// <summary>Records what macOS said about an app (from the monitor's thread or the consent dialog's).</summary>
    private void Note(string id, AutomationConsent consent)
    {
        lock (_gate)
        {
            _consent[id] = (consent, DateTimeOffset.UtcNow);
            var allowed = new HashSet<string>(_allowed, StringComparer.OrdinalIgnoreCase);
            var changed = consent == AutomationConsent.Granted ? allowed.Add(id) : consent == AutomationConsent.Denied && allowed.Remove(id);
            if (changed)
            {
                _allowed = allowed;
                WriteAllowed();
            }
        }
    }

    /// <summary>The players the monitor may ask, one bundle id a line: it rereads the file on every read.</summary>
    private void WriteAllowed()
    {
        try
        {
            var tmp = _allowedFile + ".tmp";
            File.WriteAllText(tmp, string.Join('\n', _allowed.Where(id => !_benched.ContainsKey(id))));
            File.Move(tmp, _allowedFile, overwrite: true);
        }
        catch (IOException ex)
        {
            _lastError = $"Can't follow the music app: {ex.Message}";
        }
    }

    // ---- Controls ---------------------------------------------------------------------------------------------------

    public Task<bool> PlayAsync() => Command("play");

    public Task<bool> PauseAsync() => Command("pause");

    public Task<bool> SeekAsync(double positionSec) => Command("seek", Math.Max(0, positionSec).ToString("0.###", CultureInfo.InvariantCulture));

    public Task<bool> RestartAsync() =>
        MediaRestart.RunAsync(() => _current, SeekAsync, () => Command("previous"), () => Command("next"));

    private Task<bool> Command(string verb, string value = "")
    {
        var appId = _following;
        if (appId == null || !_allowed.Contains(appId))
        {
            return Task.FromResult(false);
        }

        return Task.Run(async () =>
        {
            var psi = new ProcessStartInfo(Osascript)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var arg in new[] { "-l", "JavaScript", "-e", CommandScript, appId, verb, value })
            {
                psi.ArgumentList.Add(arg);
            }

            try
            {
                using var process = Process.Start(psi);
                if (process == null)
                {
                    return false;
                }

                var error = process.StandardError.ReadToEndAsync();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    Kill(process);
                    _lastError = $"{PlayerApps.DisplayName(appId)} didn't answer.";
                    return false;
                }

                if (process.ExitCode != 0)
                {
                    _lastError = MacPlayers.ErrorText(PlayerApps.DisplayName(appId), (await error).Trim());
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                return false;
            }
        });
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
        catch (Exception)
        {
            // Already gone.
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        if (_monitor is { } monitor)
        {
            Kill(monitor);
        }

        try
        {
            _loop?.Wait(1000);
        }
        catch (AggregateException)
        {
            // Shutting down.
        }

        try
        {
            File.Delete(_allowedFile);
        }
        catch (IOException)
        {
            // A temp file; macOS clears it eventually.
        }

        _cts.Dispose();
    }

    // ---- The scripts ------------------------------------------------------------------------------------------------

    /// <summary>The monitor (mac-monitor.js, embedded): see the file for what it prints.</summary>
    private static readonly string MonitorScript = Embedded("mac-monitor.js");

    /// <summary>One command to one player (mac-command.js, embedded): argv is its bundle id, the verb and, for seek, the seconds.</summary>
    private static readonly string CommandScript = Embedded("mac-command.js");

    private static string Embedded(string name)
    {
        using var stream = typeof(MacMediaBridge).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} isn't embedded in the game");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
