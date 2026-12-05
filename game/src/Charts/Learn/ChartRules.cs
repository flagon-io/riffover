using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Charts.Learn;

/// <summary>
/// Detected musical events -> a playable five-lane chart. Started as a port of
/// tools/learn/chartgen.py; since generator 1.2.0 this is the source of truth for note placement,
/// tuned against hand-made charts with tools/eval (tempo correction, onset latency, beat-relative
/// gaps, layered difficulties). The Python charter no longer has to match it.
/// </summary>
public static class ChartRules
{
    public const int NLanes = 5;

    /// <summary>Grid levels: 0 = beat (quarter), 1 = 8th, 2 = 16th, 3 = off-grid.</summary>
    public const int OffGrid = 3;

    /// <summary>
    /// How dense and how wide one difficulty is. Gaps are in beats (so a fast song isn't charted
    /// sparser than a slow one), with a floor in seconds to keep it playable. Tuned against
    /// hand-made charts with tools/eval: easy is mostly quarter notes, medium adds 8ths, hard is
    /// mostly 8ths with some 16ths, expert takes 16ths.
    /// </summary>
    public sealed record DifficultySpec(string Name, int MaxLevel, double MinStrengthPct, double MinGapBeats, double MinGapSec, int Lanes);

    /// <summary>The difficulty table. Settable only so tools/eval can sweep it; the game never changes it.</summary>
    public static IReadOnlyList<DifficultySpec> Difficulties { get; set; } = new[]
    {
        new DifficultySpec("easy", MaxLevel: 0, MinStrengthPct: 0, MinGapBeats: 0.9, MinGapSec: 0.26, Lanes: 3),
        new DifficultySpec("medium", MaxLevel: 1, MinStrengthPct: 15, MinGapBeats: 0.45, MinGapSec: 0.16, Lanes: 4),
        new DifficultySpec("hard", MaxLevel: 2, MinStrengthPct: 5, MinGapBeats: 0.45, MinGapSec: 0.11, Lanes: 5),
        new DifficultySpec("expert", MaxLevel: OffGrid, MinStrengthPct: 20, MinGapBeats: 0.2, MinGapSec: 0.075, Lanes: 5),
    };

    /// <summary>
    /// Onset detection reports a note a little after it starts (the envelope peaks after the
    /// attack). Measured against hand-made charts with tools/eval; subtracted before quantizing.
    /// </summary>
    public const double OnsetLatency = 0.030;

    /// <summary>Note candidates after quantization. All arrays share one index.</summary>
    public sealed class Events
    {
        public Events(double[] t, int[] level, double[] strength, double[] pitch)
        {
            T = t;
            Level = level;
            Strength = strength;
            Pitch = pitch;
        }

        public double[] T { get; }
        public int[] Level { get; }
        public double[] Strength { get; }
        public double[] Pitch { get; }
        public int Count => T.Length;

        public Events Take(IReadOnlyList<int> idx) => new(
            idx.Select(i => T[i]).ToArray(),
            idx.Select(i => Level[i]).ToArray(),
            idx.Select(i => Strength[i]).ToArray(),
            idx.Select(i => Pitch[i]).ToArray());
    }

    /// <summary>A charted note in recording time.</summary>
    public readonly record struct NoteOut(double T, int Lane, double Len);

    public static double MedianBeat(IReadOnlyList<double> beats, double fallback = 0.5)
    {
        if (beats.Count < 2)
        {
            return fallback;
        }

        var d = NumpyCompat.Diff(beats).Where(x => x > 0.2 && x < 1.5).ToArray();
        return d.Length > 0 ? NumpyCompat.Median(d) : fallback;
    }

    /// <summary>Grid times and their levels, extended past the first/last beat at the median tempo.</summary>
    public static (double[] Times, int[] Levels) BuildGrid(IReadOnlyList<double> beatsIn, double duration, int subdivisions = 4)
    {
        double step = MedianBeat(beatsIn);
        double[] beats;
        if (beatsIn.Count == 0)
        {
            beats = NumpyCompat.Arange(0.0, duration + step, step);
        }
        else
        {
            var before = NumpyCompat.Arange(beatsIn[0] - step, -step, -step);
            Array.Reverse(before);
            var after = NumpyCompat.Arange(beatsIn[^1] + step, duration + step, step);
            beats = before.Concat(beatsIn).Concat(after).ToArray();
        }

        var times = new List<double>();
        var levels = new List<int>();
        for (int j = 0; j + 1 < beats.Length; j++)
        {
            double a = beats[j], b = beats[j + 1];
            for (int k = 0; k < subdivisions; k++)
            {
                // Python: a + (b - a) * k / subdivisions, evaluated left to right.
                times.Add(a + (b - a) * k / subdivisions);
                levels.Add(k == 0 ? 0 : (k * 2 == subdivisions ? 1 : 2));
            }
        }

        if (beats.Length > 0)
        {
            times.Add(beats[^1]);
            levels.Add(0);
        }

        return (times.ToArray(), levels.ToArray());
    }

