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
/// Surge timing), the natural HOPO threshold, the Surge phrases, and the markers that change how notes
/// score: lanes (rolls, tremolos, trills), solos, drum fills and the big rock ending. Its SHA-256 is the chart's <b>fingerprint</b>: what scores and leaderboards are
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

    /// <summary>[time, length] Surge phrases: the chart's own, or the ones Riffover planned for it (SurgePlanner).</summary>
    public long[][] Surge { get; init; } = Array.Empty<long[]>();

    /// <summary>[time, length, kind] lane markers; kind 0 = single (roll, tremolo), 1 = double (swell, trill).</summary>
    public long[][] Lanes { get; init; } = Array.Empty<long[]>();

    /// <summary>[time, length] solos.</summary>
    public long[][] Solos { get; init; } = Array.Empty<long[]>();

    /// <summary>[time, length] drum fills (Surge activation); empty on other parts.</summary>
    public long[][] Fills { get; init; } = Array.Empty<long[]>();

    /// <summary>[time, length] of the big rock ending, or null.</summary>
    public long[]? Ending { get; init; }

    public bool IsDrums => Instrument == "drums";

    private static long[][] Spans(IEnumerable<Phrase>? phrases) =>
        (phrases ?? Enumerable.Empty<Phrase>()).Select(p => new[] { Ticks(p.T), Math.Max(0, Ticks(p.Len)) }).OrderBy(p => p[0]).ThenBy(p => p[1]).ToArray();

    private static long Ticks(double seconds) => (long)Math.Round(seconds * TimeScale, MidpointRounding.AwayFromZero);

    /// <summary>The part a player plays: the notes Chart.NotesFor picks (with its difficulty fallback) and the phrases Chart.SurgeFor picks.</summary>
    public static JudgeChart From(Chart chart, Instrument instrument, Difficulty difficulty)
    {
        var notes = chart.NotesFor(instrument, difficulty)
            .Select(n => new[] { Ticks(n.T), n.Open ? 0L : n.Lane, Math.Max(0, Ticks(n.Len)), Flags(n) })
            .ToList();
        // Exactly the phrases the game hands the judge (Main.LoadJudge): the chart's own, else SurgePlanner's.
        var surge = chart.SurgeFor(instrument, difficulty) ?? SurgePlanner.Plan(chart, instrument);
        return new JudgeChart
        {
            Instrument = Chart.Key(instrument),
            Difficulty = Chart.Key(difficulty),
            Bpm = (long)Math.Round(chart.Bpm * 1000, MidpointRounding.AwayFromZero),
            HopoThreshold = chart.HopoThreshold is { } h ? (long)Math.Round(h * 1_000_000, MidpointRounding.AwayFromZero) : null,
            Beats = chart.Beats.Select(Ticks).ToArray(),
            Notes = Canonical(notes),
            Surge = Spans(surge),
            // The rest is what Main.LoadJudge hands the judge after Load: lanes, solos, fills (drums only) and the first big rock ending.
            Lanes = (chart.LanesFor(instrument, difficulty) ?? new List<LaneMarker>())
                .Select(l => new[] { Ticks(l.T), Math.Max(0, Ticks(l.Len)), l.Kind == LaneKind.Double ? 1L : 0L })
                .OrderBy(l => l[0]).ThenBy(l => l[1]).ThenBy(l => l[2]).ToArray(),
            Solos = Spans(chart.SolosFor(instrument, difficulty)),
            Fills = instrument == Charts.Instrument.Drums ? Spans(chart.FillsFor(instrument, difficulty)) : Array.Empty<long[]>(),
            Ending = chart.BigRockEndingsFor(instrument)?.FirstOrDefault() is { } e ? new[] { Ticks(e.T), Math.Max(0, Ticks(e.Len)) } : null,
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

        sb.Append("],\"surge\":[");
        for (var i = 0; i < Surge.Length; i++)
        {
            sb.Append(i > 0 ? ",[" : "[").Append(Join(Surge[i])).Append(']');
        }

        sb.Append(']');
        Rows(sb, "lanes", Lanes);
        Rows(sb, "solos", Solos);
        Rows(sb, "fills", Fills);
        sb.Append(",\"ending\":").Append(Ending is { } e ? $"[{Join(e)}]" : "null");

        return sb.Append('}').ToString();
    }

    private static void Rows(StringBuilder sb, string key, long[][] rows)
    {
        sb.Append(",\"").Append(key).Append("\":[");
        for (var i = 0; i < rows.Length; i++)
        {
            sb.Append(i > 0 ? ",[" : "[").Append(Join(rows[i])).Append(']');
        }

        sb.Append(']');
    }

    /// <summary>Lowercase hex SHA-256 of the canonical serialization.</summary>
    public string Fingerprint() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ToCanonicalJson()))).ToLowerInvariant();

    /// <summary>Read the canonical form back (from a replay). Throws on anything malformed.</summary>
    public static JudgeChart Parse(JsonElement e)
    {
        static long[] Ints(JsonElement a) => a.EnumerateArray().Select(x => x.GetInt64()).ToArray();
        var hopo = e.GetProperty("hopo_threshold");
        var surge = e.GetProperty("surge");
        var ending = e.GetProperty("ending");
        return new JudgeChart
        {
            Instrument = e.GetProperty("instrument").GetString()!,
            Difficulty = e.GetProperty("difficulty").GetString()!,
            Bpm = e.GetProperty("bpm").GetInt64(),
            HopoThreshold = hopo.ValueKind == JsonValueKind.Null ? null : hopo.GetInt64(),
            Beats = Ints(e.GetProperty("beats")),
            Notes = e.GetProperty("notes").EnumerateArray().Select(Ints).ToArray(),
            Surge = surge.EnumerateArray().Select(Ints).ToArray(),
            Lanes = e.GetProperty("lanes").EnumerateArray().Select(Ints).ToArray(),
            Solos = e.GetProperty("solos").EnumerateArray().Select(Ints).ToArray(),
            Fills = e.GetProperty("fills").EnumerateArray().Select(Ints).ToArray(),
            Ending = ending.ValueKind == JsonValueKind.Null ? null : Ints(ending),
        };
    }

    private static Phrase ToPhrase(long[] p) => new() { T = p[0] / TimeScale, Len = p[1] / TimeScale };

    /// <summary>The lane markers, for <see cref="Riffover.Game.Judge.UseLanes"/>.</summary>
    public List<LaneMarker> LaneMarkers() => Lanes.Select(l => new LaneMarker { T = l[0] / TimeScale, Len = l[1] / TimeScale, Kind = l[2] == 1 ? LaneKind.Double : LaneKind.Single }).ToList();

    public List<Phrase> SoloPhrases() => Solos.Select(ToPhrase).ToList();

    public List<Phrase> FillPhrases() => Fills.Select(ToPhrase).ToList();

    public Phrase? EndingPhrase() => Ending is { } e ? ToPhrase(e) : null;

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
            Bpm = Bpm / 1000.0,
            Beats = Beats.Select(b => b / TimeScale).ToList(),
            HopoThreshold = HopoThreshold is { } h ? h / 1_000_000.0 : null,
            Parts = new() { [Instrument] = new() { [Difficulty] = notes } },
        };
        chart.Surge = new()
        {
            [Instrument] = new() { [Difficulty] = Surge.Select(p => new Phrase { T = p[0] / TimeScale, Len = p[1] / TimeScale }).ToList() },
        };

        return chart;
    }

    /// <summary>Song time the last note ends.</summary>
    public double LastNoteEnd => Notes.Length == 0 ? 0 : Notes.Max(n => n[0] + n[2]) / TimeScale;
}
