using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Riffover.Charts.Learn;

/// <summary>
/// The handful of numpy / Python numeric semantics the chart rules depend on, reproduced
/// exactly: percentile interpolation, median, the two different "round" functions, rint,
/// searchsorted, float arange, and Python's float repr for JSON.
/// </summary>
public static class NumpyCompat
{
    /// <summary>np.percentile(a, q) with the default "linear" method. q in 0..100.</summary>
    public static double Percentile(ReadOnlySpan<double> a, double q)
    {
        int n = a.Length;
        if (n == 0)
        {
            return double.NaN;
        }

        var sorted = a.ToArray();
        Array.Sort(sorted);
        return PercentileSorted(sorted, q);
    }

    /// <summary>Percentile of an already ascending-sorted array.</summary>
    public static double PercentileSorted(ReadOnlySpan<double> sorted, double q)
    {
        int n = sorted.Length;
        if (n == 0)
        {
            return double.NaN;
        }

        double quantile = q / 100.0;
        double virt = (n - 1) * quantile;
        if (virt >= n - 1)
        {
            return sorted[n - 1];
        }

        if (virt < 0)
        {
            return sorted[0];
        }

        double prev = Math.Floor(virt);
        double gamma = virt - prev;
        int i = (int)prev;
        double a = sorted[i];
        double b = sorted[i + 1];
        return Lerp(a, b, gamma);
    }

    /// <summary>numpy's _lerp: switches formula at t >= 0.5 for monotonicity.</summary>
    public static double Lerp(double a, double b, double t)
    {
        double diff = b - a;
        return t >= 0.5 ? b - diff * (1 - t) : a + diff * t;
    }

    /// <summary>np.median (mean of the two middle values for even lengths).</summary>
    public static double Median(ReadOnlySpan<double> a)
    {
        int n = a.Length;
        if (n == 0)
        {
            return double.NaN;
        }

        var sorted = a.ToArray();
        Array.Sort(sorted);
        return MedianSorted(sorted);
    }

    public static double MedianSorted(ReadOnlySpan<double> sorted)
    {
        int n = sorted.Length;
        if (n == 0)
        {
            return double.NaN;
        }

        int h = n / 2;
        return (n & 1) == 1 ? sorted[h] : (sorted[h - 1] + sorted[h]) / 2.0;
    }

    /// <summary>np.rint / Python round(x) for a float: round half to even.</summary>
    public static double Rint(double x) => Math.Round(x, MidpointRounding.ToEven);

    /// <summary>np.round(x, decimals): rint(x * 10^d) / 10^d (NOT correctly rounded).</summary>
    public static double NpRound(double x, int decimals)
    {
        double f = Math.Pow(10.0, decimals);
        return Rint(x * f) / f;
    }

