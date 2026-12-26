using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Charts.Learn;

/// <summary>What a drum hit sounded like, from which frequency band it came out of.</summary>
public enum DrumKind
{
    Kick,
    Snare,
    HiHat,
    Tom,
    Cymbal,
}

/// <summary>
/// A detected drum hit in recording time. Strength is 0..1 within its band. Decay is how far its band's energy
/// falls in the <see cref="DrumCharter.DecaySec"/> after it, in dB (a kick dies away; a bass note in the same
/// band holds on); 0 when not measured.
/// </summary>
public readonly record struct DrumHit(double T, DrumKind Kind, double Strength, double Decay = 0);

/// <summary>
/// Drum charts from the mixed recording. There's no separated drum stem, so this listens to
/// frequency bands where each part of a kit lives: kick in the lows, toms in the low mids, the
/// snare's crack in the upper mids, hi-hats and cymbals at the top. A rise in a band's energy
/// (spectral flux) is a hit. Hits are snapped to the beat grid and thinned per difficulty.
///
/// Lanes in a drum part: 0 kick (the pedal), then pads 1 red (snare), 2 yellow (hi-hat),
/// 3 blue (tom), 4 green (cymbal). See docs/chart-format.md.
///
/// It hears bass notes as kicks and some guitar as snare: a first pass, versioned with the
/// rest of the charter (<see cref="ChartGenerator.GeneratorVersion"/>).
/// </summary>
public static class DrumCharter
{
    public const int Kick = 0, Red = 1, Yellow = 2, Blue = 3, Green = 4;

    private sealed record Band(DrumKind Kind, double LoHz, double HiHz, double Delta);

    private static readonly Band[] Bands =
    {
        new(DrumKind.Kick, 35, 130, 0.14),
        new(DrumKind.Tom, 130, 350, 0.2),
        new(DrumKind.Snare, 1200, 4500, 0.14),
        new(DrumKind.HiHat, 7000, 11025, 0.12),
    };

    private sealed record Spec(string Name, int MaxLevel, int HatMaxLevel, int KickMaxLevel, double MinPct, double MinGap, int MaxPads, bool Toms, bool Cymbals);

    private static readonly Spec[] Specs =
    {
        new("easy", MaxLevel: 0, HatMaxLevel: -1, KickMaxLevel: 0, MinPct: 40, MinGap: 0.4, MaxPads: 1, Toms: false, Cymbals: true),
        new("medium", MaxLevel: 1, HatMaxLevel: 0, KickMaxLevel: 1, MinPct: 25, MinGap: 0.2, MaxPads: 1, Toms: false, Cymbals: true),
        new("hard", MaxLevel: 2, HatMaxLevel: 1, KickMaxLevel: 1, MinPct: 12, MinGap: 0.15, MaxPads: 2, Toms: true, Cymbals: true),
        new("expert", MaxLevel: 2, HatMaxLevel: 1, KickMaxLevel: 2, MinPct: 0, MinGap: 0.1, MaxPads: 2, Toms: true, Cymbals: true),
    };

    // Grid snapping tolerance: hits further than this from any grid point are dropped.
    private const double SnapTolerance = 0.06;

    // Envelope resolution: about 5.8 ms at 22050 Hz, so hits land where they're heard.
    private const int EnvHop = 128;

