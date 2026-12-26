using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Charts.Learn;

/// <summary>
/// Detected musical events -> a playable five-lane chart: tempo correction, onset latency,
/// beat-relative gaps, layered difficulties, repeated riffs, holds and chords, all tuned against
/// hand-made charts with tools/eval.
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
        new DifficultySpec("medium", MaxLevel: 1, MinStrengthPct: 65, MinGapBeats: 0.45, MinGapSec: 0.16, Lanes: 4),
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
        public Events(double[] t, int[] level, double[] strength, double[] pitch, double[][]? chroma = null)
        {
            T = t;
            Level = level;
            Strength = strength;
            Pitch = pitch;
            Chroma = chroma ?? Array.Empty<double[]>();
        }

        public double[] T { get; }
        public int[] Level { get; }
        public double[] Strength { get; }
        public double[] Pitch { get; }

        /// <summary>Pitch-class profile per event (see <see cref="ToChroma"/>); empty when the analysis has none.</summary>
        public double[][] Chroma { get; }

        public int Count => T.Length;

        public Events Take(IReadOnlyList<int> idx) => new(
            idx.Select(i => T[i]).ToArray(),
            idx.Select(i => Level[i]).ToArray(),
            idx.Select(i => Strength[i]).ToArray(),
            idx.Select(i => Pitch[i]).ToArray(),
            Chroma.Length == Count ? idx.Select(i => Chroma[i]).ToArray() : null);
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

    /// <summary>
    /// The beat tracker's beats can sit a few tens of ms off the hits (its envelope frames are
    /// coarse, and it smooths the tempo). Shift every beat by the median distance from the strong
    /// onsets to the nearest 8th-note grid point, so notes snapped to the grid land on the hits.
    /// </summary>
    public static double[] AlignBeats(IReadOnlyList<double> beats, IReadOnlyList<double> onsets, IReadOnlyList<double> strengths)
    {
        var b = beats.ToArray();
        if (!AlignBeatPhase || b.Length < 8 || onsets.Count < 16)
        {
            return b;
        }

        double cut = NumpyCompat.Percentile(strengths.ToArray(), 50);
        var eighths = new List<double>(b.Length * 2);
        for (int i = 0; i < b.Length; i++)
        {
            eighths.Add(b[i]);
            if (i + 1 < b.Length)
            {
                eighths.Add((b[i] + b[i + 1]) / 2);
            }
        }

        var grid = eighths.ToArray();
        if (!AlignOnEighths)
        {
            grid = b;
        }

        double half = MedianBeat(b) * AlignWindowBeats; // only onsets clearly near a grid point
        var d = new List<double>();
        for (int i = 0; i < onsets.Count; i++)
        {
            if (strengths[i] < cut)
            {
                continue;
            }

            int j = Math.Clamp(NumpyCompat.SearchSortedLeft(grid, onsets[i]), 1, grid.Length - 1);
            double near = Math.Abs(onsets[i] - grid[j - 1]) <= Math.Abs(grid[j] - onsets[i]) ? grid[j - 1] : grid[j];
            double off = onsets[i] - near;
            if (Math.Abs(off) < half)
            {
                d.Add(off);
            }
        }

        if (d.Count < 16)
        {
            return b;
        }

        double shift = NumpyCompat.Median(d.ToArray());
        return Math.Abs(shift) < 0.002 ? b : b.Select(x => x + shift).ToArray();
    }

    /// <summary>Whether <see cref="AlignBeats"/> runs (a switch for tools/eval).</summary>
    public static bool AlignBeatPhase { get; set; } = true;

    /// <summary>Align to 8th notes (true) or to beats only.</summary>
    public static bool AlignOnEighths { get; set; } = true;

    /// <summary>How near (in beats) an onset must be to a grid point to count toward the shift.</summary>
    public static double AlignWindowBeats { get; set; } = 0.25;

    /// <summary>Snap onsets to the nearest grid point within tolerance; merge onsets that collide.</summary>
    public static Events Quantize(
        IReadOnlyList<double> onsets,
        IReadOnlyList<double> strengths,
        IReadOnlyList<double> pitches,
        double[] grid,
        int[] gridLevels,
        double tolerance = 0.05,
        IReadOnlyList<double[]>? chroma = null)
    {
        int n = onsets.Count;
        if (n == 0 || grid.Length == 0)
        {
            return new Events(Array.Empty<double>(), Array.Empty<int>(), Array.Empty<double>(), Array.Empty<double>());
        }

        bool hasChroma = chroma is not null && chroma.Count == n;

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
        var cs = hasChroma ? order.Select(i => chroma![i]).ToArray() : null;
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
            keep.Select(i => ps[i]).ToArray(),
            cs is null ? null : keep.Select(i => cs[i]).ToArray());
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

    /// <summary>
    /// Map a pitch sequence to lanes. The whole sequence is planned at once (Viterbi over the
    /// lanes), so the frets follow the music's movement, up the neck when the riff goes up, and
    /// a phrase that climbs starts low enough to climb instead of hitting the top fret and
    /// bouncing back down. Costs, per note:
    /// moving against the pitch (<see cref="LaneWrongWay"/>), standing still while the pitch
    /// moves (<see cref="LaneMissedMove"/>), moving on the same sound struck again
    /// (<see cref="LaneSameMove"/>), a jump bigger or smaller than the interval suggests
    /// (<see cref="LaneStepError"/>), and the distance from where the note sits in its local
    /// pitch range (<see cref="LaneRangePull"/>), which keeps the chart centred.
    /// </summary>
    public static int[] AssignLanes(IReadOnlyList<double> pitch, int nLanes = NLanes, int window = 8, IReadOnlyList<double[]>? chroma = null)
    {
        bool hasChroma = chroma is not null && chroma.Count == pitch.Count;
        var p = FillPitch(pitch);
        int n = p.Length;
        var lanes = new int[n];
        if (n == 0 || nLanes <= 1)
        {
            return lanes;
        }

        // Where each note sits in the pitch range of the notes around it.
        double mid = (nLanes - 1) / 2.0;
        var target = new double[n];
        for (int i = 0; i < n; i++)
        {
            int lo = Math.Max(0, i - window), hi = Math.Min(n, i + window + 1);
            var local = p[lo..hi];
            Array.Sort(local);
            double med = NumpyCompat.MedianSorted(local);
            double spread = Math.Max(NumpyCompat.PercentileSorted(local, 90) - NumpyCompat.PercentileSorted(local, 10), 3.0);
            double z = (p[i] - med) / spread;
            target[i] = Math.Clamp(mid + z * (nLanes - 1), 0, nLanes - 1);
        }

        // cost[i, l]: the cheapest plan for notes 0..i that puts note i on lane l; from[i, l] its previous lane.
        var cost = new double[n, nLanes];
        var from = new int[n, nLanes];
        for (int l = 0; l < nLanes; l++)
        {
            cost[0, l] = LaneRangePull * Math.Abs(l - target[0]);
        }

        for (int i = 1; i < n; i++)
        {
            double d = p[i] - p[i - 1];
            // The same chord or note struck again stays on its fret, the way a repeated chug or
            // power chord is charted. Pitch height alone is too noisy to see that.
            bool same = Math.Abs(d) < 0.5 || (hasChroma && Similarity(chroma![i], chroma[i - 1]) >= SameSound && Math.Abs(d) < 2);
            int dir = Math.Sign(d);
            int want = Math.Min(nLanes - 1, Math.Abs(d) <= 3 ? 1 : (Math.Abs(d) <= 7 ? 2 : 3));
            for (int l = 0; l < nLanes; l++)
            {
                double best = double.PositiveInfinity;
                int arg = 0;
                for (int k = 0; k < nLanes; k++)
                {
                    int move = l - k;
                    double step;
                    if (same)
                    {
                        step = LaneSameMove * Math.Abs(move);
                    }
                    else if (move == 0)
                    {
                        step = LaneMissedMove;
                    }
                    else if (Math.Sign(move) != dir)
                    {
                        step = LaneWrongWay + LaneStepError * Math.Abs(move);
                    }
                    else
                    {
                        step = LaneStepError * Math.Abs(Math.Abs(move) - want);
                    }

                    double c = cost[i - 1, k] + step;
                    if (c < best)
                    {
                        best = c;
                        arg = k;
                    }
                }

                cost[i, l] = best + LaneRangePull * Math.Abs(l - target[i]);
                from[i, l] = arg;
            }
        }

        int last = 0;
        for (int l = 1; l < nLanes; l++)
        {
            if (cost[n - 1, l] < cost[n - 1, last])
            {
                last = l;
            }
        }

        lanes[n - 1] = last;
        for (int i = n - 1; i > 0; i--)
        {
            lanes[i - 1] = from[i, lanes[i]];
        }

        return lanes;
    }

    /// <summary>Lane planner cost of moving against the pitch (see <see cref="AssignLanes"/>).</summary>
    public static double LaneWrongWay { get; set; } = 2.0;

    /// <summary>Lane planner cost of staying on a fret while the pitch moves.</summary>
    public static double LaneMissedMove { get; set; } = 0.6;

    /// <summary>Lane planner cost per fret of moving on the same sound struck again.</summary>
    public static double LaneSameMove { get; set; } = 1.0;

    /// <summary>Lane planner cost per fret of a jump bigger or smaller than the interval suggests.</summary>
    public static double LaneStepError { get; set; } = 0.4;

    /// <summary>Lane planner cost per fret of distance from where the note sits in its local pitch range.</summary>
    public static double LaneRangePull { get; set; } = 0.3;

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

    /// <summary>Two notes this alike (cosine of their pitch-class profiles) count as the same sound struck again.</summary>
    public static double SameSound { get; set; } = 0.92;


    /// <summary>12-bin pitch-class profile of a CQT spectrum (bin 0 = E2), unit length; zeros when silent.</summary>
    public static double[] ToChroma(double[]? spectrum)
    {
        var c = new double[12];
        if (spectrum is null)
        {
            return c;
        }

        for (int k = 0; k < spectrum.Length; k++)
        {
            c[(k + 4) % 12] += spectrum[k]; // bin 0 is E, pitch class 4
        }

        double norm = Math.Sqrt(c.Sum(v => v * v));
        if (norm > 1e-9)
        {
            for (int k = 0; k < 12; k++)
            {
                c[k] /= norm;
            }
        }

        return c;
    }

    /// <summary>Cosine similarity of two unit-length profiles; 0 if either is missing or silent.</summary>
    public static double Similarity(double[]? a, double[]? b)
    {
        if (a is null || b is null || a.Length != b.Length)
        {
            return 0;
        }

        double dot = 0;
        for (int k = 0; k < a.Length; k++)
        {
            dot += a[k] * b[k];
        }

        return dot;
    }

    /// <summary>RMS loudness in dB of each hop-sized frame (frame i starts at sample i * hop).</summary>
    public static double[] FrameLoudness(double[] y, int hop)
    {
        int frames = y.Length / hop + 1;
        var db = new double[frames];
        for (int f = 0; f < frames; f++)
        {
            int lo = f * hop, hi = Math.Min(y.Length, lo + hop);
            double sum = 0;
            for (int i = lo; i < hi; i++)
            {
                sum += y[i] * y[i];
            }

            double rms = hi > lo ? Math.Sqrt(sum / (hi - lo)) : 0;
            db[f] = 20 * Math.Log10(Math.Max(rms, 1e-6));
        }

        return db;
    }

    /// <summary>
    /// How long each note is held. A note is held while the sustained (harmonic) sound it starts
    /// keeps ringing: until it falls <see cref="SustainDropDb"/> below where it started, or until a
    /// short release before the next note. Short holds are dropped. Without a loudness curve, long
    /// gaps get a hold, as before.
    /// </summary>
    public static double[] SustainLengths(IReadOnlyList<double> t, double beatLen, double end, IReadOnlyList<double>? loudness = null, double rate = 0, double? minBeats = null)
    {
        int n = t.Count;
        var lens = new double[n];
        if (n == 0)
        {
            return lens;
        }

        if (loudness is null || loudness.Count == 0 || rate <= 0)
        {
            double threshold = Math.Max(0.8, 1.6 * beatLen);
            for (int i = 0; i < n; i++)
            {
                double nxt = i + 1 < n ? t[i + 1] : end;
                double gap = nxt - t[i];
                lens[i] = gap > threshold ? NumpyCompat.NpRound(Math.Min(gap * 0.6, gap - 0.3), 3) : 0.0;
            }

            return lens;
        }

        double minHold = Math.Max(SustainMinSec, (minBeats ?? SustainMinBeats) * beatLen);
        double release = Math.Max(0.1, 0.25 * beatLen);
        for (int i = 0; i < n; i++)
        {
            double nxt = i + 1 < n ? t[i + 1] : Math.Min(end, t[i] + 4 * beatLen);
            double stop = nxt - release;
            if (stop - t[i] < minHold)
            {
                continue;
            }

            // Level just after the attack (the onset itself is a transient).
            int f0 = (int)((t[i] + OnsetLatency + 0.04) * rate);
            if (f0 < 0 || f0 >= loudness.Count)
            {
                continue;
            }

            double start = double.NegativeInfinity;
            for (int f = f0; f < Math.Min(loudness.Count, f0 + 4); f++)
            {
                start = Math.Max(start, loudness[f]);
            }

            double held = t[i];
            for (int f = f0; f < loudness.Count; f++)
            {
                double ft = f / rate;
                if (ft >= stop || loudness[f] < start - SustainDropDb)
                {
                    break;
                }

                held = Math.Min(ft, stop);
            }

            double len = held - t[i];
            lens[i] = len >= minHold ? NumpyCompat.NpRound(len, 3) : 0.0;
        }

        return lens;
    }

    /// <summary>A note is held only if it can ring at least this long (seconds and beats; the larger wins).</summary>
    public static double SustainMinSec { get; set; } = 0.2;

    public static double SustainMinBeats { get; set; } = 0.35;

    /// <summary>A hold ends when the sustained sound falls this far (dB) below where it started.</summary>
    public static double SustainDropDb { get; set; } = 8;

    /// <summary>Share of a difficulty's notes (the strongest on-beat hits) played as two-note chords; 0 = none.</summary>
    public static IReadOnlyDictionary<string, double> ChordShare { get; set; } = new Dictionary<string, double>
    {
        ["easy"] = 0.04,
        ["medium"] = 0.15,
        ["hard"] = 0.22,
        ["expert"] = 0.25,
    };

    /// <summary>How many notes sound together: 2 on the strongest on-beat hits, else 1.</summary>
    public static int[] ChordSizes(IReadOnlyList<int> level, IReadOnlyList<double> strength, double share)
    {
        int n = level.Count;
        var size = Enumerable.Repeat(1, n).ToArray();
        if (share <= 0 || n < 8)
        {
            return size;
        }

        double cut = NumpyCompat.Percentile(strength.ToArray(), 100 * (1 - share));
        for (int i = 0; i < n; i++)
        {
            if (level[i] == 0 && strength[i] >= cut)
            {
                size[i] = 2;
            }
        }

        return size;
    }

    /// <summary>Position in beats (0 = first beat) of a time, extrapolating at the median tempo outside the beats.</summary>
    private static double BeatPos(double[] b, double step, double x)
    {
        if (x <= b[0])
        {
            return (x - b[0]) / step;
        }

        if (x >= b[^1])
        {
            return b.Length - 1 + (x - b[^1]) / step;
        }

        int j = Math.Clamp(NumpyCompat.SearchSortedLeft(b, x), 1, b.Length - 1);
        return j - 1 + (x - b[j - 1]) / (b[j] - b[j - 1]);
    }

    /// <summary>Inverse of <see cref="BeatPos"/>.</summary>
    private static double TimeAt(double[] b, double step, double p)
    {
        if (p <= 0)
        {
            return b[0] + p * step;
        }

        if (p >= b.Length - 1)
        {
            return b[^1] + (p - (b.Length - 1)) * step;
        }

        int j = (int)Math.Floor(p);
        return b[j] + (p - j) * (b[j + 1] - b[j]);
    }

    public const int BarBeats = 4;

    /// <summary>
    /// Which earlier bar each bar repeats (-1 = none). A bar is four beats. Two bars are the same
    /// riff when their rhythm (the onset envelope at each 16th) and their harmony (pitch-class
    /// profile per beat) both match. A repeat keeps following what it repeats: when bar k-1
    /// repeats bar a, bar k prefers a+1, so a riff longer than a bar stays whole.
    /// </summary>
    public static int[] RepeatedBars(Events events, IReadOnlyList<double> beats, IReadOnlyList<double> envelope, double envelopeRate, double? sameRiff = null)
    {
        double same = sameRiff ?? SameRiff;
        var b = beats.ToArray();
        if (b.Length < BarBeats * 3 || envelope.Count == 0 || envelopeRate <= 0 || events.Chroma.Length != events.Count)
        {
            return Array.Empty<int>();
        }

        double step = MedianBeat(b);
        int nBars = (b.Length - 1) / BarBeats;
        const int slots = BarBeats * 4;

        // Rhythm: the envelope's peak near each 16th, as a unit vector per bar.
        var rhythm = new double[nBars][];
        for (int bar = 0; bar < nBars; bar++)
        {
            var v = new double[slots];
            for (int k = 0; k < slots; k++)
            {
                double t = TimeAt(b, step, bar * BarBeats + k / 4.0) + OnsetLatency;
                int f0 = (int)Math.Round((t - 0.03) * envelopeRate), f1 = (int)Math.Round((t + 0.03) * envelopeRate);
                for (int f = Math.Max(0, f0); f <= Math.Min(envelope.Count - 1, f1); f++)
                {
                    v[k] = Math.Max(v[k], envelope[f]);
                }
            }

            double mean = v.Average();
            for (int k = 0; k < slots; k++)
            {
                v[k] -= mean;
            }

            double norm = Math.Sqrt(v.Sum(x => x * x));
            rhythm[bar] = norm > 1e-9 ? v.Select(x => x / norm).ToArray() : v;
        }

        // Harmony: strength-weighted pitch-class profile of the events in each beat.
        var harmony = new double[nBars][][];
        for (int bar = 0; bar < nBars; bar++)
        {
            harmony[bar] = new double[BarBeats][];
            for (int k = 0; k < BarBeats; k++)
            {
                harmony[bar][k] = new double[12];
            }
        }

        for (int i = 0; i < events.Count; i++)
        {
            double p = BeatPos(b, step, events.T[i]);
            int bar = (int)Math.Floor(p / BarBeats);
            if (bar < 0 || bar >= nBars)
            {
                continue;
            }

            int beat = Math.Clamp((int)Math.Floor(p - bar * BarBeats), 0, BarBeats - 1);
            var h = harmony[bar][beat];
            for (int c = 0; c < 12; c++)
            {
                h[c] += events.Chroma[i][c] * events.Strength[i];
            }
        }

        foreach (var bar in harmony)
        {
            foreach (var h in bar)
            {
                double norm = Math.Sqrt(h.Sum(x => x * x));
                if (norm > 1e-9)
                {
                    for (int c = 0; c < 12; c++)
                    {
                        h[c] /= norm;
                    }
                }
            }
        }

        double Sim(int x, int y)
        {
            double r = Similarity(rhythm[x], rhythm[y]);
            if (r < RiffRhythm)
            {
                return 0;
            }

            double h = 0;
            for (int k = 0; k < BarBeats; k++)
            {
                h += Similarity(harmony[x][k], harmony[y][k]);
            }

            h /= BarBeats;
            return h < same ? 0 : r * h;
        }

        var source = Enumerable.Repeat(-1, nBars).ToArray();
        for (int bar = 1; bar < nBars; bar++)
        {
            int prev = source[bar - 1];
            if (prev >= 0 && prev + 1 < bar && Sim(bar, prev + 1) > 0)
            {
                source[bar] = prev + 1;
                continue;
            }

            double best = 0;
            for (int a = 0; a < bar; a++)
            {
                double m = Sim(bar, a);
                if (m > best)
                {
                    best = m;
                    source[bar] = a;
                }
            }
        }

        // Point every repeat at the first time its riff was heard.
        for (int bar = 0; bar < nBars; bar++)
        {
            if (source[bar] >= 0 && source[source[bar]] >= 0)
            {
                source[bar] = source[source[bar]];
            }
        }

        return source;
    }

    /// <summary>Harmony match (mean per-beat pitch-class cosine) for two bars to count as the same riff.</summary>
    public static double SameRiff { get; set; } = 0.9;

    /// <summary>Rhythm match (cosine of the 16th-note onset patterns) for two bars to count as the same riff.</summary>
    public static double RiffRhythm { get; set; } = 0.7;

    /// <summary>
    /// The repeats (from <see cref="RepeatedBars"/>) worth copying for one difficulty's notes
    /// <paramref name="t"/> (ascending): those whose notes already fall on most of the same 16ths
    /// as the bar they repeat. Elsewhere the bars matched in sound but not in what's charted this
    /// time, and copying would spread one take's mistakes to every repeat. -1 = not copied.
    /// </summary>
    public static int[] ConfirmedRepeats(IReadOnlyList<double> t, int[] source, IReadOnlyList<double> beats)
    {
        var confirmed = Enumerable.Repeat(-1, source.Length).ToArray();
        if (source.Length == 0 || t.Count == 0 || beats.Count < 2)
        {
            return confirmed;
        }

        var b = beats.ToArray();
        double step = MedianBeat(b);
        var slotsInBar = new Dictionary<int, HashSet<int>>();
        foreach (double ti in t)
        {
            // A note a hair before the bar line belongs to the bar it starts.
            double p = BeatPos(b, step, ti);
            int bar = (int)Math.Floor((p + 0.05) / BarBeats);
            if (!slotsInBar.TryGetValue(bar, out var set))
            {
                slotsInBar[bar] = set = new HashSet<int>();
            }

            set.Add((int)Math.Round((p - bar * BarBeats) * 4));
        }

        for (int bar = 0; bar < source.Length; bar++)
        {
            if (source[bar] < 0 || !slotsInBar.TryGetValue(bar, out var here) || !slotsInBar.TryGetValue(source[bar], out var there))
            {
                continue;
            }

            int both = here.Count(there.Contains);
            if (both >= RiffNoteMatch * (here.Count + there.Count - both))
            {
                confirmed[bar] = source[bar];
            }
        }

        return confirmed;
    }

    /// <summary>Share of 16ths with a note (of those with a note in either bar) that a repeated bar must share with the bar it repeats to be copied.</summary>
    public static double RiffNoteMatch { get; set; } = 0.5;

    /// <summary>
    /// Replace every repeated bar's notes with a copy of the bar it repeats (same beat positions,
    /// frets, chords and holds), so a riff that comes back is played the same way.
    /// </summary>
    public static List<NoteOut> ApplyRepeats(List<NoteOut> notes, int[] source, IReadOnlyList<double> beats)
    {
        if (source.Length == 0 || notes.Count == 0)
        {
            return notes;
        }

        var b = beats.ToArray();
        double step = MedianBeat(b);
        // A note a hair before the bar line belongs to the bar it starts.
        int BarOf(double t) => (int)Math.Floor((BeatPos(b, step, t) + 0.05) / BarBeats);
        var byBar = notes.GroupBy(n => BarOf(n.T)).ToDictionary(g => g.Key, g => g.ToList());
        var placed = new List<(NoteOut Note, int Origin)>(notes.Count);
        foreach (var n in notes)
        {
            int bar = BarOf(n.T);
            if (bar < 0 || bar >= source.Length || source[bar] < 0)
            {
                placed.Add((n, bar));
            }
        }

        for (int bar = 0; bar < source.Length; bar++)
        {
            if (source[bar] < 0 || !byBar.TryGetValue(source[bar], out var src))
            {
                continue;
            }

            int shift = (bar - source[bar]) * BarBeats;
            foreach (var n in src)
            {
                double p = BeatPos(b, step, n.T);
                double t = NumpyCompat.PyRound(TimeAt(b, step, p + shift), 3);
                double len = n.Len > 0 ? NumpyCompat.PyRound(TimeAt(b, step, BeatPos(b, step, n.T + n.Len) + shift) - t, 3) : 0;
                placed.Add((new NoteOut(t, n.Lane, len), bar));
            }
        }

        placed.Sort((x, y) => x.Note.T != y.Note.T ? x.Note.T.CompareTo(y.Note.T) : x.Note.Lane.CompareTo(y.Note.Lane));

        // Where two bars meet, notes from both can land together: keep one bar's.
        var outp = new List<NoteOut>(placed.Count);
        for (int i = 0; i < placed.Count;)
        {
            int j = i;
            while (j < placed.Count && placed[j].Note.T - placed[i].Note.T < 0.03)
            {
                j++;
            }

            int origin = placed[i].Origin;
            var lanes = new HashSet<int>();
            for (int k = i; k < j; k++)
            {
                if (placed[k].Origin == origin && lanes.Add(placed[k].Note.Lane))
                {
                    outp.Add(placed[k].Note with { T = placed[i].Note.T });
                }
            }

            i = j;
        }

        return TrimHolds(outp);
    }

    /// <summary>End each hold a little before the next note starts.</summary>
    private static List<NoteOut> TrimHolds(List<NoteOut> notes)
    {
        for (int i = 0; i < notes.Count; i++)
        {
            if (notes[i].Len <= 0)
            {
                continue;
            }

            int j = i + 1;
            while (j < notes.Count && notes[j].T - notes[i].T < 0.012)
            {
                j++;
            }

            if (j < notes.Count)
            {
                double room = notes[j].T - notes[i].T - 0.1;
                if (notes[i].Len > room)
                {
                    notes[i] = notes[i] with { Len = room >= SustainMinSec ? NumpyCompat.PyRound(room, 3) : 0 };
                }
            }
        }

        return notes;
    }

    /// <summary>What differs from part to part in how notes are placed; null means the shared setting.</summary>
    /// <param name="Chords">Whether strong hits become chords.</param>
    /// <param name="LaneWindow">How many notes either side a note's place in the pitch range is measured against.</param>
    /// <param name="HoldBeats">Shortest hold (<see cref="SustainMinBeats"/>).</param>
    /// <param name="SameRiff">How alike two bars must sound to be the same riff (<see cref="SameRiff"/>).</param>
    public sealed record PartStyle(bool Chords = true, int LaneWindow = 8, double? HoldBeats = null, double? SameRiff = null);

    /// <summary>Full pipeline from quantized events to per-difficulty note lists (recording time).</summary>
    public static Dictionary<string, List<NoteOut>> BuildChartNotes(
        Events events, IReadOnlyList<double> beats, double duration, IReadOnlyList<double>? loudness = null, double loudnessRate = 0,
        IReadOnlyList<double>? envelope = null, double envelopeRate = 0, PartStyle? style = null)
    {
        style ??= new PartStyle();
        var repeats = envelope is null ? Array.Empty<int>() : RepeatedBars(events, beats, envelope, envelopeRate, style.SameRiff);
        double beatLen = MedianBeat(beats);
        bool hasChroma = events.Chroma.Length == events.Count;
        var outp = new Dictionary<string, List<NoteOut>>();
        int[]? previous = null;
        foreach (var spec in Difficulties)
        {
            var idx = Select(events, spec, beatLen, previous);
            previous = idx;
            var t = idx.Select(i => events.T[i]).ToArray();
            var chroma = hasChroma ? idx.Select(i => events.Chroma[i]).ToArray() : null;
            // Lanes are planned on this difficulty's own notes and frets, so the contour still
            // reads at this density and a move on five frets doesn't round away on three.
            int[] lanes = AssignLanes(idx.Select(i => events.Pitch[i]).ToArray(), spec.Lanes, style.LaneWindow, chroma: chroma);
            var sizes = ChordSizes(idx.Select(i => events.Level[i]).ToArray(), idx.Select(i => events.Strength[i]).ToArray(),
                style.Chords && ChordShare.TryGetValue(spec.Name, out double share) ? share : 0);
            var lens = SustainLengths(t, beatLen, duration, loudness, loudnessRate, style.HoldBeats);
            var list = new List<NoteOut>(t.Length);
            for (int k = 0; k < t.Length; k++)
            {
                double tk = NumpyCompat.PyRound(t[k], 3);
                list.Add(new NoteOut(tk, lanes[k], lens[k]));
                if (sizes[k] > 1)
                {
                    // The second note of a chord: one fret up, or down at the top of the range.
                    int other = lanes[k] + 1 < spec.Lanes ? lanes[k] + 1 : lanes[k] - 1;
                    list.Add(new NoteOut(tk, other, lens[k]));
                }
            }

            outp[spec.Name] = ApplyRepeats(list, ConfirmedRepeats(t, repeats, beats), beats);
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
