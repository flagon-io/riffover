using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Game;

/// <summary>
/// How a finished run was hit, for the results' MY TIMING: every strummed or tapped hit by how early or late it was, in
/// real milliseconds (a song at 150% is judged in song time, so its offsets are scaled back), and the presses that
/// played nothing. Hammer-ons aren't in it: they're fretted early on purpose. No Godot here: unit tested.
/// </summary>
public sealed record TimingReport
{
    public const int BinMs = 5;

    /// <summary>With fewer hits than this the shape means nothing.</summary>
    public const int Enough = 16;

    public required string Who { get; init; }

    /// <summary>The windows a hit and a perfect hit had, in ms either side.</summary>
    public int HitMs { get; init; }
    public int PerfectMs { get; init; }

    /// <summary>Hits per <see cref="BinMs"/>, earliest first; bin i covers -HitMs + i·BinMs up to the next.</summary>
    public IReadOnlyList<int> Bins { get; init; } = Array.Empty<int>();

    /// <summary>Where the hits center (positive = late), and how far from there half of them are.</summary>
    public int CenterMs { get; init; }
    public int SpreadMs { get; init; }

    public int Counted { get; init; }
    public int Perfects { get; init; }
    public int Goods { get; init; }
    public int Misses { get; init; }

    /// <summary>Strums with a note there but other frets held, strums with no note near, and taps or pads that hit nothing.</summary>
    public int WrongFrets { get; init; }
    public int NothingThere { get; init; }

    public static TimingReport? Of(Judge judge, string who, double speed = 1)
    {
        var ms = judge.Offsets.Select(o => o / speed * 1000).OrderBy(o => o).ToList();
        if (ms.Count < Enough)
        {
            return null;
        }

        var hit = (int)Math.Round(judge.HitWindow / speed * 1000);
        var bins = new int[(int)Math.Ceiling(2.0 * hit / BinMs)];
        foreach (var o in ms)
        {
            bins[Math.Clamp((int)Math.Floor((o + hit) / BinMs), 0, bins.Length - 1)]++;
        }

        var center = Median(ms);
        return new TimingReport
        {
            Who = who,
            HitMs = hit,
            PerfectMs = (int)Math.Round(judge.PerfectWindow / speed * 1000),
            Bins = bins,
            CenterMs = (int)Math.Round(center),
            SpreadMs = (int)Math.Round(Median(ms.Select(o => Math.Abs(o - center)).OrderBy(d => d).ToList())),
            Counted = ms.Count,
            Perfects = judge.Perfects,
            Goods = judge.Hits - judge.Perfects,
            Misses = judge.Misses,
            WrongFrets = judge.WrongFretStrums,
            NothingThere = judge.StrayStrums + judge.GhostTaps,
        };
    }

    private static double Median(List<double> sorted) =>
        sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;

    /// <summary>What the graph says, in a sentence.</summary>
    public string Says
    {
        get
        {
            var where = Math.Abs(CenterMs) < 8 ? "Right on the beat" : $"About {Math.Abs(CenterMs)} ms {(CenterMs > 0 ? "late" : "early")}";
            var how = SpreadMs <= 12 ? "and very steady" : SpreadMs <= 22 ? "and steady" : "but it varies a lot";
            return $"{where}, {how}: half your hits are within {SpreadMs} ms of that.";
        }
    }

    /// <summary>The extra presses, or "" when there were none.</summary>
    public string Extra
    {
        get
        {
            var parts = new List<string>();
            if (WrongFrets > 0)
            {
                parts.Add($"{WrongFrets} with the wrong frets");
            }

            if (NothingThere > 0)
            {
                parts.Add($"{NothingThere} with no note there");
            }

            return parts.Count == 0 ? "" : $"Extra presses: {string.Join(", ", parts)}.";
        }
    }
}