    /// <summary>
    /// Beat trackers often lock onto half the real tempo in fast songs (a 180 BPM song heard as
    /// 90). Then the off-beats carry as many strong onsets as the beats do. When the tempo is
    /// slow and the off-beats are nearly as busy and as loud as the beats, put a beat between
    /// each pair. Returns the beats unchanged otherwise.
    /// </summary>
    public static double[] CorrectHalfTempo(IReadOnlyList<double> beats, IReadOnlyList<double> onsets, IReadOnlyList<double> strengths)
    {
        double beatLen = MedianBeat(beats);
        if (beats.Count < 8 || onsets.Count < 16 || 60 / beatLen >= 115)
        {
            return beats.ToArray();
        }

        // Strong onsets only: the top half.
        double median = NumpyCompat.Median(strengths.ToArray());
        double tol = Math.Min(0.05, beatLen * 0.12);
        int onBeat = 0, offBeat = 0;
        double onSum = 0, offSum = 0;
        var b = beats.ToArray();
        for (int i = 0; i < onsets.Count; i++)
        {
            if (strengths[i] < median)
            {
                continue;
            }

            double t = onsets[i] - OnsetLatency;
            int j = Math.Clamp(NumpyCompat.SearchSortedLeft(b, t), 1, b.Length - 1);
            double a = b[j - 1], c = b[j];
            if (t < a - tol || t > c + tol)
            {
                continue;
            }

            double mid = (a + c) / 2;
            if (Math.Abs(t - a) <= tol || Math.Abs(t - c) <= tol)
            {
                onBeat++;
                onSum += strengths[i];
            }
            else if (Math.Abs(t - mid) <= tol)
            {
                offBeat++;
                offSum += strengths[i];
            }
        }

        // Either the off-beats are about as busy and loud as the beats, or there are so many
        // onsets per (slow) beat that the music is plainly moving at twice this tempo.
        double span = b[^1] - b[0];
        double perBeat = span > 0 ? onsets.Count(t => t >= b[0] && t <= b[^1]) / (span / beatLen) : 0;
        bool busyOffBeats = onBeat > 0 && offBeat >= onBeat * 0.75 && offSum / Math.Max(1, offBeat) >= onSum / onBeat * 0.8;
        bool crowded = onBeat > 0 && perBeat >= 3.3 && offBeat >= onBeat * 0.6;
        if (!busyOffBeats && !crowded)
        {
            return b;
        }

        var doubled = new List<double>(b.Length * 2);
        for (int i = 0; i < b.Length; i++)
        {
            doubled.Add(b[i]);
            if (i + 1 < b.Length)
            {
                doubled.Add((b[i] + b[i + 1]) / 2);
            }
        }

        return doubled.ToArray();
    }

    /// <summary>Snap onsets to the nearest grid point within tolerance; merge onsets that collide.</summary>
    public static Events Quantize(
        IReadOnlyList<double> onsets,
        IReadOnlyList<double> strengths,
        IReadOnlyList<double> pitches,
        double[] grid,
        int[] gridLevels,
        double tolerance = 0.05)
    {
        int n = onsets.Count;
        if (n == 0 || grid.Length == 0)
        {
            return new Events(Array.Empty<double>(), Array.Empty<int>(), Array.Empty<double>(), Array.Empty<double>());
        }

        var t = new double[n];
        var level = new int[n];
        for (int i = 0; i < n; i++)
        {
            double o = onsets[i];
            int idx = Math.Clamp(NumpyCompat.SearchSortedLeft(grid, o), 1, grid.Length - 1);
            double left = grid[idx - 1], right = grid[idx];
            int nearest = Math.Abs(o - left) <= Math.Abs(right - o) ? idx - 1 : idx;
            double dist = Math.Abs(grid[nearest] - o);
            bool onGrid = dist <= tolerance;
            t[i] = onGrid ? grid[nearest] : o;
            level[i] = onGrid ? gridLevels[nearest] : OffGrid;
        }

        // Merge events that snapped to (nearly) the same time, keeping the strongest.
        var order = NumpyCompat.ArgSortStable(t);
        var ts = order.Select(i => t[i]).ToArray();
        var ls = order.Select(i => level[i]).ToArray();
        var ss = order.Select(i => strengths[i]).ToArray();
        var ps = order.Select(i => pitches[i]).ToArray();
        var keep = new List<int>();
        for (int i = 0; i < ts.Length; i++)
        {
            if (keep.Count > 0 && ts[i] - ts[keep[^1]] < 0.03)
            {
                if (ss[i] > ss[keep[^1]])
                {
                    keep[^1] = i;
                }
            }
            else
            {
                keep.Add(i);
            }
        }

        return new Events(
            keep.Select(i => ts[i]).ToArray(),
            keep.Select(i => ls[i]).ToArray(),
            keep.Select(i => ss[i]).ToArray(),
            keep.Select(i => ps[i]).ToArray());
    }