    /// <summary>
    /// Find drum hits in mono audio (22050 Hz). Each band is band-pass filtered in the time domain
    /// (the 2048-point analysis frames are 93 ms long, which put hits up to 100 ms early), its
    /// energy taken every <see cref="EnvHop"/> samples, and rises in log energy picked as hits.
    /// </summary>
    public static List<DrumHit> Detect(double[] y, double sr)
    {
        var hits = new List<DrumHit>();
        var frames = y.Length / EnvHop;
        if (frames < 16)
        {
            return hits;
        }

        var frameSec = EnvHop / sr;
        var wait = Math.Max(1, (int)Math.Round(0.07 / frameSec));
        var avg = Math.Max(1, (int)Math.Round(0.1 / frameSec));
        var lag = Math.Max(1, (int)Math.Round(0.012 / frameSec));
        foreach (var band in Bands)
        {
            var x = BandPass(y, sr, band.LoHz, Math.Min(band.HiHz, sr * 0.45));
            var energy = new double[frames];
            for (var f = 0; f < frames; f++)
            {
                double acc = 0;
                var start = f * EnvHop;
                for (var k = 0; k < EnvHop; k++)
                {
                    acc += x[start + k] * x[start + k];
                }

                energy[f] = Math.Log10(acc / EnvHop + 1e-9);
            }

            var flux = new double[frames];
            for (var f = lag; f < frames; f++)
            {
                flux[f] = Math.Max(0, energy[f] - energy[f - lag]);
            }

            var sorted = flux.Where(v => v > 0).OrderBy(v => v).ToArray();
            if (sorted.Length < 8)
            {
                continue;
            }

            var top = sorted[(int)(sorted.Length * 0.995)];
            if (top <= 0)
            {
                continue;
            }

            for (var f = 0; f < frames; f++)
            {
                flux[f] = Math.Min(1, flux[f] / top);
            }

            foreach (var f in Spectral.PeakPickGreedy(flux, 2, 2, avg, avg, band.Kind == DrumKind.Snare ? SnareDelta : band.Delta, wait))
            {
                // The rise is measured over `lag` frames ending at f: the hit began about halfway in.
                var t = (f - lag / 2.0) * frameSec;
                // Snares and hats are noise; a melody note in the same band is tonal. Skip tonal rises.
                if (band.Kind is DrumKind.Snare or DrumKind.HiHat && Flatness(y, sr, t, band.LoHz, Math.Min(band.HiHz, sr * 0.45)) < MinFlatness)
                {
                    continue;
                }

                hits.Add(new DrumHit(t, band.Kind, flux[f], band.Kind == DrumKind.Kick ? DecayDb(energy, f, (int)Math.Round(DecaySec / frameSec)) : 0));
            }
        }

        hits.Sort((a, b) => a.T.CompareTo(b.T));
        return hits; // every rise: Build keeps the kicks and toms that stand out (KeepLocalPeaks), so tools/eval can tune that without listening again
    }

    /// <summary>Spectral flatness (0 tonal .. 1 white noise) a snare or hat must reach. Analysis-time; settable for tools/eval.</summary>
    public static double MinFlatness { get; set; } = 0.2;

    /// <summary>How far a snare band rise must stand above its neighbourhood to be picked. Analysis-time; settable for tools/eval.</summary>
    public static double SnareDelta { get; set; } = 0.14;

    /// <summary>How strong a kick or tom must be against the strongest of its kind nearby (<see cref="PeakWindowSec"/>) to count. Settable for tools/eval.</summary>
    public static double KickPeakRatio { get; set; } = 0.85;

    /// <summary>
    /// The ratio for a kick that dies away like one (<see cref="KickDecayDb"/>): bass notes rise in the kick band
    /// too, but they hold on. 0.85 for every kick kept one under 11% of expert hits; hand-made charts have one
    /// under 47% (tools/eval, 84 songs).
    /// </summary>
    public static double DecayingKickRatio { get; set; } = 0.4;

    /// <summary>How far a kick's band must fall after it to count as dying away, in dB.</summary>
    public static double KickDecayDb { get; set; } = 6;

    /// <summary>How long after a hit its decay is measured.</summary>
    internal const double DecaySec = 0.15;

    /// <summary>
    /// A snare off the backbeat (the beats, odd or even, that carry more snare) has to be stronger than this
    /// percentile of the song's snares. Guitar and cymbal noise rise in the snare band anywhere; the snare lives on
    /// the backbeat. On 84 hand-charted songs this took snare F1 from 0.335 to 0.393 (tools/eval).
    /// </summary>
    public static double OffBackbeatSnarePct { get; set; } = 80;

    /// <summary>How far either side "nearby" reaches, in seconds.</summary>
    public static double PeakWindowSec { get; set; } = 1.5;

    /// <summary>
    /// Bass notes rise in the kick band too, a little softer than the kick. Within a couple of
    /// seconds a kick or tom has to be close to the strongest of its kind to count.
    /// </summary>
    private static List<DrumHit> KeepLocalPeaks(IReadOnlyList<DrumHit> hits)
    {
        double window = PeakWindowSec, ratio = KickPeakRatio;
        var kept = new List<DrumHit>(hits.Count);
        foreach (var h in hits)
        {
            if (h.Kind is DrumKind.Kick or DrumKind.Tom)
            {
                var max = hits.Where(o => o.Kind == h.Kind && Math.Abs(o.T - h.T) <= window).Max(o => o.Strength);
                if (h.Strength < max * (h.Kind == DrumKind.Kick && h.Decay >= KickDecayDb ? DecayingKickRatio : ratio))
                {
                    continue;
                }
            }

            kept.Add(h);
        }

        return kept;
    }

