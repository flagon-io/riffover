using System;
using System.Linq;

namespace Riffover.Charts.Learn;

/// <summary>
/// Which minor pentatonic scale sits best over a stretch of music: the five notes that carry the most of its sound. A major
/// song gets its relative minor, which is the same five notes. Used by FREESTYLE SOLOS, so what's played fits the song.
/// </summary>
public static class ScaleFinder
{
    private static readonly int[] Scale = { 0, 3, 5, 7, 10 };
    private const int Size = 8192;

    /// <summary>How much of each pitch class (0 = C) is in the sound, in total 1; all zero for silence.</summary>
    public static double[] Chroma(float[] mono, int rate)
    {
        var chroma = new double[12];
        var fft = Fft.Get(Size);
        double[] x = new double[Size], re = new double[Size / 2 + 1], im = new double[Size / 2 + 1], scratch = new double[Size * 2];
        var first = Math.Max(2, (int)Math.Ceiling(80.0 * Size / rate));
        var last = Math.Min(Size / 2 - 1, (int)(2000.0 * Size / rate));
        for (var at = 0; at + Size <= mono.Length; at += Size / 2)
        {
            for (var i = 0; i < Size; i++)
            {
                x[i] = mono[at + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Size));
            }

            fft.RealForward(x, re, im, scratch);
            var mag = new double[last + 2];
            for (var k = first - 1; k <= last + 1; k++)
            {
                mag[k] = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
            }

            var frame = new double[12];
            for (var k = first; k <= last; k++)
            {
                if (mag[k] < mag[k - 1] || mag[k] < mag[k + 1])
                {
                    continue; // only peaks: the noise between them says nothing about the key
                }

                // Between the bins, by the peak's shape: low notes are closer together than bins are.
                var (a, b, c) = (mag[k - 1], mag[k], mag[k + 1]);
                var shift = a - 2 * b + c is var bend && Math.Abs(bend) > 1e-12 ? 0.5 * (a - c) / bend : 0;
                var midi = 69 + 12 * Math.Log2((k + shift) * rate / Size / 440.0);
                frame[((int)Math.Round(midi) % 12 + 12) % 12] += b;
            }

            // Each moment counts the same however loud, up to a point: a chorus shouldn't outvote the verse.
            var sum = frame.Sum();
            for (var i = 0; i < 12 && sum > 1e-9; i++)
            {
                chroma[i] += frame[i] / Math.Sqrt(sum);
            }
        }

        var total = chroma.Sum();
        return total > 0 ? chroma.Select(c => c / total).ToArray() : chroma;
    }

    /// <summary>The scale's root (0 = C): E minor and G major both give 4. Null when there's nothing to go by.</summary>
    public static int? Root(double[] chroma)
    {
        if (chroma.Sum() <= 0)
        {
            return null;
        }

        // The five notes, with the root and the fifth counting a little more: that settles scales a fifth apart.
        double Fit(int root) => Scale.Sum(s => chroma[(root + s) % 12]) + 0.3 * chroma[root] + 0.15 * chroma[(root + 7) % 12] + 0.15 * chroma[(root + 3) % 12];
        return Enumerable.Range(0, 12).MaxBy(Fit);
    }
}