    /// <summary>Replace NaNs (no clear pitch) with the previous pitch, or the median at the start.</summary>
    public static double[] FillPitch(IReadOnlyList<double> pitch)
    {
        var p = pitch.ToArray();
        if (p.Length == 0)
        {
            return p;
        }

        var valid = p.Where(x => !double.IsNaN(x)).ToArray();
        if (valid.Length == 0)
        {
            Array.Fill(p, 60.0);
            return p;
        }

        double last = NumpyCompat.Median(valid);
        for (int i = 0; i < p.Length; i++)
        {
            if (double.IsNaN(p[i]))
            {
                p[i] = last;
            }
            else
            {
                last = p[i];
            }
        }

        return p;
    }

    /// <summary>Map a pitch sequence to lanes by contour, gently pulled toward a local-range target.</summary>
    public static int[] AssignLanes(IReadOnlyList<double> pitch, int nLanes = NLanes, int window = 8)
    {
        var p = FillPitch(pitch);
        int n = p.Length;
        var lanes = new int[n];
        if (n == 0)
        {
            return lanes;
        }

        double mid = (nLanes - 1) / 2.0;
        var target = new int[n];
        for (int i = 0; i < n; i++)
        {
            int lo = Math.Max(0, i - window), hi = Math.Min(n, i + window + 1);
            var local = p[lo..hi];
            Array.Sort(local);
            double med = NumpyCompat.MedianSorted(local);
            double spread = Math.Max(NumpyCompat.PercentileSorted(local, 90) - NumpyCompat.PercentileSorted(local, 10), 3.0);
            double z = (p[i] - med) / spread;
            target[i] = (int)Math.Clamp(NumpyCompat.Rint(mid + z * (nLanes - 1)), 0, nLanes - 1);
        }

        lanes[0] = target[0];
        for (int i = 1; i < n; i++)
        {
            double d = p[i] - p[i - 1];
            int prev = lanes[i - 1];
            int lane;
            if (Math.Abs(d) < 0.5)
            {
                lane = prev;
            }
            else
            {
                int step = Math.Abs(d) <= 3 ? 1 : (Math.Abs(d) <= 7 ? 2 : 3);
                lane = prev + NumpyCompat.Sign(d) * step;
                // Drift back toward the local target so we don't pin to an edge.
                if (Math.Abs(lane - target[i]) > 2)
                {
                    lane += Math.Sign(target[i] - lane);
                }

                lane = Math.Clamp(lane, 0, nLanes - 1);
                // If clipping erased the movement, bounce: the direction matters more than the fret.
                if (lane == prev)
                {
                    lane = Math.Clamp(prev - NumpyCompat.Sign(d), 0, nLanes - 1);
                }
            }

            lanes[i] = lane;
        }

        return lanes;
    }

    public static int[] CompressLanes(IReadOnlyList<int> lanes, int nLanes)
    {
        if (nLanes >= NLanes)
        {
            return lanes.ToArray();
        }

        return lanes.Select(l => (int)NumpyCompat.Rint((double)(l * (nLanes - 1)) / (NLanes - 1))).ToArray();
    }