    /// <summary>How far log energy falls from its peak just after frame f to <paramref name="after"/> frames later, in dB.</summary>
    private static double DecayDb(double[] energy, int f, int after)
    {
        var peak = energy[f];
        for (var k = f; k < Math.Min(energy.Length, f + 3); k++)
        {
            peak = Math.Max(peak, energy[k]);
        }

        return 10 * (peak - energy[Math.Min(energy.Length - 1, f + after)]);
    }

    /// <summary>Spectral flatness of the band in a short window starting at t (geometric over arithmetic mean power).</summary>
    internal static double Flatness(double[] y, double sr, double t, double lo, double hi)
    {
        const int n = 512;
        var start = (int)(t * sr);
        if (start < 0 || start + n > y.Length)
        {
            return 1;
        }

        var frame = new double[n];
        for (var i = 0; i < n; i++)
        {
            frame[i] = y[start + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
        }

        var re = new double[n / 2 + 1];
        var im = new double[n / 2 + 1];
        Fft.Get(n).RealForward(frame, re, im, new double[n]);
        var k0 = Math.Max(1, (int)(lo * n / sr));
        var k1 = Math.Min(n / 2, (int)(hi * n / sr));
        double logSum = 0, sum = 0;
        var count = 0;
        for (var k = k0; k <= k1; k++)
        {
            var p = re[k] * re[k] + im[k] * im[k] + 1e-12;
            logSum += Math.Log(p);
            sum += p;
            count++;
        }

        return count == 0 ? 1 : Math.Exp(logSum / count) / (sum / count);
    }

    /// <summary>Second-order Butterworth high-pass at lo, then low-pass at hi (each applied twice: 4th order).</summary>
    internal static double[] BandPass(double[] y, double sr, double lo, double hi)
    {
        var x = (double[])y.Clone();
        for (var pass = 0; pass < 2; pass++)
        {
            if (lo > 20)
            {
                Biquad(x, sr, lo, highPass: true);
            }

            if (hi < sr / 2 * 0.95)
            {
                Biquad(x, sr, hi, highPass: false);
            }
        }

        return x;
    }

    private static void Biquad(double[] x, double sr, double f0, bool highPass)
    {
        // RBJ cookbook, Q = 1/sqrt(2).
        var w0 = 2 * Math.PI * f0 / sr;
        var alpha = Math.Sin(w0) / Math.Sqrt(2);
        var cos = Math.Cos(w0);
        double b0, b1, b2;
        if (highPass)
        {
            b0 = (1 + cos) / 2;
            b1 = -(1 + cos);
            b2 = b0;
        }
        else
        {
            b0 = (1 - cos) / 2;
            b1 = 1 - cos;
            b2 = b0;
        }

        var a0 = 1 + alpha;
        var a1 = -2 * cos;
        var a2 = 1 - alpha;
        b0 /= a0;
        b1 /= a0;
        b2 /= a0;
        a1 /= a0;
        a2 /= a0;
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        for (var i = 0; i < x.Length; i++)
        {
            var x0 = x[i];
            var y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1;
            x1 = x0;
            y2 = y1;
            y1 = y0;
            x[i] = y0;
        }
    }

    /// <summary>Notes per difficulty (easy..expert), recording time.</summary>
    public static Dictionary<string, List<ChartRules.NoteOut>> Build(IReadOnlyList<DrumHit> hits, IReadOnlyList<double> beats, double duration)
    {
        var (grid, levels) = ChartRules.BuildGrid(beats, duration);
        var slots = Snap(KeepLocalPeaks(hits), grid);
        var result = new Dictionary<string, List<ChartRules.NoteOut>>();
        foreach (var spec in Specs)
        {
            result[spec.Name] = Chart(slots, grid, levels, spec);
        }

        return result;
    }

    /// <summary>Grid index → the strongest hit of each kind snapped there.</summary>
    private static SortedDictionary<int, Dictionary<DrumKind, double>> Snap(IReadOnlyList<DrumHit> hits, double[] grid)
    {
        var slots = new SortedDictionary<int, Dictionary<DrumKind, double>>();
        foreach (var h in hits)
        {
            var i = Array.BinarySearch(grid, h.T);
            if (i < 0)
            {
                i = ~i;
                if (i > 0 && (i == grid.Length || h.T - grid[i - 1] < grid[i] - h.T))
                {
                    i--;
                }
            }

            if (i >= grid.Length || Math.Abs(grid[i] - h.T) > SnapTolerance)
            {
                continue;
            }

            if (!slots.TryGetValue(i, out var kinds))
            {
                slots[i] = kinds = new Dictionary<DrumKind, double>();
            }

            kinds[h.Kind] = Math.Max(kinds.GetValueOrDefault(h.Kind), h.Strength);
        }

        return slots;
    }

    private static List<ChartRules.NoteOut> Chart(SortedDictionary<int, Dictionary<DrumKind, double>> slots, double[] grid, int[] levels, Spec spec)
    {
        // Per-kind strength floors, so each part keeps its own share whatever its loudness. A snare on the backbeat
        // skips its floor: easy and medium had cut real backbeat snares with the noise (84 songs, tools/eval: easy
        // snare F1 0.38 -> 0.43, drum F1 0.661 -> 0.672).
        var floors = new Dictionary<DrumKind, double>();
        foreach (var kind in Enum.GetValues<DrumKind>())
        {
            var s = slots.Values.Where(k => k.ContainsKey(kind)).Select(k => k[kind]).OrderBy(v => v).ToArray();
            floors[kind] = s.Length == 0 ? 0 : s[(int)Math.Min(s.Length - 1, s.Length * spec.MinPct / 100)];
        }

        // Hi-hat hits loud enough to be crashes, ranked across the song.
        var hats = slots.Values.Where(k => k.ContainsKey(DrumKind.HiHat)).Select(k => k[DrumKind.HiHat]).OrderBy(v => v).ToArray();
        var crash = hats.Length == 0 ? double.MaxValue : hats[(int)(hats.Length * 0.9)];
        var toms = slots.Values.Where(k => k.ContainsKey(DrumKind.Tom)).Select(k => k[DrumKind.Tom]).OrderBy(v => v).ToArray();
        var tomFloor = toms.Length == 0 ? double.MaxValue : toms[(int)(toms.Length * 0.8)];

        // The backbeat: whichever beats, odd or even, carry more snare. A snare elsewhere has to be strong.
        double odd = 0, even = 0;
        foreach (var (i, kinds) in slots)
        {
            if (levels[i] == 0 && kinds.TryGetValue(DrumKind.Snare, out var sv))
            {
                if (i / 4 % 2 == 0) even += sv; else odd += sv;
            }
        }

        var backbeat = odd >= even ? 1 : 0;
        var snares = slots.Values.Where(k => k.ContainsKey(DrumKind.Snare)).Select(k => k[DrumKind.Snare]).OrderBy(v => v).ToArray();
        var offFloor = snares.Length == 0 ? 0 : snares[(int)Math.Min(snares.Length - 1, snares.Length * OffBackbeatSnarePct / 100)];

        var notes = new List<ChartRules.NoteOut>();
        var lastAt = new double[5];
        Array.Fill(lastAt, double.NegativeInfinity);
        foreach (var (i, kinds) in slots)
        {
            var level = levels[i];
            if (level > spec.MaxLevel)
            {
                continue;
            }

            var t = grid[i];
            var bar = level == 0 && i / 4 % 4 == 0;
            var pads = new List<(int Lane, double Strength)>();
            var kick = false;
            var onBackbeat = level == 0 && i / 4 % 2 == backbeat;
            foreach (var (kind, strength) in kinds)
            {
                if (strength < floors[kind] && !(kind == DrumKind.Snare && onBackbeat))
                {
                    continue;
                }

                switch (kind)
                {
                    case DrumKind.Kick when level <= spec.KickMaxLevel:
                        kick = true;
                        break;
                    case DrumKind.Snare when onBackbeat || strength >= offFloor:
                        pads.Add((Red, strength + 0.3)); // the backbeat outranks other pads
                        break;
                    case DrumKind.HiHat when spec.Cymbals && strength >= crash && level == 0:
                        pads.Add((Green, strength + (bar ? 0.4 : 0.1)));
                        break;
                    case DrumKind.HiHat when level <= spec.HatMaxLevel:
                        pads.Add((Yellow, strength));
                        break;
                    case DrumKind.Tom when spec.Toms && strength >= tomFloor && !kinds.ContainsKey(DrumKind.Kick):
                        pads.Add((Blue, strength - 0.1));
                        break;
                }
            }

            if (kick && t - lastAt[Kick] >= spec.MinGap)
            {
                notes.Add(new ChartRules.NoteOut(t, Kick, 0));
                lastAt[Kick] = t;
            }

            foreach (var (lane, _) in pads.OrderByDescending(p => p.Strength).Take(spec.MaxPads))
            {
                if (t - lastAt[lane] >= spec.MinGap)
                {
                    notes.Add(new ChartRules.NoteOut(t, lane, 0));
                    lastAt[lane] = t;
                }
            }
        }

        return notes;
    }
}
