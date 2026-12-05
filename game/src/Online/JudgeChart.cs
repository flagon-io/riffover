using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Riffover.Charts;

namespace Riffover.Online;

/// <summary>
/// Exactly what the judge reads for one part of a chart, in a canonical form: the notes of one
/// instrument at one difficulty (with their flags), the beat grid and tempo (for HOPO spacing and
/// Surge timing), the natural HOPO threshold and the chart's own Surge phrases (or none, so the judge
/// generates them). Its SHA-256 is the chart's <b>fingerprint</b>: what scores and leaderboards are
/// keyed by. It's taken over these parsed notes, never the file's bytes, so the same chart has the
/// same fingerprint whether it's stored as Riffover JSON, notes.mid or notes.chart.
///
/// Every number is an integer, so the serialization is byte-for-byte the same here and in the
/// website's twin (web/lib/scores/chart.ts): times and lengths in tenths of a millisecond, the tempo
/// in thousandths of a BPM, the HOPO threshold in millionths of a beat. Pinned by the shared fixtures
/// in tools/fixtures/judge-replays.json. See docs/accounts-and-scores.md.
/// </summary>
public sealed class JudgeChart
{
    /// <summary>Time units per second (tenths of a millisecond).</summary>
    public const double TimeScale = 10000;

    public const int FlagOpen = 1;
    public const int FlagHopo = 2;
    public const int FlagStrum = 4;
    public const int FlagTap = 8;

    public string Instrument { get; init; } = "guitar";
    public string Difficulty { get; init; } = "expert";

    /// <summary>Thousandths of a BPM (the fallback tempo when there's no beat grid).</summary>
    public long Bpm { get; init; }

    /// <summary>Millionths of a beat, or null for Riffover's natural HOPO rule.</summary>
    public long? HopoThreshold { get; init; }

    /// <summary>Beat times.</summary>
    public long[] Beats { get; init; } = Array.Empty<long>();

    /// <summary>[time, lane, length, flags], sorted and without duplicates.</summary>
    public long[][] Notes { get; init; } = Array.Empty<long[]>();

    /// <summary>[time, length] Surge phrases, or null: the judge generates its own.</summary>
    public long[][]? Surge { get; init; }

    public bool IsDrums => Instrument == "drums";

    private static long Ticks(double seconds) => (long)Math.Round(seconds * TimeScale, MidpointRounding.AwayFromZero);

    /// <summary>The part a player plays: the notes Chart.NotesFor picks (with its difficulty fallback) and the phrases Chart.SurgeFor picks.</summary>
    public static JudgeChart From(Chart chart, Instrument instrument, Difficulty difficulty)
    {
        var notes = chart.NotesFor(instrument, difficulty)
            .Select(n => new[] { Ticks(n.T), n.Open ? 0L : n.Lane, Math.Max(0, Ticks(n.Len)), Flags(n) })
            .ToList();
        var surge = chart.SurgeFor(instrument, difficulty);
        return new JudgeChart
        {
            Instrument = Chart.Key(instrument),
            Difficulty = Chart.Key(difficulty),
            Bpm = (long)Math.Round(chart.Bpm * 1000, MidpointRounding.AwayFromZero),
            HopoThreshold = chart.HopoThreshold is { } h ? (long)Math.Round(h * 1_000_000, MidpointRounding.AwayFromZero) : null,
            Beats = chart.Beats.Select(Ticks).ToArray(),
            Notes = Canonical(notes),
            Surge = surge?.Select(p => new[] { Ticks(p.T), Math.Max(0, Ticks(p.Len)) }).OrderBy(p => p[0]).ThenBy(p => p[1]).ToArray(),
        };
    }

    private static long Flags(Note n) =>
        (n.Open ? FlagOpen : 0) | (n.Hopo ? FlagHopo : 0) | (n.Strum ? FlagStrum : 0) | (n.Tap ? FlagTap : 0);

    /// <summary>Sorted by time, lane, open, then longest first; one note per (time, lane, open).</summary>
    private static long[][] Canonical(List<long[]> notes)
    {
        var sorted = notes.OrderBy(n => n[0]).ThenBy(n => n[1]).ThenBy(n => n[3] & FlagOpen).ThenByDescending(n => n[2]).ThenBy(n => n[3]).ToList();
        var result = new List<long[]>();
        foreach (var n in sorted)
        {
            if (result.Count > 0 && result[^1][0] == n[0] && result[^1][1] == n[1] && (result[^1][3] & FlagOpen) == (n[3] & FlagOpen))
            {
                continue;
            }

            result.Add(n);
        }

        return result.ToArray();
    }

