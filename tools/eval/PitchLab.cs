using Riffover.Charts.Learn;

namespace Riffover.Eval;

/// <summary>
/// --pitchlab: compares ways of reading pitch at each onset against the hand-made expert lanes,
/// without building charts. For every pair of consecutive hand-made notes it asks whether each
/// pitch reader moves the same way (up, same or down) as the lanes. Fast enough to try many
/// readers per run; the winner then goes into <see cref="ConstantQ"/>.
/// </summary>
public static class PitchLab
{
    /// <summary>One onset's spectra: just after the onset, and just before it.</summary>
    public sealed record OnsetSpectra(double[]? After, double[]? Before, double[]? AfterFull);

    public delegate double Reader(OnsetSpectra s, double[] midi);

    public sealed class Tally
    {
        public readonly int[,] Conf = new int[3, 3];

        public void Add(int refDir, int pitchDir) => Conf[refDir + 1, pitchDir + 1]++;

        public int Total { get { int t = 0; foreach (var v in Conf) t += v; return t; } }

        /// <summary>Up/same/down agreement over all pairs.</summary>
        public double Agree => (Conf[0, 0] + Conf[1, 1] + Conf[2, 2]) / (double)Math.Max(1, Total);

        /// <summary>When the lanes move, the share where the pitch moves the same way.</summary>
        public double MoveRight => (Conf[0, 0] + Conf[2, 2]) / (double)Math.Max(1, Conf[0, 0] + Conf[0, 1] + Conf[0, 2] + Conf[2, 0] + Conf[2, 1] + Conf[2, 2]);

        /// <summary>When both move, the share pointing the same way.</summary>
        public double DirRight => (Conf[0, 0] + Conf[2, 2]) / (double)Math.Max(1, Conf[0, 0] + Conf[0, 2] + Conf[2, 0] + Conf[2, 2]);

        /// <summary>When the lanes stay, the share where the pitch stays too.</summary>
        public double SameRight => Conf[1, 1] / (double)Math.Max(1, Conf[1, 0] + Conf[1, 1] + Conf[1, 2]);
    }

    static readonly int[] HarmOffsets = { 0, 12, 19, 24, 28, 31 };
    static readonly double[] HarmWeights = { 1.0, 0.8, 0.6, 0.5, 0.4, 0.35 };

    public static double[] Salience(double[] sp)
    {
        var s = new double[sp.Length];
        for (int k = 0; k < sp.Length; k++)
        {
            for (int h = 0; h < HarmOffsets.Length && k + HarmOffsets[h] < sp.Length; h++)
            {
                s[k] += HarmWeights[h] * Math.Sqrt(Math.Max(0, sp[k + HarmOffsets[h]]));
            }
        }

        return s;
    }

    static bool Silent(double[]? sp) => sp is null || sp.Max() <= 1e-6;

    static int ArgMax(double[] x)
    {
        int b = 0;
        for (int k = 1; k < x.Length; k++) if (x[k] > x[b]) b = k;
        return b;
    }

    static double[] Novelty(OnsetSpectra s, double w) =>
        s.Before is null ? s.After! : s.After!.Select((v, k) => Math.Max(0, v - w * s.Before[k])).ToArray();

    /// <summary>Highest salience peak within <paramref name="frac"/> of the strongest: the top line.</summary>
    static double TopLine(double[] sp, double[] midi, double frac)
    {
        var sal = Salience(sp);
        double max = sal.Max();
        for (int k = sal.Length - 1; k >= 0; k--)
        {
            bool peak = (k == 0 || sal[k] >= sal[k - 1]) && (k == sal.Length - 1 || sal[k] >= sal[k + 1]);
            if (peak && sal[k] >= frac * max) return midi[k];
        }

        return midi[ArgMax(sal)];
    }

    static double Centroid(double[] sp, double[] midi, double pow, int from = 0)
    {
        double num = 0, den = 0;
        for (int k = from; k < sp.Length; k++)
        {
            double w = Math.Pow(Math.Max(0, sp[k]), pow);
            num += w * midi[k];
            den += w;
        }

        return den <= 0 ? double.NaN : num / den;
    }

