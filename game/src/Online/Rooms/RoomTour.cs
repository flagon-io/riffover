using System;
using System.Text.Json.Nodes;
using Riffover.Game;

namespace Riffover.Online.Rooms;

/// <summary>How the room did at a gig, as the host's game worked it out.</summary>
public sealed record RoomTourResult(bool Met, int Percent, int Fans, int Chances, bool TourOver);

/// <summary>
/// The gig the host's tour (<see cref="Tour"/>) is playing with the room: what the song asks for, and the host's boosts,
/// so every PC plays by the same ones. <see cref="Key"/> is the song's; <see cref="Result"/> comes once it's been played.
/// The tour itself stays on the host's PC.
/// </summary>
public sealed record RoomTour(string Key, string Venue, int Stop, int Song, int Songs, TourGoal Goal, int SurgeStart = 0, int ExtraMs = 0, bool Loyal = false,
    RoomTourResult? Result = null)
{
    /// <summary>The most fans one song can bring: past the best a tour pays, so another PC can't hand out a career.</summary>
    public const int MaxFans = 200_000;

    /// <summary>The message (docs/online-multiplayer.md); with no gig, the room's off tour.</summary>
    public static JsonObject Message(RoomTour? tour, int? to)
    {
        var msg = new JsonObject { ["type"] = "tour" };
        if (tour is { } t)
        {
            msg["key"] = t.Key;
            msg["venue"] = t.Venue;
            msg["stop"] = t.Stop;
            msg["song"] = t.Song;
            msg["songs"] = t.Songs;
            msg["goal"] = t.Goal.Kind.ToString().ToLowerInvariant();
            msg["percent"] = t.Goal.Percent;
            msg["surge"] = t.SurgeStart;
            msg["ms"] = t.ExtraMs;
            msg["loyal"] = t.Loyal;
            if (t.Result is { } r)
            {
                msg["result"] = new JsonObject { ["met"] = r.Met, ["percent"] = r.Percent, ["fans"] = r.Fans, ["chances"] = r.Chances, ["over"] = r.TourOver };
            }
        }

        if (to is { } pc)
        {
            msg["to"] = pc;
        }

        return msg;
    }

    /// <summary>Reads the host's message, keeping every number within what a tour can ask for. Null when the room's off tour.</summary>
    public static RoomTour? Parse(JsonObject m)
    {
        var key = (string?)m["key"] ?? "";
        if (key.Length == 0 || !Enum.TryParse<GoalKind>((string?)m["goal"] ?? "", ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
        {
            return null;
        }

        var venue = (string?)m["venue"] ?? "";
        var songs = Math.Clamp((int?)m["songs"] ?? 1, 1, 3);
        return new RoomTour(key, venue.Length > 40 ? venue[..40] : venue, Math.Clamp((int?)m["stop"] ?? 0, 0, Tour.Stops - 1), Math.Clamp((int?)m["song"] ?? 0, 0, songs - 1), songs,
            new TourGoal(kind, Math.Clamp((int?)m["percent"] ?? 1, 1, 100)), Math.Clamp((int?)m["surge"] ?? 0, 0, 100), Math.Clamp((int?)m["ms"] ?? 0, 0, 20), (bool?)m["loyal"] ?? false,
            m["result"] is JsonObject r
                ? new RoomTourResult((bool?)r["met"] ?? false, Math.Clamp((int?)r["percent"] ?? 0, 0, 100), Math.Clamp((int?)r["fans"] ?? 0, 0, MaxFans),
                    Math.Clamp((int?)r["chances"] ?? 0, 0, Tour.MaxChances), (bool?)r["over"] ?? false)
                : null);
    }
}
