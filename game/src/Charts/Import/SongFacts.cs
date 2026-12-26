using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Riffover.Charts;

/// <summary>What song.ini says about a song that only the setlist's sorting uses: genre, year and its place on the album.</summary>
public static class SongFacts
{
    public static string Genre(IReadOnlyDictionary<string, string>? ini) => Value(ini, "genre");

    /// <summary>The first four-digit year in "2007", ", 1975" or "2007 (re-issue)"; 0 without one.</summary>
    public static int Year(IReadOnlyDictionary<string, string>? ini)
    {
        var text = Value(ini, "year");
        for (var i = 0; i + 4 <= text.Length; i++)
        {
            if (text.AsSpan(i, 4).IndexOfAnyExceptInRange('0', '9') < 0 && int.Parse(text.AsSpan(i, 4), CultureInfo.InvariantCulture) is var year and >= 1000 and <= 2999)
            {
                return year;
            }
        }

        return 0;
    }

    public static int Track(IReadOnlyDictionary<string, string>? ini)
    {
        foreach (var key in new[] { "album_track", "track" })
        {
            if (int.TryParse(Value(ini, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var track) && track is > 0 and < 1000)
            {
                return track; // 16000 is how charts say "not set"
            }
        }

        return 0;
    }

    /// <summary>The song's length, or when its files don't give one, where its last note ends.</summary>
    public static double Length(Chart chart)
    {
        if (chart.DurationSec > 0)
        {
            return chart.DurationSec;
        }

        var notes = chart.Parts.Values.SelectMany(p => p.Values).SelectMany(n => n).Select(n => n.T + n.Len);
        var sung = chart.LeadVocalPart?.Notes.Select(n => n.T + n.Len) ?? Enumerable.Empty<double>();
        return Math.Round(notes.Concat(sung).DefaultIfEmpty(0).Max(), 1);
    }

    private static string Value(IReadOnlyDictionary<string, string>? ini, string key) => ini != null && ini.TryGetValue(key, out var value) ? value.Trim() : "";
}
