using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tmds.DBus.Protocol;

namespace Riffover.Bridge;

/// <summary>
/// Follows and controls the music app on Linux through MPRIS: the D-Bus interface Linux players publish for the desktop's
/// media keys and now-playing widgets (Spotify, browsers, Rhythmbox, VLC, Elisa, Strawberry and most others). Like the
/// Windows bridge, no app-specific APIs or logins.
///
/// A background loop lists the players every second (and whether each is playing), and reads the followed player's
/// properties every 100 ms; MPRIS positions are read live, so each snapshot's position is as of that read. Choosing the
/// player, mapping its properties and the rest is in <see cref="Mpris"/>.
/// </summary>
public sealed class MprisMediaBridge : IMediaBridge
{
    private const string MprisPath = "/org/mpris/MediaPlayer2";
    private const string PlayerInterface = "org.mpris.MediaPlayer2.Player";
    private const string RootInterface = "org.mpris.MediaPlayer2";
    private const string Properties = "org.freedesktop.DBus.Properties";
    private const int PollMs = 100;
    private const int ListEveryPolls = 10;

    /// <summary>Each player's process, by app id, for the recorder (<see cref="Audio.PulseRecorder"/>) to find its audio.</summary>
    private static readonly ConcurrentDictionary<string, int> Pids = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each player's own name (its MPRIS Identity: "Spotify", "Firefox"), by app id, for <see cref="PlayerApps"/>.</summary>
    private static readonly ConcurrentDictionary<string, string> Identities = new(StringComparer.OrdinalIgnoreCase);

    private readonly CancellationTokenSource _cts = new();
    private readonly TimelineCheck _timeline = new();
    private readonly Dictionary<string, DateTimeOffset> _startedPlaying = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _wasPlaying = new();
    private DBusConnection? _bus;
    private Task? _loop;
    private volatile MediaSnapshot _current = MediaSnapshot.None;
    private volatile string? _lastError;
    private volatile string? _pinned;
    private volatile string? _locked;
    private volatile string[] _appIds = Array.Empty<string>();
    private volatile string? _busName;
    private volatile string _trackId = "";
    private List<(string Bus, string AppId, bool Playing)> _players = new();

    /// <summary>The process that owns a player's bus name, or null. Set once the bridge has seen the player.</summary>
    public static int? ProcessOf(string? appId) => appId != null && Pids.TryGetValue(appId, out var pid) ? pid : null;

