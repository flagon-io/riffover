using System;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Charts.Learn;

/// <summary>
/// Band-limited resampler: Kaiser-windowed sinc, evaluated exactly per output sample (polyphase
/// when the rate ratio is a small fraction, e.g. 44100 -> 22050 or 48000 -> 22050).
///
/// Stands in for librosa's default soxr "HQ" resampler. Not bit-identical: soxr HQ keeps a
/// ~91% passband with a steep transition into Nyquist; this filter has the same passband edge
/// and stopband start, linear phase, no delay, and ~110 dB stopband. Differences are far below
/// anything the onset/beat analysis can see.
/// </summary>
public static class Resampler
{
    private const double PassbandEdge = 0.91; // fraction of the lower Nyquist kept flat
    private const double StopbandAttenuationDb = 110;

    /// <summary>Output length the way librosa.resample(fix=True) sizes it: ceil(n * ratio).</summary>
    public static long OutputLength(long n, int fromRate, int toRate)
    {
        long g = Gcd(fromRate, toRate);
        long up = toRate / g, down = fromRate / g;
        return (n * up + down - 1) / down;
    }

    public static double[] Resample(ReadOnlySpan<float> x, int fromRate, int toRate, CancellationToken ct = default)
    {
        if (fromRate <= 0 || toRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fromRate), "Sample rates must be positive.");
        }

        var input = new double[x.Length];
        for (int i = 0; i < x.Length; i++)
        {
            input[i] = x[i];
        }

        if (fromRate == toRate)
        {
            return input;
        }

        return Resample(input, fromRate, toRate, ct);
    }

    public static double[] Resample(double[] input, int fromRate, int toRate, CancellationToken ct = default)
    {
        if (fromRate == toRate)
        {
            return (double[])input.Clone();
        }

        long g = Gcd(fromRate, toRate);
        int up = (int)(toRate / g), down = (int)(fromRate / g);
        long nOut = OutputLength(input.Length, fromRate, toRate);

        // Filter in units of input samples. Cutoff halfway through the transition band.
        double ratio = (double)toRate / fromRate;
        double nyqFrac = Math.Min(1.0, ratio); // lower Nyquist relative to the input Nyquist
        double transition = (1.0 - PassbandEdge) * nyqFrac; // as a fraction of the input Nyquist
        double cutoff = (1.0 + PassbandEdge) / 2.0 * nyqFrac; // fc / input Nyquist
        double a = StopbandAttenuationDb;
        double beta = a > 50 ? 0.1102 * (a - 8.7) : 0.5842 * Math.Pow(a - 21, 0.4) + 0.07886 * (a - 21);
        // Kaiser length estimate: N = (A - 8) / (2.285 * dw), dw in rad/sample.
        double dw = Math.PI * transition;
        int halfLen = (int)Math.Ceiling((a - 8) / (2.285 * dw) / 2.0) + 1;
        double i0Beta = BesselI0(beta);

        // Polyphase table when the number of phases is manageable; otherwise evaluate directly.
        bool table = up <= 4096;
        int taps = 2 * halfLen;
        double[]? coeffs = null;
        if (table)
        {
            coeffs = new double[up * taps];
            for (int p = 0; p < up; p++)
            {
                double frac = (double)p / up; // output position = base + frac (input samples)
                for (int k = 0; k < taps; k++)
                {
                    // tap k is input sample base - halfLen + 1 + k
                    double dt = (k - halfLen + 1) - frac;
                    coeffs[p * taps + k] = Kernel(dt, cutoff, halfLen, beta, i0Beta);
                }
            }
        }

        var output = new double[nOut];
        int n = input.Length;
        var po = new ParallelOptions { CancellationToken = ct };
        const int block = 16384;
        int blocks = (int)((nOut + block - 1) / block);
        Parallel.For(0, blocks, po, b =>
        {
            long s = (long)b * block, e = Math.Min(nOut, s + block);
            for (long o = s; o < e; o++)
            {
                long num = o * down;
                long baseIdx = num / up;
                int phase = (int)(num % up);
                long first = baseIdx - halfLen + 1;
                double acc = 0;
                if (coeffs != null)
                {
                    int off = phase * taps;
                    for (int k = 0; k < taps; k++)
                    {
                        long idx = first + k;
                        if ((ulong)idx < (ulong)n)
                        {
                            acc += coeffs[off + k] * input[idx];
                        }
                    }
                }
                else
                {
                    double frac = (double)phase / up;
                    for (int k = 0; k < taps; k++)
                    {
                        long idx = first + k;
                        if ((ulong)idx < (ulong)n)
                        {
                            acc += Kernel((k - halfLen + 1) - frac, cutoff, halfLen, beta, i0Beta) * input[idx];
                        }
                    }
                }

                output[o] = acc;
            }
        });

        return output;
    }

    private static double Kernel(double dt, double cutoff, int halfLen, double beta, double i0Beta)
    {
        // Ideal lowpass at `cutoff` (fraction of input Nyquist): cutoff * sinc(cutoff * dt).
        double x = cutoff * dt;
        double sinc = Math.Abs(x) < 1e-12 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);
        double r = dt / halfLen;
        if (Math.Abs(r) >= 1)
        {
            return 0;
        }

        double w = BesselI0(beta * Math.Sqrt(1 - r * r)) / i0Beta;
        return cutoff * sinc * w;
    }

    private static double BesselI0(double x)
    {
        double sum = 1, term = 1, q = x * x / 4;
        for (int k = 1; k < 200; k++)
        {
            term *= q / ((double)k * k);
            sum += term;
            if (term < sum * 1e-17)
            {
                break;
            }
        }

        return sum;
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }
}
