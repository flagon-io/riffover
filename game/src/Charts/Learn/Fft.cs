using System;
using System.Collections.Concurrent;

namespace Riffover.Charts.Learn;

/// <summary>
/// Radix-2 FFT plan for one power-of-two size. Plans are immutable and thread-safe; scratch
/// buffers are the caller's. Real transforms use the half-size complex packing trick.
/// </summary>
public sealed class Fft
{
    private static readonly ConcurrentDictionary<int, Fft> Plans = new();

    private readonly int[] _rev;
    private readonly double[] _cos; // twiddles for the half-size complex transform
    private readonly double[] _sin;
    private readonly double[] _rcos; // twiddles e^{-2 pi i k / N} for real packing
    private readonly double[] _rsin;

    /// <summary>Real transform length N (the complex transform inside is N/2).</summary>
    public int N { get; }

    private int M => N / 2;

    private Fft(int n)
    {
        if (n < 4 || (n & (n - 1)) != 0)
        {
            throw new ArgumentException("FFT size must be a power of two >= 4", nameof(n));
        }

        N = n;
        int m = n / 2;
        _rev = new int[m];
        int bits = 0;
        while ((1 << bits) < m)
        {
            bits++;
        }

        for (int i = 0; i < m; i++)
        {
            int r = 0;
            for (int b = 0; b < bits; b++)
            {
                r |= ((i >> b) & 1) << (bits - 1 - b);
            }

            _rev[i] = r;
        }

        _cos = new double[m / 2 > 0 ? m / 2 : 1];
        _sin = new double[_cos.Length];
        for (int k = 0; k < m / 2; k++)
        {
            double a = -2 * Math.PI * k / m;
            _cos[k] = Math.Cos(a);
            _sin[k] = Math.Sin(a);
        }

        _rcos = new double[m + 1];
        _rsin = new double[m + 1];
        for (int k = 0; k <= m; k++)
        {
            double a = -2 * Math.PI * k / n;
            _rcos[k] = Math.Cos(a);
            _rsin[k] = Math.Sin(a);
        }
    }

    public static Fft Get(int n) => Plans.GetOrAdd(n, static k => new Fft(k));

    /// <summary>In-place forward complex FFT of length N/2 (exponent sign -1), unscaled.</summary>
    private void ComplexForward(Span<double> re, Span<double> im, bool inverse)
    {
        int m = M;
        for (int i = 0; i < m; i++)
        {
            int j = _rev[i];
            if (j > i)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        double sgn = inverse ? -1 : 1;
        for (int size = 2; size <= m; size <<= 1)
        {
            int half = size >> 1;
            int tstep = m / size;
            for (int start = 0; start < m; start += size)
            {
                int k = 0;
                for (int j = start; j < start + half; j++, k += tstep)
                {
                    double wr = _cos[k], wi = sgn * _sin[k];
                    int l = j + half;
                    double xr = re[l] * wr - im[l] * wi;
                    double xi = re[l] * wi + im[l] * wr;
                    re[l] = re[j] - xr;
                    im[l] = im[j] - xi;
                    re[j] += xr;
                    im[j] += xi;
                }
            }
        }
    }

    /// <summary>
    /// rfft: x (length N) -> outRe/outIm (length N/2+1). scratch must hold N doubles.
    /// </summary>
    public void RealForward(ReadOnlySpan<double> x, Span<double> outRe, Span<double> outIm, Span<double> scratch)
    {
        int m = M;
        var zr = scratch.Slice(0, m);
        var zi = scratch.Slice(m, m);
        for (int k = 0; k < m; k++)
        {
            zr[k] = x[2 * k];
            zi[k] = x[2 * k + 1];
        }

        ComplexForward(zr, zi, inverse: false);

        // X[k] = (Z[k] + conj Z[m-k]) / 2 + W^k (Z[k] - conj Z[m-k]) / (2i)
        double z0r = zr[0], z0i = zi[0];
        outRe[0] = z0r + z0i;
        outIm[0] = 0;
        outRe[m] = z0r - z0i;
        outIm[m] = 0;
        for (int k = 1; k <= m / 2; k++)
        {
            int j = m - k;
            double ar = zr[k], ai = zi[k];
            double br = zr[j], bi = -zi[j]; // conj Z[m-k]
            double er = (ar + br) * 0.5, ei = (ai + bi) * 0.5; // even part
            double dr = (ar - br) * 0.5, di = (ai - bi) * 0.5;
            // odd = d / i = (di, -dr)
            double or_ = di, oi = -dr;
            double wr = _rcos[k], wi = _rsin[k];
            double tr = or_ * wr - oi * wi, ti = or_ * wi + oi * wr;
            outRe[k] = er + tr;
            outIm[k] = ei + ti;
            // X[m-k] = conj(E[k]) + W^{m-k} conj(O[k]); W^{m-k} = -conj(W^k)
            double cwr = -wr, cwi = wi;
            double ocr = or_, oci = -oi;
            double t2r = ocr * cwr - oci * cwi, t2i = ocr * cwi + oci * cwr;
            outRe[j] = er + t2r;
            outIm[j] = -ei + t2i;
        }
    }

    /// <summary>
    /// irfft: X (length N/2+1) -> x (length N), scaled by 1/N like numpy/scipy. Imaginary parts
    /// of the DC and Nyquist bins are ignored. scratch must hold N doubles.
    /// </summary>
    public void RealInverse(ReadOnlySpan<double> re, ReadOnlySpan<double> im, Span<double> x, Span<double> scratch)
    {
        int m = M;
        var zr = scratch.Slice(0, m);
        var zi = scratch.Slice(m, m);
        for (int k = 0; k < m; k++)
        {
            int j = m - k;
            double ar = re[k], ai = k == 0 ? 0 : im[k];
            double br = re[j], bi = j == m ? 0 : -im[j]; // conj X[m-k]
            double fer = (ar + br) * 0.5, fei = (ai + bi) * 0.5;
            double dr = (ar - br) * 0.5, di = (ai - bi) * 0.5;
            // Fo = d * e^{+2 pi i k / N} = d * conj(W^k)
            double wr = _rcos[k], wi = -_rsin[k];
            double for_ = dr * wr - di * wi, foi = dr * wi + di * wr;
            // Z = Fe + i Fo
            zr[k] = fer - foi;
            zi[k] = fei + for_;
        }

        ComplexForward(zr, zi, inverse: true);
        double scale = 1.0 / m;
        for (int k = 0; k < m; k++)
        {
            x[2 * k] = zr[k] * scale;
            x[2 * k + 1] = zi[k] * scale;
        }
    }
}
