using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Charts.Learn;

/// <summary>
/// librosa.beat.beat_track(onset_envelope=..., trim=False) from librosa 1.0.1: global tempo
/// from the mean autocorrelation tempogram with a log-normal prior around 120 BPM, then Ellis'
/// dynamic-programming beat tracker. Ported from the installed source, quirks included (for
/// example the local score never uses the first envelope sample).
/// </summary>
public static class BeatTracker
{
    public const double StartBpm = 120.0;
    public const double StdBpm = 1.0;
    public const double AcSize = 8.0;
    public const double MaxTempo = 320.0;
    public const double Tightness = 100.0;

    /// <summary>Returns (bpm, beat frame indices). bpm is 0 and no beats when the envelope is silent.</summary>
    public static (double Bpm, int[] Beats) Track(double[] env, double sr, int hop, CancellationToken ct = default)
    {
        bool any = false;
        foreach (var v in env)
        {
            if (v != 0)
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return (0.0, Array.Empty<int>());
        }

        double bpm = Tempo(env, sr, hop, ct);
        ct.ThrowIfCancellationRequested();
        return (bpm, BeatFrames(env, bpm, sr / hop));
    }

    /// <summary>librosa.feature.tempo(onset_envelope, sr, hop_length, start_bpm=120) (aggregate = mean).</summary>
    public static double Tempo(double[] env, double sr, int hop, CancellationToken ct = default)
    {
        // win_length = time_to_frames(8.0): int(8.0 * sr) // hop
        int win = (int)((long)(AcSize * sr) / hop);
        var tg = MeanTempogram(env, win, ct);

        double best = double.NegativeInfinity;
        int bestIdx = 0;
        double log2Start = Math.Log2(StartBpm);
        var bpms = TempoFrequencies(win, sr, hop);
        int maxIdx = 0;
        for (int k = 0; k < win; k++)
        {
            if (bpms[k] < MaxTempo)
            {
                maxIdx = k;
                break;
            }
        }

        for (int k = 0; k < win; k++)
        {
            double logprior = k < maxIdx || double.IsInfinity(bpms[k])
                ? double.NegativeInfinity
                : -0.5 * Math.Pow((Math.Log2(bpms[k]) - log2Start) / StdBpm, 2);
            double score = double.LogP1(1e6 * tg[k]) + logprior;
            if (score > best)
            {
                best = score;
                bestIdx = k;
            }
        }

        return bpms[bestIdx];
    }

    /// <summary>librosa.tempo_frequencies: bin 0 is inf, then 60 sr / (hop k).</summary>
    public static double[] TempoFrequencies(int nBins, double sr, int hop)
    {
        var f = new double[nBins];
        f[0] = double.PositiveInfinity;
        for (int k = 1; k < nBins; k++)
        {
            f[k] = 60.0 * sr / (hop * (double)k);
        }

        return f;
    }

    /// <summary>
    /// Time-averaged tempogram(onset_envelope, win_length, center=True, window="hann",
    /// norm=inf): linear-ramp padding, Hann-windowed autocorrelation per frame, each frame
    /// normalized by its max, then the mean over frames.
    /// </summary>
    public static double[] MeanTempogram(double[] env, int win, CancellationToken ct = default)
    {
        int n = env.Length;
        int half = win / 2;
        var padded = new double[n + 2 * half];
        double edgeL = env[0], edgeR = env[n - 1];
        for (int i = 0; i < half; i++)
        {
            padded[i] = i * (edgeL / half);
            padded[half + n + i] = (half - 1 - i) * (edgeR / half);
        }

        Array.Copy(env, 0, padded, half, n);
        var window = Spectral.HannPeriodic(win);

        int nfft = 4;
        while (nfft < 2 * win - 1)
        {
            nfft <<= 1;
        }

        var fft = Fft.Get(nfft);
        var total = new double[win];
        var gate = new object();
        var po = new ParallelOptions { CancellationToken = ct };
        Parallel.For(0, n, po,
            () => (Sum: new double[win], Buf: new double[nfft], Scratch: new double[nfft], Re: new double[nfft / 2 + 1], Im: new double[nfft / 2 + 1]),
            (t, _, s) =>
            {
                Array.Clear(s.Buf);
                for (int j = 0; j < win; j++)
                {
                    s.Buf[j] = padded[t + j] * window[j];
                }

                fft.RealForward(s.Buf, s.Re, s.Im, s.Scratch);
                for (int k = 0; k < s.Re.Length; k++)
                {
                    s.Re[k] = s.Re[k] * s.Re[k] + s.Im[k] * s.Im[k];
                    s.Im[k] = 0;
                }

                fft.RealInverse(s.Re, s.Im, s.Buf, s.Scratch);
                double max = 0;
                for (int j = 0; j < win; j++)
                {
                    max = Math.Max(max, Math.Abs(s.Buf[j]));
                }

                if (max < 2.2250738585072014e-308) // tiny(float64)
                {
                    max = 1;
                }

                for (int j = 0; j < win; j++)
                {
                    s.Sum[j] += s.Buf[j] / max;
                }

                return s;
            },
            s =>
            {
                lock (gate)
                {
                    for (int j = 0; j < win; j++)
                    {
                        total[j] += s.Sum[j];
                    }
                }
            });

        for (int j = 0; j < win; j++)
        {
            total[j] /= n;
        }

        return total;
    }