    /// <summary>
    /// Indices of events kept for a difficulty. Greedy: strongest-first within each gap. Notes in
    /// <paramref name="seed"/> (the next easier difficulty's picks) are kept first, so each
    /// difficulty builds on the one below, the way hand-made charts are layered.
    /// </summary>
    public static int[] Select(Events events, DifficultySpec spec, double beatLen = 0.5, IReadOnlyList<int>? seed = null)
    {
        double minGap = Math.Max(spec.MinGapSec, spec.MinGapBeats * beatLen);
        if (events.Count == 0)
        {
            return Array.Empty<int>();
        }

        double threshold = spec.MinStrengthPct > 0
            ? NumpyCompat.Percentile(events.Strength, spec.MinStrengthPct)
            : double.NegativeInfinity;
        var candidates = Enumerable.Range(0, events.Count)
            .Where(i => events.Level[i] <= spec.MaxLevel && events.Strength[i] >= threshold)
            .ToArray();

        // Prefer coarser grid levels, then stronger onsets (Python's sorted() is stable).
        NumpyCompat.MergeSort(candidates, (a, b) =>
        {
            int c = events.Level[a].CompareTo(events.Level[b]);
            return c != 0 ? c : (-events.Strength[a]).CompareTo(-events.Strength[b]);
        });

        if (seed is { Count: > 0 })
        {
            var seeded = new HashSet<int>(seed);
            candidates = seed.Concat(candidates.Where(i => !seeded.Contains(i))).ToArray();
        }

        // Same result as checking every taken time: only the nearest neighbours can be too close.
        var taken = new List<double>();
        var chosen = new List<int>();
        foreach (int i in candidates)
        {
            double ti = events.T[i];
            int pos = taken.BinarySearch(ti);
            if (pos < 0)
            {
                pos = ~pos;
            }

            bool ok = true;
            if (pos < taken.Count && !(Math.Abs(ti - taken[pos]) >= minGap))
            {
                ok = false;
            }

            if (ok && pos > 0 && !(Math.Abs(ti - taken[pos - 1]) >= minGap))
            {
                ok = false;
            }

            if (ok)
            {
                chosen.Add(i);
                taken.Insert(pos, ti);
            }
        }

        chosen.Sort();
        return chosen.ToArray();
    }

    /// <summary>Give long gaps a sustain, so held chords and ringing notes feel held.</summary>
    public static double[] SustainLengths(IReadOnlyList<double> t, double beatLen, double end)
    {
        int n = t.Count;
        var lens = new double[n];
        if (n == 0)
        {
            return lens;
        }

        double threshold = Math.Max(0.8, 1.6 * beatLen);
        for (int i = 0; i < n; i++)
        {
            double nxt = i + 1 < n ? t[i + 1] : end;
            double gap = nxt - t[i];
            lens[i] = gap > threshold ? NumpyCompat.NpRound(Math.Min(gap * 0.6, gap - 0.3), 3) : 0.0;
        }

        return lens;
    }

    /// <summary>Full pipeline from quantized events to per-difficulty note lists (recording time).</summary>
    public static Dictionary<string, List<NoteOut>> BuildChartNotes(Events events, IReadOnlyList<double> beats, double duration)
    {
        double beatLen = MedianBeat(beats);
        var baseLanes = AssignLanes(events.Pitch);
        var outp = new Dictionary<string, List<NoteOut>>();
        int[]? previous = null;
        foreach (var spec in Difficulties)
        {
            var idx = Select(events, spec, beatLen, previous);
            previous = idx;
            var t = idx.Select(i => events.T[i]).ToArray();
            // Recompute lanes on the reduced sequence so the contour still reads at this density.
            int[] lanes = idx.Length > 2
                ? AssignLanes(idx.Select(i => events.Pitch[i]).ToArray())
                : idx.Select(i => baseLanes[i]).ToArray();
            lanes = CompressLanes(lanes, spec.Lanes);
            var lens = SustainLengths(t, beatLen, duration);
            var list = new List<NoteOut>(t.Length);
            for (int k = 0; k < t.Length; k++)
            {
                list.Add(new NoteOut(NumpyCompat.PyRound(t[k], 3), lanes[k], lens[k]));
            }

            outp[spec.Name] = list;
        }

        return outp;
    }

    /// <summary>Scale an onset envelope to 0..255 ints to keep chart files small.</summary>
    public static int[] CompressEnvelope(IReadOnlyList<double> env)
    {
        if (env.Count == 0)
        {
            return Array.Empty<int>();
        }

        var arr = env.ToArray();
        double peak = NumpyCompat.Percentile(arr, 99.5);
        if (peak == 0)
        {
            // Python: `np.percentile(env, 99.5) or 1.0`
            peak = 1.0;
        }

        var r = new int[arr.Length];
        for (int i = 0; i < arr.Length; i++)
        {
            r[i] = (int)Math.Clamp(NumpyCompat.Rint(arr[i] / peak * 255), 0, 255);
        }

        return r;
    }
}