    /// <summary>
    /// Python's round(x, ndigits) for floats: the exact binary value rounded half-to-even at
    /// ndigits decimals, then converted back to the nearest double.
    /// </summary>
    public static double PyRound(double x, int ndigits)
    {
        if (double.IsNaN(x) || double.IsInfinity(x) || x == 0)
        {
            return x;
        }

        if (ndigits < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ndigits));
        }

        // x = mant * 2^exp exactly.
        long bits = BitConverter.DoubleToInt64Bits(x);
        bool neg = bits < 0;
        int rawExp = (int)((bits >> 52) & 0x7FF);
        long frac = bits & 0xFFFFFFFFFFFFFL;
        long mant;
        int exp;
        if (rawExp == 0)
        {
            mant = frac;
            exp = -1074;
        }
        else
        {
            mant = frac | (1L << 52);
            exp = rawExp - 1075;
        }

        // y = x * 10^nd = mant * 10^nd * 2^exp; round y half-even to an integer.
        BigInteger num = new BigInteger(mant) * BigInteger.Pow(10, ndigits);
        BigInteger rounded;
        if (exp >= 0)
        {
            rounded = num << exp;
        }
        else
        {
            BigInteger den = BigInteger.One << -exp;
            BigInteger q = BigInteger.DivRem(num, den, out BigInteger r);
            BigInteger twice = r * 2;
            int cmp = twice.CompareTo(den);
            if (cmp > 0 || (cmp == 0 && !q.IsEven))
            {
                q += 1;
            }

            rounded = q;
        }

        string s = rounded.ToString(CultureInfo.InvariantCulture) + "E-" + ndigits.ToString(CultureInfo.InvariantCulture);
        double result = double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        return neg ? -result : result;
    }

    /// <summary>np.searchsorted(a, v, side='left') for ascending a.</summary>
    public static int SearchSortedLeft(ReadOnlySpan<double> a, double v)
    {
        int lo = 0, hi = a.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (a[mid] < v)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    /// <summary>np.arange(start, stop, step) for floats, filled the way numpy fills it.</summary>
    public static double[] Arange(double start, double stop, double step)
    {
        double lenD = Math.Ceiling((stop - start) / step);
        if (!(lenD > 0))
        {
            return Array.Empty<double>();
        }

        int len = checked((int)lenD);
        var r = new double[len];
        r[0] = start;
        if (len > 1)
        {
            double next = start + step;
            double delta = next - start;
            r[1] = next;
            for (int i = 2; i < len; i++)
            {
                r[i] = start + i * delta;
            }
        }

        return r;
    }

    /// <summary>np.sign for a double, as an int.</summary>
    public static int Sign(double x) => x > 0 ? 1 : (x < 0 ? -1 : 0);

    /// <summary>Indices that sort <paramref name="keys"/> ascending, stable (np.argsort kind="stable").</summary>
    public static int[] ArgSortStable(ReadOnlySpan<double> keys)
    {
        var idx = new int[keys.Length];
        for (int i = 0; i < idx.Length; i++)
        {
            idx[i] = i;
        }

        var k = keys.ToArray();
        // List.Sort isn't stable; a merge sort over indices is.
        MergeSort(idx, (a, b) => k[a].CompareTo(k[b]));
        return idx;
    }

    /// <summary>Stable sort of an index array by a comparison.</summary>
    public static void MergeSort(int[] items, Comparison<int> cmp)
    {
        if (items.Length < 2)
        {
            return;
        }

        var tmp = new int[items.Length];
        MergeSortRec(items, tmp, 0, items.Length, cmp);
    }

    private static void MergeSortRec(int[] a, int[] tmp, int lo, int hi, Comparison<int> cmp)
    {
        if (hi - lo < 2)
        {
            return;
        }

        int mid = (lo + hi) >>> 1;
        MergeSortRec(a, tmp, lo, mid, cmp);
        MergeSortRec(a, tmp, mid, hi, cmp);
        int i = lo, j = mid, k = lo;
        while (i < mid && j < hi)
        {
            // Take from the left on ties: stability.
            tmp[k++] = cmp(a[j], a[i]) < 0 ? a[j++] : a[i++];
        }

        while (i < mid)
        {
            tmp[k++] = a[i++];
        }

        while (j < hi)
        {
            tmp[k++] = a[j++];
        }

        Array.Copy(tmp, lo, a, lo, hi - lo);
    }

    /// <summary>Python's repr(float), as json.dumps writes it.</summary>
    public static string PyFloatRepr(double x)
    {
        if (double.IsNaN(x))
        {
            return "NaN";
        }

        if (double.IsPositiveInfinity(x))
        {
            return "Infinity";
        }

        if (double.IsNegativeInfinity(x))
        {
            return "-Infinity";
        }

        if (x == 0)
        {
            return BitConverter.DoubleToInt64Bits(x) < 0 ? "-0.0" : "0.0";
        }

        // Shortest round-trip digits from .NET, then re-laid-out the way Python does it.
        string shortest = x.ToString("R", CultureInfo.InvariantCulture);
        bool neg = shortest.StartsWith('-');
        if (neg)
        {
            shortest = shortest.Substring(1);
        }

        string mantissa = shortest;
        int exp10 = 0;
        int e = shortest.IndexOfAny(new[] { 'E', 'e' });
        if (e >= 0)
        {
            mantissa = shortest.Substring(0, e);
            exp10 = int.Parse(shortest.Substring(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }

        // digits and the position of the decimal point within them
        int dot = mantissa.IndexOf('.');
        string intPart = dot >= 0 ? mantissa.Substring(0, dot) : mantissa;
        string fracPart = dot >= 0 ? mantissa.Substring(dot + 1) : "";
        string digits = (intPart + fracPart).TrimStart('0');
        int leadingZerosRemoved = (intPart + fracPart).Length - digits.Length;
        digits = digits.TrimEnd('0');
        if (digits.Length == 0)
        {
            digits = "0";
        }

        // value = 0.d1d2d3... * 10^decExp
        int decExp = intPart.Length - leadingZerosRemoved + exp10;

        var sb = new StringBuilder();
        if (neg)
        {
            sb.Append('-');
        }

        // Python repr uses scientific notation when the exponent (d.ddd form) is < -4 or >= 16.
        int sciExp = decExp - 1;
        if (sciExp < -4 || sciExp >= 16)
        {
            sb.Append(digits[0]);
            if (digits.Length > 1)
            {
                sb.Append('.').Append(digits, 1, digits.Length - 1);
            }

            sb.Append('e').Append(sciExp < 0 ? '-' : '+');
            sb.Append(Math.Abs(sciExp).ToString("00", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        if (decExp <= 0)
        {
            sb.Append("0.");
            sb.Append('0', -decExp);
            sb.Append(digits);
        }
        else if (decExp >= digits.Length)
        {
            sb.Append(digits);
            sb.Append('0', decExp - digits.Length);
            sb.Append(".0");
        }
        else
        {
            sb.Append(digits, 0, decExp).Append('.').Append(digits, decExp, digits.Length - decExp);
        }

        return sb.ToString();
    }

    /// <summary>A JSON string literal the way Python's json.dumps writes it (ensure_ascii=True).</summary>
    public static string PyJsonString(string s)
    {
        var sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (c < 0x20 || c > 0x7E)
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        sb.Append('"');
        return sb.ToString();
    }

    internal static double[] Diff(IReadOnlyList<double> a)
    {
        if (a.Count < 2)
        {
            return Array.Empty<double>();
        }

        var d = new double[a.Count - 1];
        for (int i = 0; i < d.Length; i++)
        {
            d[i] = a[i + 1] - a[i];
        }

        return d;
    }
}
