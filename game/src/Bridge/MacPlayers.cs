using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Riffover.Bridge;

/// <summary>A running app whose scripting dictionary has a player (player state, player position, current track).</summary>
/// <param name="Id">Its bundle id ("com.example.player"): the app id the game keys settings on.</param>
/// <param name="Name">Its name as macOS shows it.</param>
public sealed record MacPlayer(string Id, string Name, int Pid);

/// <summary>What one player said when asked: its state and track, or why it couldn't be asked.</summary>
/// <param name="State">"playing", "paused", "stopped" (or "fast forwarding", "rewinding").</param>
/// <param name="Position">Seconds into the track.</param>
/// <param name="Duration">The track's length as the app gives it: seconds in most apps, milliseconds in some.</param>
/// <param name="Error">Set when asking failed (no permission, the app quit); the rest is empty then.</param>
public sealed record MacPlayerState(string State, double Position, double Duration, string Title, string Artist, string Album, string? Error = null);

/// <summary>One line from the monitor: every player that's running, and the state of each one the game may ask.</summary>
public sealed record MacTick(IReadOnlyList<MacPlayer> Players, IReadOnlyDictionary<string, MacPlayerState> States);

/// <summary>
/// The parts of following a macOS music app that need no Mac: reading the monitor's lines (<see cref="MacMediaBridge"/>
/// runs it), and turning a player's state into a <see cref="MediaSnapshot"/>. Choosing the player is
/// <see cref="Mpris.Choose"/>, the same rules as on Linux. No Godot: unit tested.
///
/// macOS has no public now-playing API for other apps, so the game asks players directly with Apple events, through the
/// scripting terms players share (player state, player position, current track's name, artist, album and duration;
/// play, pause, next track, previous track). Riffover keeps no list of apps: a player is any running app whose
/// scripting dictionary has those terms.
/// </summary>
public static class MacPlayers
{
    /// <summary>
    /// Lengths above this are milliseconds: no song is ten hours long, and a song of more than 36 seconds given in
    /// milliseconds is above it. (Some players give milliseconds, most give seconds.)
    /// </summary>
    public const double MillisecondsAbove = 36_000;

    /// <summary>A monitor line, or null for one that isn't (a warning osascript printed, a half line).</summary>
    public static MacTick? Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || line[0] != '{')
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            var players = new List<MacPlayer>();
            if (root.TryGetProperty("players", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in list.EnumerateArray())
                {
                    var id = Str(p, "id");
                    if (id.Length > 0)
                    {
                        players.Add(new MacPlayer(id, Str(p, "name") is { Length: > 0 } n ? n : id, (int)Num(p, "pid")));
                    }
                }
            }

            var states = new Dictionary<string, MacPlayerState>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("states", out var map) && map.ValueKind == JsonValueKind.Object)
            {
                foreach (var s in map.EnumerateObject())
                {
                    var v = s.Value;
                    states[s.Name] = Str(v, "error") is { Length: > 0 } error
                        ? new MacPlayerState("", 0, 0, "", "", "", error)
                        : new MacPlayerState(Str(v, "state"), Num(v, "pos"), Num(v, "dur"), Str(v, "title"), Str(v, "artist"), Str(v, "album"));
                }
            }

            return new MacTick(players, states);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The player a monitor line says it's about to ask (<c>{"asking": id}</c>), or null for any other line.</summary>
    public static string? AskingOf(string line)
    {
        if (!line.StartsWith("{\"asking\"", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            return Str(doc.RootElement, "asking") is { Length: > 0 } id ? id : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static PlaybackState StateOf(string state) => state.ToLowerInvariant() switch
    {
        "playing" or "fast forwarding" or "rewinding" => PlaybackState.Playing,
        "paused" => PlaybackState.Paused,
        "stopped" => PlaybackState.Stopped,
        _ => PlaybackState.Unknown,
    };

    /// <summary>A track's length in seconds, from what the app gave (seconds or milliseconds).</summary>
    public static double Seconds(double duration) => duration > MillisecondsAbove ? duration / 1000 : Math.Max(0, duration);

    /// <summary>The snapshot the game reads. Players are read live, so the position is as of <paramref name="readAt"/>.</summary>
    public static MediaSnapshot ToSnapshot(string appId, MacPlayerState s, DateTimeOffset readAt, bool timelineOk = true) => new(
        AppId: appId,
        Title: s.Title,
        Artist: s.Artist,
        Album: s.Album,
        State: StateOf(s.State),
        PositionSec: Math.Max(0, s.Position),
        DurationSec: Seconds(s.Duration),
        PositionUpdatedAt: readAt,
        CanSeek: true, // every player with these terms can set its position; RestartAsync checks it landed
        TimelineOk: timelineOk);

    /// <summary>
    /// What to tell the player about an Apple event error. -1743: the player said no to Riffover in Privacy &amp;
    /// Security → Automation. -600 and -609: it quit. Anything else as it came.
    /// </summary>
    public static string ErrorText(string appName, string error)
    {
        if (error.Contains("-1743", StringComparison.Ordinal) || error.Contains("Not authorized", StringComparison.OrdinalIgnoreCase))
        {
            return $"Riffover isn't allowed to control {appName}. Turn it on in System Settings → Privacy & Security → Automation → Riffover.";
        }

        if (error.Contains("-600", StringComparison.Ordinal) || error.Contains("-609", StringComparison.Ordinal))
        {
            return $"{appName} isn't open.";
        }

        return $"{appName}: {error}";
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static double Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
}