    /// <summary>__beat_tracker with a static tempo and trim=False.</summary>
    public static int[] BeatFrames(double[] env, double bpm, double frameRate)
    {
        int n = env.Length;

        // __normalize_onsets: divide by the sample standard deviation (ddof=1).
        double mean = 0;
        foreach (var v in env)
        {
            mean += v;
        }

        mean /= n;
        double ss = 0;
        foreach (var v in env)
        {
            ss += (v - mean) * (v - mean);
        }

        double std = n > 1 ? Math.Sqrt(ss / (n - 1)) : double.NaN;
        var onset = new double[n];
        for (int i = 0; i < n; i++)
        {
            onset[i] = (float)(env[i] / (std + Spectral.Tiny32)); // librosa keeps this float32
        }

        double fpb = NumpyCompat.Rint(frameRate * 60.0 / bpm);
        var local = LocalScore(onset, fpb);
        var (backlink, cumscore) = Dp(local, fpb, Tightness);
        int tail = LastBeat(cumscore);

        var beats = new bool[n];
        for (int k = tail; k >= 0; k = backlink[k])
        {
            beats[k] = true;
        }

        // __trim_beats with trim=False: threshold 0, drop leading/trailing silent frames.
        for (int k = 0; k < n && local[k] <= 0; k++)
        {
            beats[k] = false;
        }

        for (int k = n - 1; k >= 0 && local[k] <= 0; k--)
        {
            beats[k] = false;
        }

        var list = new List<int>();
        for (int k = 0; k < n; k++)
        {
            if (beats[k])
            {
                list.Add(k);
            }
        }

        return list.ToArray();
    }

    /// <summary>__beat_local_score, static tempo: a Gaussian "same" convolution (with librosa's off-by-one).</summary>
    public static double[] LocalScore(double[] onset, double fpb)
    {
        int n = onset.Length;
        int f = (int)fpb;
        int kLen = 2 * f + 1;
        var window = new double[kLen];
        for (int k = 0; k < kLen; k++)
        {
            double v = (-fpb + k) * 32.0 / fpb;
            window[k] = Math.Exp(-0.5 * v * v);
        }

        var local = new double[n];
        int h = kLen / 2;
        for (int i = 0; i < n; i++)
        {
            double acc = 0;
            int k0 = Math.Max(0, i + h - n + 1), k1 = Math.Min(i + h, kLen);
            for (int k = k0; k < k1; k++)
            {
                // localscore is a float32 array: numba rounds after every add, so far-off
                // Gaussian tails underflow to exactly 0 (which decides the edge trimming).
                acc = (float)(acc + window[k] * onset[i + h - k]);
            }

            local[i] = acc;
        }

        return local;
    }

    /// <summary>__beat_track_dp.</summary>
    public static (int[] Backlink, double[] Cumscore) Dp(double[] local, double fpb, double tightness)
    {
        int n = local.Length;
        var backlink = new int[n];
        var cumscore = new double[n];
        double maxLocal = double.NegativeInfinity;
        foreach (var v in local)
        {
            maxLocal = Math.Max(maxLocal, v);
        }

        double scoreThresh = 0.01 * maxLocal;
        bool firstBeat = true;
        backlink[0] = -1;
        cumscore[0] = local[0];
        double logFpb = Math.Log(fpb);
        int hi = (int)NumpyCompat.Rint(fpb / 2); // numba round(): half to even
        for (int i = 0; i < n; i++)
        {
            double best = double.NegativeInfinity;
            int beatLocation = -1;
            int stop = (int)(i - 2 * fpb - 1); // int() truncates toward zero
            for (int loc = i - hi; loc > stop; loc--)
            {
                if (loc < 0)
                {
                    break;
                }

                double d = Math.Log(i - loc) - logFpb;
                double score = cumscore[loc] - tightness * d * d;
                if (score > best)
                {
                    best = score;
                    beatLocation = loc;
                }
            }

            cumscore[i] = (float)(beatLocation >= 0 ? local[i] + best : local[i]); // float32 array
            if (firstBeat && local[i] < scoreThresh)
            {
                backlink[i] = -1;
            }
            else
            {
                backlink[i] = beatLocation;
                firstBeat = false;
            }
        }

        return (backlink, cumscore);
    }

    /// <summary>__last_beat: last local max of the cumulative score above half the median local max.</summary>
    public static int LastBeat(double[] cumscore)
    {
        int n = cumscore.Length;
        var isMax = new bool[n];
        var vals = new List<double>();
        for (int i = 0; i < n; i++)
        {
            bool m;
            if (i == n - 1)
            {
                m = n >= 2 && cumscore[i] > cumscore[i - 1];
            }
            else if (i == 0)
            {
                m = false; // numba stencil leaves the border at 0
            }
            else
            {
                m = cumscore[i] > cumscore[i - 1] && cumscore[i] >= cumscore[i + 1];
            }

            isMax[i] = m;
            if (m)
            {
                vals.Add(cumscore[i]);
            }
        }

        double median = vals.Count > 0 ? NumpyCompat.Median(vals.ToArray()) : double.NaN;
        double threshold = 0.5 * median;
        for (int i = n - 1; i >= 0; i--)
        {
            if (isMax[i] && cumscore[i] >= threshold)
            {
                return i;
            }
        }

        return n - 1;
    }
}
