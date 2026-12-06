using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Game;

/// <summary>What a calibration run found: the offset to use, how many taps it's based on, and how steady they were.</summary>
/// <param name="OffsetMs">The median of the taps' signed errors, in ms (positive: the taps came after the beat).</param>
/// <param name="Used">Taps that counted (near the beat, and near the others).</param>
/// <param name="SpreadMs">Median distance of those taps from <paramref name="OffsetMs"/>: under ~15 ms is steady.</param>
public sealed record CalibrationResult(double OffsetMs, int Used, double SpreadMs)
{
    public bool Steady => SpreadMs <= 20;
}

/// <summary>
/// The arithmetic of SETTINGS → CALIBRATE, kept apart from the screen so it's unit tested. Each tap is compared to the
/// nearest beat, signed (early taps count as early, so a player who taps ahead is caught, unlike calibrators that
/// take the absolute error); taps far from any beat, and then taps far from the rest, are dropped; the answer is the
/// median, which a stray tap can't drag. The same numbers serve both steps: taps to clicks give the audio offset (how
/// late hits arrive against what you hear), taps to a gem crossing the line give the video offset.
/// </summary>
public static class Calibration
{
    /// <summary>Fewest taps a result needs.</summary>
    public const int MinTaps = 10;

    /// <summary>A tap further than this from its beat isn't tapping along (a double tap, a missed beat).</summary>
    public const double MaxErrorSec = 0.25;

    /// <summary>After the first pass, taps further than this from the median are dropped as outliers.</summary>
    public const double OutlierSec = 0.06;

    /// <summary>
    /// The result for taps at <paramref name="taps"/> (seconds on the same timeline as the beats), against beats at
    /// <paramref name="firstBeat"/> + k × <paramref name="period"/> for k in 0..<paramref name="beats"/>-1. Null when
    /// too few taps landed near the beat.
    /// </summary>
    public static CalibrationResult? Analyze(IEnumerable<double> taps, double firstBeat, double period, int beats)
    {
        if (period <= 0 || beats <= 0)
        {
            return null;
        }

        var errors = new List<double>();
        var used = new HashSet<int>();
        foreach (var t in taps)
        {
            var k = (int)Math.Round((t - firstBeat) / period);
            if (k < 0 || k >= beats || !used.Add(k))
            {
                continue; // before the first beat, after the last, or a second tap on the same beat
            }

            var e = t - (firstBeat + k * period);
            if (Math.Abs(e) <= MaxErrorSec)
            {
                errors.Add(e);
            }
        }

        if (errors.Count < MinTaps)
        {
            return null;
        }

        var first = Median(errors);
        var kept = errors.Where(e => Math.Abs(e - first) <= OutlierSec).ToList();
        if (kept.Count < MinTaps)
        {
            return null;
        }

        var median = Median(kept);
        var spread = Median(kept.Select(e => Math.Abs(e - median)).ToList());
        return new CalibrationResult(Math.Round(median * 1000), kept.Count, Math.Round(spread * 1000, 1));
    }

    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        var sorted = values.OrderBy(v => v).ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