    public static readonly (string Name, Reader Read, double SameTol)[] Readers =
    {
        ("root (harmonic sum, shipped)", (s, m) => Silent(s.After) ? double.NaN : m[ArgMax(Salience(s.After!))], 0.5),
        ("root above E3 (skip bass octave)", (s, m) => Silent(s.After) ? double.NaN : m[12 + ArgMax(Salience(s.After!)[12..])], 0.5),
        ("root, no HPSS", (s, m) => Silent(s.AfterFull) ? double.NaN : m[ArgMax(Salience(s.AfterFull!))], 0.5),
        ("root of novelty 0.5", (s, m) => Silent(s.After) ? double.NaN : m[ArgMax(Salience(Novelty(s, 0.5)))], 0.5),
        ("top line 0.6", (s, m) => Silent(s.After) ? double.NaN : TopLine(s.After!, m, 0.6), 0.5),
        ("top line 0.8", (s, m) => Silent(s.After) ? double.NaN : TopLine(s.After!, m, 0.8), 0.5),
        ("centroid |X|^2", (s, m) => Silent(s.After) ? double.NaN : Centroid(s.After!, m, 2), 1.0),
        ("centroid |X|^2 above E3", (s, m) => Silent(s.After) ? double.NaN : Centroid(s.After!, m, 2, 12), 1.0),
        ("salience centroid", (s, m) => Silent(s.After) ? double.NaN : Centroid(Salience(s.After!), m, 4), 0.7),
    };

    /// <summary>Score every reader on one song; adds into <paramref name="tallies"/>.</summary>
    public static void Score(List<RefNote> refNotes, double[] onsets, OnsetSpectra[] spectra, double[] midi, Tally[] tallies)
    {
        var singles = refNotes.GroupBy(n => Math.Round(n.T * 100)).Select(g => g.OrderBy(n => n.Lane).First()).ToList();
        int Nearest(double t)
        {
            int j = Array.BinarySearch(onsets, t);
            if (j < 0) j = ~j;
            int best = -1; double bd = 0.06;
            foreach (int k in new[] { j - 1, j })
            {
                if (k >= 0 && k < onsets.Length && Math.Abs(onsets[k] - t) <= bd) { best = k; bd = Math.Abs(onsets[k] - t); }
            }

            return best;
        }

        var idx = singles.Select(n => Nearest(n.T)).ToArray();
        for (int r = 0; r < Readers.Length; r++)
        {
            var cache = new Dictionary<int, double>();
            double P(int k) => cache.TryGetValue(k, out var v) ? v : cache[k] = Readers[r].Read(spectra[k], midi);
            for (int i = 1; i < singles.Count; i++)
            {
                if (idx[i] < 0 || idx[i - 1] < 0 || idx[i] == idx[i - 1]) continue;
                double p0 = P(idx[i - 1]), p1 = P(idx[i]);
                if (double.IsNaN(p0) || double.IsNaN(p1)) continue;
                int dl = Math.Sign(singles[i].Lane - singles[i - 1].Lane);
                int dp = Math.Abs(p1 - p0) < Readers[r].SameTol ? 0 : Math.Sign(p1 - p0);
                tallies[r].Add(dl, dp);
            }
        }
    }

    /// <summary>Spectra at each onset of <paramref name="y"/> (22050 Hz), from its harmonic part and from the whole signal.</summary>
    public static (double[] Onsets, OnsetSpectra[] Spectra, double[] Midi) Spectra(double[] y)
    {
        double sr = ChartGenerator.SampleRate;
        var fe = Spectral.FrontEnd(y, sr, default);
        var db = Spectral.PowerToDb(fe.MelPower, fe.Frames256, 1, out int nf);
        var env = Spectral.OnsetStrengthMedian(db, nf, ChartGenerator.OnsetHop);
        var frames = Spectral.OnsetDetect(env, sr, ChartGenerator.OnsetHop);
        var harm = Hpss.Harmonic(y, fe);
        double fmin = 440.0 * Math.Pow(2.0, (40 - 69) / 12.0);
        var cqt = new ConstantQ(sr, ChartGenerator.OnsetHop, fmin, nBins: 60);
        var after = cqt.SpectraAt(harm, frames);
        var before = cqt.SpectraAt(harm, frames.Select(f => Math.Max(0, f - 4)).ToArray(), 4);
        var full = cqt.SpectraAt(y, frames);
        var onsets = frames.Select(f => (double)f * ChartGenerator.OnsetHop / sr).ToArray();
        var spectra = Enumerable.Range(0, frames.Length).Select(i => new OnsetSpectra(after[i], before[i], full[i])).ToArray();
        return (onsets, spectra, cqt.MidiOfBin());
    }

    public static void Print(Tally[] tallies)
    {
        Console.WriteLine();
        Console.WriteLine($"== Pitch readers vs hand-made expert lanes (pooled)");
        Console.WriteLine($"   {"reader",-36}{"pairs",7}{"agree",7}{"move ok",9}{"dir ok",8}{"same ok",9}");
        for (int r = 0; r < Readers.Length; r++)
        {
            var t = tallies[r];
            Console.WriteLine($"   {Readers[r].Name,-36}{t.Total,7}{t.Agree,7:0.000}{t.MoveRight,9:0.000}{t.DirRight,8:0.000}{t.SameRight,9:0.000}");
        }

        Console.WriteLine("   agree: up/same/down all match. move ok: lanes move and pitch moves the same way. dir ok: both move, same way. same ok: lanes stay and pitch stays.");
    }
}
