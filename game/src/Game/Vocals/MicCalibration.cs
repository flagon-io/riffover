using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Game.Vocals;

/// <summary>What a microphone calibration found: how late the microphone hears, and how steady that was.</summary>
public sealed record MicDelay(int DelayMs, int Used, int SpreadMs);

/// <summary>
/// Measures a microphone's delay with no singing: the calibration clicks play from the speakers,
/// the microphone hears them, and the gap between when each click came out of the speakers (the
/// heard clock, already past the output latency) and when the microphone's stream shows it is
/// the input delay. Onsets are found in the stream's loudness (5 ms windows, a jump over the
/// noise floor), matched to the nearest click within a window, and the median gap is the answer
/// once enough clicks agree. A clap in time with the clicks works the same way when the
/// microphone can't hear the speakers (headphones), with the player's own timing added.
/// Engine-free.
/// </summary>
public static class MicCalibration
{
    /// <summary>The longest delay looked for.</summary>
    public const double MaxDelaySec = 0.4;

    /// <summary>Clicks that need to be heard for an answer.</summary>
    public const int MinClicks = 6;

    private const double Window = 0.005;

    /// <summary>
    /// The delay from <paramref name="samples"/> (mono, <paramref name="rate"/> Hz, starting at stream time 0) against
    /// the times the clicks came out of the speakers, in the same clock. Null when too few clicks were heard.
    /// </summary>
    public static MicDelay? Analyze(ReadOnlySpan<float> samples, int rate, IReadOnlyList<double> clicks)
    {
        var onsets = Onsets(samples, rate);
        var gaps = new List<double>();
        foreach (var click in clicks)
        {
            var heard = onsets.Where(o => o >= click - 0.01 && o <= click + MaxDelaySec).DefaultIfEmpty(double.NaN).First();
            if (!double.IsNaN(heard))
            {
                gaps.Add(heard - click);
            }
        }

        if (gaps.Count < MinClicks)
        {
            return null;
        }

        gaps.Sort();
        var median = gaps[gaps.Count / 2];
        // Keep the gaps that agree with the median (a stray noise isn't a click).
        var agree = gaps.Where(g => Math.Abs(g - median) <= 0.03).ToList();
        if (agree.Count < MinClicks)
        {
            return null;
        }

        var mean = agree.Average();
        var spread = Math.Sqrt(agree.Average(g => (g - mean) * (g - mean)));
        return new MicDelay((int)Math.Round(Math.Max(0, mean) * 1000), agree.Count, (int)Math.Round(spread * 1000));
    }

    /// <summary>Stream times (seconds) where the loudness jumps well over what came just before.</summary>
    public static List<double> Onsets(ReadOnlySpan<float> samples, int rate)
    {
        var n = Math.Max(1, (int)(Window * rate));
        var win = n / (double)rate; // the window's true length: Window rounded to whole samples
        var energy = new List<double>();
        for (var i = 0; i + n <= samples.Length; i += n)
        {
            double sum = 0;
            for (var j = i; j < i + n; j++)
            {
                sum += samples[j] * samples[j];
            }

            energy.Add(Math.Sqrt(sum / n));
        }

        var onsets = new List<double>();
        var floor = energy.Count > 0 ? energy.OrderBy(e => e).ElementAt(energy.Count / 4) : 0; // the quiet between clicks
        var gate = Math.Max(floor * 6, 0.003);
        var lastOnset = -1.0;
        for (var k = 1; k < energy.Count; k++)
        {
            var before = 0.0;
            for (var b = Math.Max(0, k - 8); b < k; b++)
            {
                before = Math.Max(before, energy[b]);
            }

            var t = k * win;
            if (energy[k] > gate && energy[k] > before * 3 && t - lastOnset > 0.1)
            {
                // Back to the window where it starts to rise, for the attack rather than the peak.
                var start = k;
                while (start > 0 && energy[start - 1] > gate * 0.5 && energy[start - 1] < energy[start])
                {
                    start--;
                }

                onsets.Add(start * win);
                lastOnset = t;
            }
        }

        return onsets;
    }
}