    public string Name => "MPRIS (D-Bus media players)";
    public bool IsAvailable => _bus != null;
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
        PlayerApps.NameLookup ??= id => Identities.TryGetValue(id, out var name) ? name : null;
        _loop ??= Task.Run(() => RunAsync(_cts.Token));
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            var address = DBusAddress.Session ?? throw new InvalidOperationException("no D-Bus session bus (DBUS_SESSION_BUS_ADDRESS isn't set)");
            var bus = new DBusConnection(address);
            await bus.ConnectAsync();
            _bus = bus;
        }
        catch (Exception ex)
        {
            _lastError = $"Can't reach the desktop's media players (D-Bus): {ex.Message}";
            return;
        }

        var tick = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await PollOnceAsync(tick);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _lastError = ex.Message;
            }

            tick++;
            try
            {
                await Task.Delay(PollMs, ct);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private async Task PollOnceAsync(int tick)
    {
        var bus = _bus!;
        if (tick % ListEveryPolls == 0)
        {
            await ListPlayersAsync(bus);
        }

        var players = _players;
        var byApp = players.GroupBy(p => p.AppId, StringComparer.OrdinalIgnoreCase).Select(g => (AppId: g.Key, Playing: g.Any(p => p.Playing))).ToList();
        var appId = Mpris.Choose(byApp, _startedPlaying, _locked, _pinned, out var missing);
        if (appId == null)
        {
            _busName = null;
            _current = MediaSnapshot.None;
            _lastError = missing != null
                ? $"{PlayerApps.DisplayName(missing)} isn't open (or hasn't played anything yet)."
                : "No music app is playing. Start a song in your music app.";
            return;
        }

        // An app with more than one player (browser windows): the one that's playing.
        var busName = players.Where(p => string.Equals(p.AppId, appId, StringComparison.OrdinalIgnoreCase)).OrderByDescending(p => p.Playing).First().Bus;
        _busName = busName;

        MprisState state;
        try
        {
            state = await ReadStateAsync(bus, busName);
        }
        catch (DBusErrorReplyException)
        {
            _players = players.Where(p => p.Bus != busName).ToList(); // it closed between lists
            return;
        }

        var now = DateTimeOffset.UtcNow;
        _trackId = state.TrackId;
        var playing = Mpris.StateOf(state.Status) == PlaybackState.Playing;
        NotePlaying(appId, playing, now);
        var timelineOk = _timeline.Update($"{appId}\n{string.Join(", ", state.Artists)}\n{state.Title}", Mpris.StateOf(state.Status),
            state.PositionUs / 1e6, state.LengthUs / 1e6, now, now);
        _current = Mpris.ToSnapshot(appId, state, now, timelineOk);
        _lastError = null;
    }

    private void NotePlaying(string appId, bool playing, DateTimeOffset now)
    {
        if (playing && !_wasPlaying.GetValueOrDefault(appId))
        {
            _startedPlaying[appId] = now;
        }

        _wasPlaying[appId] = playing;
    }

    /// <summary>Every MPRIS player on the bus, whether each is playing, and (once each) its name and process.</summary>
    private async Task ListPlayersAsync(DBusConnection bus)
    {
        var names = await bus.ListServicesAsync();
        var list = new List<(string Bus, string AppId, bool Playing)>();
        var now = DateTimeOffset.UtcNow;
        foreach (var name in names)
        {
            if (Mpris.AppIdOf(name) is not { } appId)
            {
                continue;
            }

            try
            {
                var status = (await GetPropertyAsync(bus, name, PlayerInterface, "PlaybackStatus")).GetString();
                var playing = status == "Playing";
                list.Add((name, appId, playing));
                NotePlaying(appId, playing || list.Any(p => p.AppId == appId && p.Playing), now);
                if (!Identities.ContainsKey(appId) && (await GetPropertyAsync(bus, name, RootInterface, "Identity")).GetString() is { Length: > 0 } identity)
                {
                    Identities[appId] = identity;
                    PlayerApps.ClearCache();
                }

                if (!Pids.ContainsKey(appId))
                {
                    Pids[appId] = (int)await CallAsync(bus, "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "GetConnectionUnixProcessID", "s",
                        (ref MessageWriter w) => w.WriteString(name), (m, _) => m.GetBodyReader().ReadUInt32());
                }
            }
            catch (DBusErrorReplyException)
            {
                // A player that's closing, or one that doesn't implement the whole interface.
            }
        }

        _players = list;
        _appIds = list.Select(p => p.AppId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static async Task<MprisState> ReadStateAsync(DBusConnection bus, string busName)
    {
        var props = await CallAsync(bus, busName, MprisPath, Properties, "GetAll", "s", (ref MessageWriter w) => w.WriteString(PlayerInterface),
            (m, _) => m.GetBodyReader().ReadDictionaryOfStringToVariantValue());
        var meta = props.TryGetValue("Metadata", out var md) ? Unwrap(md) : default;
        Dictionary<string, VariantValue> metadata = meta.Type == VariantValueType.Dictionary ? meta.GetDictionary<string, VariantValue>() : new();

        // Some players leave Position out of GetAll; ask for it on its own then.
        var position = props.TryGetValue("Position", out var p) ? Long(p) : Long(await GetPropertyAsync(bus, busName, PlayerInterface, "Position"));
        return new MprisState(
            Status: Str(props, "PlaybackStatus"),
            Title: Str(metadata, "xesam:title"),
            Artists: Strings(metadata, "xesam:artist"),
            Album: Str(metadata, "xesam:album"),
            LengthUs: metadata.TryGetValue("mpris:length", out var len) ? Long(len) : 0,
            PositionUs: position,
            CanSeek: Bool(props, "CanSeek"),
            CanControl: !props.ContainsKey("CanControl") || Bool(props, "CanControl"),
            TrackId: metadata.TryGetValue("mpris:trackid", out var tid) ? TrackIdOf(tid) : "");
    }

    private static Task<VariantValue> GetPropertyAsync(DBusConnection bus, string busName, string iface, string property) =>
        CallAsync(bus, busName, MprisPath, Properties, "Get", "ss", (ref MessageWriter w) =>
        {
            w.WriteString(iface);
            w.WriteString(property);
        }, (m, _) => Unwrap(m.GetBodyReader().ReadVariantValue()));

    private static Task<T> CallAsync<T>(DBusConnection bus, string destination, string path, string iface, string member, string? signature,
        WriteArgs? write, MessageValueReader<T> read)
    {
        var writer = bus.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(destination, path, iface, member, signature, MessageFlags.None);
            write?.Invoke(ref writer);
            return bus.CallMethodAsync(writer.CreateMessage(), read);
        }
        finally
        {
            writer.Dispose();
        }
    }

    private static Task CallAsync(DBusConnection bus, string destination, string member, string? signature = null, WriteArgs? write = null)
    {
        var writer = bus.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(destination, MprisPath, PlayerInterface, member, signature, MessageFlags.None);
            write?.Invoke(ref writer);
            return bus.CallMethodAsync(writer.CreateMessage());
        }
        finally
        {
            writer.Dispose();
        }
    }

    // ---- Reading variants -------------------------------------------------------------------------------------------

    private static VariantValue Unwrap(VariantValue v)
    {
        while (v.Type == VariantValueType.Variant)
        {
            v = v.GetVariantValue();
        }

        return v;
    }

    private static long Long(VariantValue v)
    {
        v = Unwrap(v);
        return v.Type switch
        {
            VariantValueType.Int64 => v.GetInt64(),
            VariantValueType.UInt64 => (long)Math.Min(v.GetUInt64(), long.MaxValue),
            VariantValueType.Int32 => v.GetInt32(),
            VariantValueType.UInt32 => v.GetUInt32(),
            VariantValueType.Int16 => v.GetInt16(),
            VariantValueType.UInt16 => v.GetUInt16(),
            VariantValueType.Double => (long)v.GetDouble(),
            _ => 0,
        };
    }

    private static string Str(Dictionary<string, VariantValue> d, string key)
    {
        if (!d.TryGetValue(key, out var v))
        {
            return "";
        }

        v = Unwrap(v);
        return v.Type is VariantValueType.String or VariantValueType.ObjectPath ? v.Type == VariantValueType.String ? v.GetString() : v.GetObjectPathAsString() : "";
    }

    private static bool Bool(Dictionary<string, VariantValue> d, string key) =>
        d.TryGetValue(key, out var v) && Unwrap(v) is { Type: VariantValueType.Bool } b && b.GetBool();

    /// <summary>xesam:artist is a list of names; a few players send one string instead.</summary>
    private static IReadOnlyList<string> Strings(Dictionary<string, VariantValue> d, string key)
    {
        if (!d.TryGetValue(key, out var v))
        {
            return Array.Empty<string>();
        }

        v = Unwrap(v);
        if (v.Type == VariantValueType.String)
        {
            return new[] { v.GetString() };
        }

        if (v.Type != VariantValueType.Array)
        {
            return Array.Empty<string>();
        }

        var list = new List<string>();
        for (var i = 0; i < v.Count; i++)
        {
            if (Unwrap(v.GetItem(i)) is { Type: VariantValueType.String } s)
            {
                list.Add(s.GetString());
            }
        }

        return list;
    }

    private static string TrackIdOf(VariantValue v)
    {
        v = Unwrap(v);
        return v.Type switch
        {
            VariantValueType.ObjectPath => v.GetObjectPathAsString(),
            VariantValueType.String => v.GetString(), // not to spec, but some players do
            _ => "",
        };
    }

    // ---- Controls ---------------------------------------------------------------------------------------------------

    public Task<bool> PlayAsync() => Command("Play");

    public Task<bool> PauseAsync() => Command("Pause");

    public Task<bool> SeekAsync(double positionSec)
    {
        var track = _trackId;
        var us = (long)Math.Round(Math.Max(0, positionSec) * 1e6);
        if (track.Length > 0 && track != Mpris.NoTrack && track.StartsWith('/'))
        {
            return Command("SetPosition", "ox", (ref MessageWriter w) =>
            {
                w.WriteObjectPath(track);
                w.WriteInt64(us);
            });
        }

        // No track id to SetPosition on: a relative Seek from where it is now.
        var offset = us - (long)Math.Round(_current.EstimatePosition(DateTimeOffset.UtcNow) * 1e6);
        return Command("Seek", "x", (ref MessageWriter w) => w.WriteInt64(offset));
    }

    public Task<bool> RestartAsync() =>
        MediaRestart.RunAsync(() => _current, SeekAsync, () => Command("Previous"), () => Command("Next"));

    private Task<bool> Command(string member, string? signature = null, WriteArgs? write = null)
    {
        var bus = _bus;
        var busName = _busName;
        if (bus == null || busName == null)
        {
            return Task.FromResult(false);
        }

        return Task.Run(async () =>
        {
            try
            {
                await CallAsync(bus, busName, member, signature, write);
                return true;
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
            // Shutting down.
        }

        _bus?.Dispose();
        _cts.Dispose();
    }

    /// <summary>Writes a method call's arguments.</summary>
    private delegate void WriteArgs(ref MessageWriter w);
}
