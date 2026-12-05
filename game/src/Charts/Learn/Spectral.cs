using System;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Charts.Learn;

/// <summary>
/// STFT front end, Slaney mel filterbank, power_to_db, spectral-flux onset strength and
/// librosa's greedy peak picker, ported from librosa 1.0.1 (see learn.py for the call sites).
/// </summary>
public static class Spectral
{
    public const int NFft = 2048;
    public const int NBins = NFft / 2 + 1;
    public const int NMels = 128;

    /// <summary>float32 machine tiny, which librosa uses as its "tiny" for float32 data.</summary>
    public const double Tiny32 = 1.1754943508222875e-38;

    /// <summary>scipy.signal.get_window("hann", n, fftbins=True): the periodic Hann window.</summary>
    public static double[] HannPeriodic(int n)
    {
        var w = new double[n];
        for (int i = 0; i < n; i++)
        {
            w[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n);
        }

        return w;
    }

    /// <summary>np.linspace(start, stop, num) with endpoint=True.</summary>
    internal static double[] Linspace(double start, double stop, int num)
    {
        var y = new double[num];
        if (num == 1)
        {
            y[0] = start;
            return y;
        }

        double step = (stop - start) / (num - 1);
        for (int i = 0; i < num; i++)
        {
            y[i] = i * step + start;
        }

        y[num - 1] = stop;
        return y;
    }

    internal static double HzToMelSlaney(double f)
    {
        const double fSp = 200.0 / 3;
        const double minLogHz = 1000.0;
        const double minLogMel = minLogHz / fSp;
        double logstep = Math.Log(6.4) / 27.0;
        return f >= minLogHz ? minLogMel + Math.Log(f / minLogHz) / logstep : f / fSp;
    }

    internal static double MelToHzSlaney(double m)
    {
        const double fSp = 200.0 / 3;
        const double minLogHz = 1000.0;
        const double minLogMel = minLogHz / fSp;
        double logstep = Math.Log(6.4) / 27.0;
        return m >= minLogMel ? minLogHz * Math.Exp(logstep * (m - minLogMel)) : fSp * m;
    }

    /// <summary>One mel band: weights for FFT bins [Start, Start + Weights.Length).</summary>
    public readonly record struct MelBand(int Start, double[] Weights);

    /// <summary>librosa.filters.mel(sr, n_fft, n_mels=128, fmin=0, fmax=sr/2, htk=False, norm="slaney").</summary>
    public static MelBand[] MelFilterBank(double sr, int nFft = NFft, int nMels = NMels)
    {
        int nb = nFft / 2 + 1;
        var fftFreqs = new double[nb];
        for (int i = 0; i < nb; i++)
        {
            fftFreqs[i] = i * (sr / nFft);
        }

        var melF = Linspace(HzToMelSlaney(0), HzToMelSlaney(sr / 2), nMels + 2);
        for (int i = 0; i < melF.Length; i++)
        {
            melF[i] = MelToHzSlaney(melF[i]);
        }

        var bands = new MelBand[nMels];
        var row = new double[nb];
        for (int m = 0; m < nMels; m++)
        {
            double fd0 = melF[m + 1] - melF[m];
            double fd1 = melF[m + 2] - melF[m + 1];
            double enorm = 2.0 / (melF[m + 2] - melF[m]);
            int first = -1, last = -1;
            for (int k = 0; k < nb; k++)
            {
                double lower = -(melF[m] - fftFreqs[k]) / fd0;
                double upper = (melF[m + 2] - fftFreqs[k]) / fd1;
                double w = Math.Max(0, Math.Min(lower, upper)) * enorm;
                row[k] = w;
                if (w > 0)
                {
                    if (first < 0)
                    {
                        first = k;
                    }

                    last = k;
                }
            }

            if (first < 0)
            {
                bands[m] = new MelBand(0, Array.Empty<double>());
            }
            else
            {
                bands[m] = new MelBand(first, row[first..(last + 1)]);
            }
        }

        return bands;
    }

    /// <summary>Output of the shared STFT pass.</summary>
    public sealed class FrontEndResult
    {
        /// <summary>Frames at hop 256: 1 + n / 256.</summary>
        public int Frames256 { get; init; }

        /// <summary>Frames at hop 512: 1 + n / 512 (the even hop-256 frames).</summary>
        public int Frames512 { get; init; }

        /// <summary>Mel power spectrogram at hop 256, frame-major [t * 128 + m].</summary>
        public float[] MelPower { get; init; } = Array.Empty<float>();

