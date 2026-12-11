using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Riffover.Bridge;

/// <summary>One MPRIS player's state, as read from its <c>org.mpris.MediaPlayer2.Player</c> properties. Times in microseconds, as MPRIS gives them.</summary>
public sealed record MprisState(
    string Status,
    string Title,
    IReadOnlyList<string> Artists,
    string Album,
    long LengthUs,
    long PositionUs,
    bool CanSeek,
    bool CanControl,
    string TrackId);

/// <summary>
/// The parts of following a Linux music app (MPRIS, the D-Bus media interface Linux players share) that need no D-Bus:
/// turning bus names into app ids, a player's properties into a <see cref="MediaSnapshot"/>, and choosing which player to
/// follow. <see cref="MprisMediaBridge"/> does the talking. No Godot: unit tested.
/// </summary>
public static class Mpris
{
    public const string Prefix = "org.mpris.MediaPlayer2.";

    /// <summary>MPRIS's "no track" id: a track with it can't be sought with SetPosition.</summary>
    public const string NoTrack = "/org/mpris/MediaPlayer2/TrackList/NoTrack";

    private static readonly Regex Instance = new(@"\.instance_?\d+(_\d+)*$|\.instance\d+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// A player's app id from its bus name: "org.mpris.MediaPlayer2.spotify" → "spotify". A browser's per-window suffix
    /// goes ("firefox.instance_1_23" → "firefox"), so the id stays the same across launches and a pin in Settings holds.
    /// Null for a name that isn't an MPRIS player.
    /// </summary>
    public static string? AppIdOf(string busName)
    {
        if (!busName.StartsWith(Prefix, StringComparison.Ordinal) || busName.Length == Prefix.Length)
        {
            return null;
        }

        var id = Instance.Replace(busName[Prefix.Length..], "");
        return id.Length == 0 ? null : id;
    }

    public static PlaybackState StateOf(string status) => status switch
    {
        "Playing" => PlaybackState.Playing,
        "Paused" => PlaybackState.Paused,
        "Stopped" => PlaybackState.Stopped,
        _ => PlaybackState.Unknown,
    };

    /// <summary>The snapshot the game reads. MPRIS positions are read live, so the position is as of <paramref name="readAt"/>.</summary>
    public static MediaSnapshot ToSnapshot(string appId, MprisState s, DateTimeOffset readAt, bool timelineOk = true) => new(
        AppId: appId,
        Title: s.Title,
        Artist: string.Join(", ", s.Artists.Where(a => !string.IsNullOrWhiteSpace(a))),
        Album: s.Album,
        State: StateOf(s.Status),
        PositionSec: Math.Max(0, s.PositionUs) / 1e6,
        DurationSec: Math.Max(0, s.LengthUs) / 1e6,
        PositionUpdatedAt: readAt,
        CanSeek: s.CanSeek && s.CanControl,
        TimelineOk: timelineOk);

    /// <summary>
    /// Which player to follow, by app id: the one the game locked onto mid-song, then the one pinned in Settings (a pin or
    /// lock that isn't open means none: <paramref name="missing"/> says which), then the player that most recently started
    /// playing, then the one that played last, then any.
    /// </summary>
    /// <param name="players">The open players' app ids and whether each is playing.</param>
    /// <param name="startedPlaying">When each app last started playing (missing: never seen playing).</param>
    public static string? Choose(IReadOnlyList<(string AppId, bool Playing)> players, IReadOnlyDictionary<string, DateTimeOffset> startedPlaying,
        string? locked, string? pinned, out string? missing)
    {
        missing = null;
        foreach (var wanted in new[] { locked, pinned })
        {
            if (wanted == null)
            {
                continue;
            }

            var match = players.FirstOrDefault(p => string.Equals(p.AppId, wanted, StringComparison.OrdinalIgnoreCase)).AppId;
            if (match == null)
            {
                missing = wanted;
            }

            return match;
        }

        DateTimeOffset Started(string id) => startedPlaying.TryGetValue(id, out var t) ? t : DateTimeOffset.MinValue;
        return players.Where(p => p.Playing).OrderByDescending(p => Started(p.AppId)).Select(p => p.AppId).FirstOrDefault()
            ?? players.OrderByDescending(p => Started(p.AppId)).Select(p => p.AppId).FirstOrDefault();
    }
}