    private static string Join(IEnumerable<long> values) => string.Join(',', values.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The canonical serialization: fixed key order, integers only, no whitespace.</summary>
    public string ToCanonicalJson()
    {
        var sb = new StringBuilder();
        sb.Append("{\"instrument\":").Append(JsonSerializer.Serialize(Instrument));
        sb.Append(",\"difficulty\":").Append(JsonSerializer.Serialize(Difficulty));
        sb.Append(",\"bpm\":").Append(Bpm.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"hopo_threshold\":").Append(HopoThreshold is { } h ? h.ToString(CultureInfo.InvariantCulture) : "null");
        sb.Append(",\"beats\":[").Append(Join(Beats)).Append(']');
        sb.Append(",\"notes\":[");
        for (var i = 0; i < Notes.Length; i++)
        {
            sb.Append(i > 0 ? ",[" : "[").Append(Join(Notes[i])).Append(']');
        }

        sb.Append("],\"surge\":");
        if (Surge == null)
        {
            sb.Append("null");
        }
        else
        {
            sb.Append('[');
            for (var i = 0; i < Surge.Length; i++)
            {
                sb.Append(i > 0 ? ",[" : "[").Append(Join(Surge[i])).Append(']');
            }

            sb.Append(']');
        }

        return sb.Append('}').ToString();
    }

    /// <summary>Lowercase hex SHA-256 of the canonical serialization.</summary>
    public string Fingerprint() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalJson()))).ToLowerInvariant();

    /// <summary>Read the canonical form back (from a replay). Throws on anything malformed.</summary>
    public static JudgeChart Parse(JsonElement e)
    {
        static long[] Ints(JsonElement a) => a.EnumerateArray().Select(x => x.GetInt64()).ToArray();
        var hopo = e.GetProperty("hopo_threshold");
        var surge = e.GetProperty("surge");
        return new JudgeChart
        {
            Instrument = e.GetProperty("instrument").GetString()!,
            Difficulty = e.GetProperty("difficulty").GetString()!,
            Bpm = e.GetProperty("bpm").GetInt64(),
            HopoThreshold = hopo.ValueKind == JsonValueKind.Null ? null : hopo.GetInt64(),
            Beats = Ints(e.GetProperty("beats")),
            Notes = e.GetProperty("notes").EnumerateArray().Select(Ints).ToArray(),
            Surge = surge.ValueKind == JsonValueKind.Null ? null : surge.EnumerateArray().Select(Ints).ToArray(),
        };
    }

    /// <summary>The judge's view: a chart holding just this part, so the judge's HOPO and Surge rules see exactly these values.</summary>
    public Chart ToChart()
    {
        var notes = Notes.Select(n => new Note
        {
            T = n[0] / TimeScale,
            Lane = (int)n[1],
            Len = n[2] / TimeScale,
            Open = (n[3] & FlagOpen) != 0,
            Hopo = (n[3] & FlagHopo) != 0,
            Strum = (n[3] & FlagStrum) != 0,
            Tap = (n[3] & FlagTap) != 0,
        }).ToList();
        var chart = new Chart
        {
            Version = Chart.CurrentVersion,
            Bpm = Bpm / 1000.0,
            Beats = Beats.Select(b => b / TimeScale).ToList(),
            HopoThreshold = HopoThreshold is { } h ? h / 1_000_000.0 : null,
            Parts = new() { [Instrument] = new() { [Difficulty] = notes } },
        };
        if (Surge != null)
        {
            chart.Surge = new()
            {
                [Instrument] = new() { [Difficulty] = Surge.Select(p => new Phrase { T = p[0] / TimeScale, Len = p[1] / TimeScale }).ToList() },
            };
        }

        return chart;
    }

    /// <summary>Song time the last note ends.</summary>
    public double LastNoteEnd => Notes.Length == 0 ? 0 : Notes.Max(n => n[0] + n[2]) / TimeScale;
}