        /// <summary>|STFT| at hop 512, bin-major [bin * Frames512 + t], for HPSS.</summary>
        public float[] Mag512 { get; init; } = Array.Empty<float>();
    }

    private sealed class FrameBuffers
    {
        public readonly double[] Frame = new double[NFft];
        public readonly double[] Scratch = new double[NFft];
        public readonly double[] Re = new double[NBins];
        public readonly double[] Im = new double[NBins];
    }

    /// <summary>Windowed, zero-padded (center=True, pad_mode="constant") STFT frame t at the given hop.</summary>
    internal static void StftFrame(double[] y, long center, double[] window, double[] frame, double[] scratch, double[] re, double[] im)
    {
        long start = center - NFft / 2;
        int n = y.Length;
        for (int j = 0; j < NFft; j++)
        {
            long idx = start + j;
            frame[j] = (ulong)idx < (ulong)n ? y[idx] * window[j] : 0.0;
        }

        Fft.Get(NFft).RealForward(frame, re, im, scratch);
    }

    /// <summary>
    /// One STFT pass (n_fft 2048, Hann, centered, zero padded) at hop 256 that feeds both onset
    /// envelopes (mel at hop 256 and, via even frames, hop 512) and the HPSS magnitudes (hop 512).
    /// Frame t at hop 512 is exactly frame 2t at hop 256, so nothing is computed twice.
    /// </summary>
    public static FrontEndResult FrontEnd(double[] y, double sr, CancellationToken ct)
    {
        int n = y.Length;
        int t256 = 1 + n / 256;
        int t512 = 1 + n / 512;
        var window = HannPeriodic(NFft);
        var mel = MelFilterBank(sr);
        var melPow = new float[(long)t256 * NMels];
        var mag = new float[(long)NBins * t512];
        var po = new ParallelOptions { CancellationToken = ct };

        Parallel.For(0, t256, po, () => new FrameBuffers(), (t, _, b) =>
        {
            StftFrame(y, (long)t * 256, window, b.Frame, b.Scratch, b.Re, b.Im);
            var re = b.Re;
            var im = b.Im;
            var pow = b.Frame; // reuse as the power buffer
            for (int k = 0; k < NBins; k++)
            {
                double p = re[k] * re[k] + im[k] * im[k];
                pow[k] = p;
            }

            long off = (long)t * NMels;
            for (int m = 0; m < NMels; m++)
            {
                var band = mel[m];
                double acc = 0;
                var w = band.Weights;
                for (int k = 0; k < w.Length; k++)
                {
                    acc += w[k] * pow[band.Start + k];
                }

                melPow[off + m] = (float)acc;
            }

            if ((t & 1) == 0)
            {
                int tt = t >> 1;
                for (int k = 0; k < NBins; k++)
                {
                    mag[(long)k * t512 + tt] = (float)Math.Sqrt(pow[k]);
                }
            }

            return b;
        }, _ => { });

        return new FrontEndResult { Frames256 = t256, Frames512 = t512, MelPower = melPow, Mag512 = mag };
    }

    /// <summary>
    /// power_to_db(S, ref=1, amin=1e-10, top_db=80) over the selected frames (every
    /// <paramref name="frameStride"/>-th frame of a frame-major mel matrix).
    /// </summary>
    public static double[] PowerToDb(float[] melPower, int frames, int frameStride, out int outFrames)
    {
        outFrames = (frames + frameStride - 1) / frameStride;
        var db = new double[(long)outFrames * NMels];
        double max = double.NegativeInfinity;
        for (int t = 0; t < outFrames; t++)
        {
            long src = (long)t * frameStride * NMels;
            long dst = (long)t * NMels;
            for (int m = 0; m < NMels; m++)
            {
                double v = 10.0 * Math.Log10(Math.Max(1e-10, melPower[src + m]));
                db[dst + m] = v;
                if (v > max)
                {
                    max = v;
                }
            }
        }

        double floor = max - 80.0;
        for (long i = 0; i < db.Length; i++)
        {
            if (db[i] < floor)
            {
                db[i] = floor;
            }
        }

        return db;
    }

