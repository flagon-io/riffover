using System;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Charts.Learn;

/// <summary>
/// librosa.effects.harmonic(y, margin=2.0): STFT (2048 / hop 512 / Hann, centered), median
/// filters of width 31 across time (harmonic) and frequency (percussive) with scipy's
/// "reflect" edges, a power-2 soft mask against 2x the percussive estimate, and an iSTFT with
/// window-sum-square normalization.
/// </summary>
public static class Hpss
{
    public const int Kernel = 31;
    public const double Margin = 2.0;
    private const int Hop = 512;

    public static double[] Harmonic(double[] y, Spectral.FrontEndResult fe, CancellationToken ct = default)
    {
        int n = y.Length;
        int frames = fe.Frames512;
        int nb = Spectral.NBins;
        var mag = fe.Mag512;
        var po = new ParallelOptions { CancellationToken = ct };

        // Harmonic estimate: median across time, one row per frequency bin.
        var harm = new float[mag.Length];
        Parallel.For(0, nb, po, () => new float[Kernel], (k, _, buf) =>
        {
            MedianFilter(mag.AsSpan(k * frames, frames), harm.AsSpan(k * frames, frames), Kernel, buf);
            return buf;
        }, _ => { });

        var window = Spectral.HannPeriodic(Spectral.NFft);
        int olaLen = Spectral.NFft + Hop * (frames - 1);
        var ola = new double[olaLen];

        // Frames t and t + 4 don't overlap (n_fft / hop = 4), so each phase can add in parallel.
        for (int phase = 0; phase < 4; phase++)
        {
            int count = (frames - phase + 3) / 4;
            if (count <= 0)
            {
                continue;
            }

            Parallel.For(0, count, po, () => new HpssBuffers(), (j, _, b) =>
            {
                int t = phase + 4 * j;
                Spectral.StftFrame(y, (long)t * Hop, window, b.Frame, b.Scratch, b.Re, b.Im);
                for (int k = 0; k < nb; k++)
                {
                    b.Col[k] = mag[(long)k * frames + t];
                }

                MedianFilter(b.Col, b.Perc, Kernel, b.Win);
                for (int k = 0; k < nb; k++)
                {
                    double mask = SoftMask(harm[(long)k * frames + t], b.Perc[k] * Margin);
                    b.Re[k] *= mask;
                    b.Im[k] *= mask;
                }

                Fft.Get(Spectral.NFft).RealInverse(b.Re, b.Im, b.Frame, b.Scratch);
                long start = (long)t * Hop;
                for (int i = 0; i < Spectral.NFft; i++)
                {
                    ola[start + i] += b.Frame[i] * window[i];
                }

                return b;
            }, _ => { });
        }

        // Window sum-square for the same frames.
        var wss = new double[olaLen];
        for (int t = 0; t < frames; t++)
        {
            long start = (long)t * Hop;
            for (int i = 0; i < Spectral.NFft; i++)
            {
                wss[start + i] += window[i] * window[i];
            }
        }

        var outp = new double[n];
        int off = Spectral.NFft / 2;
        for (int i = 0; i < n; i++)
        {
            long s = off + i;
            if (s >= olaLen)
            {
                break;
            }

            double w = wss[s];
            outp[i] = w > Spectral.Tiny32 ? ola[s] / w : ola[s];
        }

        return outp;
    }

    private sealed class HpssBuffers
    {
        public readonly double[] Frame = new double[Spectral.NFft];
        public readonly double[] Scratch = new double[Spectral.NFft];
        public readonly double[] Re = new double[Spectral.NBins];
        public readonly double[] Im = new double[Spectral.NBins];
        public readonly float[] Col = new float[Spectral.NBins];
        public readonly float[] Perc = new float[Spectral.NBins];
        public readonly float[] Win = new float[Kernel];
    }

    /// <summary>librosa.util.softmask(X, X_ref, power=2, split_zeros=False) for one element.</summary>
    public static double SoftMask(double x, double xRef)
    {
        double z = Math.Max(x, xRef);
        if (z < Spectral.Tiny32)
        {
            return 0.0;
        }

        double a = x / z, b = xRef / z;
        a *= a;
        b *= b;
        return a / (a + b);
    }

    /// <summary>
    /// scipy.ndimage.median_filter(x, size, mode="reflect") along one axis, as a sliding window
    /// kept sorted (O(size) per step). size must be odd.
    /// </summary>
    public static void MedianFilter(ReadOnlySpan<float> x, Span<float> outp, int size, float[] sorted)
    {
        int n = x.Length;
        if (n == 0)
        {
            return;
        }

        int h = size / 2;
        for (int j = 0; j < size; j++)
        {
            sorted[j] = x[Reflect(j - h, n)];
        }

        Array.Sort(sorted, 0, size);
        outp[0] = sorted[h];
        for (int i = 1; i < n; i++)
        {
            float leaving = x[Reflect(i - 1 - h, n)];
            float entering = x[Reflect(i + h, n)];
            if (leaving != entering)
            {
                // Remove `leaving`.
                int p = Array.BinarySearch(sorted, 0, size, leaving);
                // Shift to insert `entering` while closing the gap.
                if (entering > leaving)
                {
                    while (p + 1 < size && sorted[p + 1] < entering)
                    {
                        sorted[p] = sorted[p + 1];
                        p++;
                    }
                }
                else
                {
                    while (p > 0 && sorted[p - 1] > entering)
                    {
                        sorted[p] = sorted[p - 1];
                        p--;
                    }
                }

                sorted[p] = entering;
            }

            outp[i] = sorted[h];
        }
    }

    /// <summary>scipy "reflect" (half-sample symmetric: d c b a | a b c d | d c b a).</summary>
    private static int Reflect(int i, int n)
    {
        if ((uint)i < (uint)n)
        {
            return i;
        }

        int period = 2 * n;
        int m = i % period;
        if (m < 0)
        {
            m += period;
        }

        return m < n ? m : period - 1 - m;
    }
}
