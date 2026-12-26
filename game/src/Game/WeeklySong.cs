using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Riffover.Game;

/// <summary>
/// This week's song: one free catalog song for everyone, Monday to Monday (UTC). Worked out from the date and the song list,
/// so it needs no server; riffover.com works out the same one (web/lib/weekly.ts), and tests on both sides hold the same answers.
/// </summary>
public static class WeeklySong
{
    /// <summary>The Monday, 00:00 UTC, that a moment's week starts on.</summary>
    public static DateTime WeekStart(DateTime utc) => DateTime.SpecifyKind(utc.Date.AddDays(-(((int)utc.DayOfWeek + 6) % 7)), DateTimeKind.Utc);

    /// <summary>The week's song, or null with no songs. Never the one the week before would have led with.</summary>
    public static string? Pick(DateTime utc, IEnumerable<string> ids)
    {
        var start = WeekStart(utc);
        var songs = ids.ToList();
        var now = Ranked(start, songs);
        return now.Count < 2 ? now.FirstOrDefault() : now[0] == Ranked(start.AddDays(-7), songs)[0] ? now[1] : now[0];
    }

    /// <summary>"3 DAYS LEFT", "LAST DAY": how long the week still runs.</summary>
    public static string Left(DateTime utc) => (int)Math.Ceiling((WeekStart(utc).AddDays(7) - utc).TotalDays) is var days && days > 1 ? $"{days} DAYS LEFT" : "LAST DAY";

    /// <summary>Songs by how high they score that week: each one's score is its own, so a new song in the catalog rarely changes the pick.</summary>
    private static List<string> Ranked(DateTime start, List<string> ids)
    {
        var week = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return ids.OrderByDescending(id => Hash($"{week}:{id}")).ThenBy(id => id, StringComparer.Ordinal).ToList();
    }

    /// <summary>FNV-1a over ASCII, then mixed so nearby texts land far apart.</summary>
    private static uint Hash(string text)
    {
        unchecked
        {
            var h = 0x811c9dc5u;
            foreach (var c in text)
            {
                h = (h ^ c) * 0x01000193u;
            }

            h = (h ^ (h >> 16)) * 0x85ebca6bu;
            h = (h ^ (h >> 13)) * 0xc2b2ae35u;
            return h ^ (h >> 16);
        }
    }
}