    /// <summary>
    /// onset_strength(..., aggregate=np.median, lag=1, max_size=1, center=True) from a dB mel
    /// matrix: median over bands of the positive first difference, front-padded by
    /// lag + n_fft // (2 * hop) frames and trimmed to the frame count.
    /// </summary>
    public static double[] OnsetStrengthMedian(double[] db, int frames, int hop)
    {
        int pad = 1 + NFft / (2 * hop);
        var env = new double[frames];
        var tmp = new double[NMels];
        for (int t = pad; t < frames; t++)
        {
            long a = (long)(t - pad) * NMels; // S[:, j]
            long b = a + NMels; // S[:, j + 1]
            for (int m = 0; m < NMels; m++)
            {
                tmp[m] = Math.Max(0.0, db[b + m] - db[a + m]);
            }

            Array.Sort(tmp);
            env[t] = (tmp[NMels / 2 - 1] + tmp[NMels / 2]) / 2.0;
        }

        return env;
    }

    /// <summary>
    /// librosa.onset.onset_detect(onset_envelope=env, sr, hop_length, backtrack=False,
    /// normalize=True) -> frame indices.
    /// </summary>
    /// <summary>Percentile of the onset envelope treated as full scale when picking peaks.</summary>
    public static double NormPercentile = 0.98;

    /// <summary>How far above its neighbourhood a peak must rise to count as an onset.</summary>
    public static double PeakDelta = 0.07;

    public static int[] OnsetDetect(double[] env, double sr, int hop)
    {
        int n = env.Length;
        if (n == 0)
        {
            return Array.Empty<int>();
        }

        double min = double.PositiveInfinity, max;
        foreach (var v in env)
        {
            min = Math.Min(min, v);
        }

        var x = new double[n];
        max = double.NegativeInfinity;
        for (int i = 0; i < n; i++)
        {
            x[i] = env[i] - min;
            max = Math.Max(max, x[i]);
        }

        // Scale by a high percentile rather than the single loudest frame: one huge hit would
        // otherwise push every ordinary note under the threshold in a loud, dense mix.
        var sortedX = (double[])x.Clone();
        Array.Sort(sortedX);
        double p = sortedX[Math.Min(n - 1, (int)(n * NormPercentile))];
        double denom = Math.Max(p, max * 0.05) + Tiny32;
        bool any = false;
        for (int i = 0; i < n; i++)
        {
            x[i] = Math.Min(x[i] / denom, 1.5);
            if (!double.IsFinite(x[i]))
            {
                return Array.Empty<int>();
            }

            any |= x[i] != 0;
        }

        if (!any)
        {
            return Array.Empty<int>();
        }

        // Defaults from onset_detect, e.g. pre_max = 0.03 * sr // hop_length, then ceil'd.
        int preMax = (int)Math.Ceiling(Math.Floor(0.03 * sr / hop));
        int postMax = (int)Math.Ceiling(Math.Floor(0.00 * sr / hop) + 1);
        int preAvg = (int)Math.Ceiling(Math.Floor(0.10 * sr / hop));
        int postAvg = (int)Math.Ceiling(Math.Floor(0.10 * sr / hop) + 1);
        int wait = (int)Math.Ceiling(Math.Floor(0.03 * sr / hop));
        return PeakPickGreedy(x, preMax, postMax, preAvg, postAvg, PeakDelta, wait);
    }

    /// <summary>librosa.util.peak_pick(method="greedy"), sparse output.</summary>
    public static int[] PeakPickGreedy(double[] x, int preMax, int postMax, int preAvg, int postAvg, double delta, int wait)
    {
        int n = x.Length;
        var peaks = new System.Collections.Generic.List<int>();
        if (n == 0)
        {
            return peaks.ToArray();
        }

        bool p0 = x[0] >= Max(x, 0, Math.Min(postMax, n)) && x[0] >= Mean(x, 0, Math.Min(postAvg, n)) + delta;
        int i;
        if (p0)
        {
            peaks.Add(0);
            i = wait + 1;
        }
        else
        {
            i = 1;
        }

        while (i < n)
        {
            double maxn = Max(x, Math.Max(0, i - preMax), Math.Min(i + postMax, n));
            if (x[i] != maxn)
            {
                i++;
                continue;
            }

            double avgn = Mean(x, Math.Max(0, i - preAvg), Math.Min(i + postAvg, n));
            if (!(x[i] >= avgn + delta))
            {
                i++;
                continue;
            }

            peaks.Add(i);
            i += wait + 1;
        }

        return peaks.ToArray();
    }

    private static double Max(double[] x, int s, int e)
    {
        double m = double.NegativeInfinity;
        for (int i = s; i < e; i++)
        {
            if (x[i] > m)
            {
                m = x[i];
            }
        }

        return m;
    }

    private static double Mean(double[] x, int s, int e)
    {
        double acc = 0;
        for (int i = s; i < e; i++)
        {
            acc += x[i];
        }

        return acc / (e - s);
    }
}
