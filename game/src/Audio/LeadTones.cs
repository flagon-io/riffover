using System;

namespace Riffover.Audio;

/// <summary>
/// The sounds of a freestyle solo, made rather than sampled: a plucked string through a driven amp and a speaker for the
/// guitars and bass, a drawbar-like tone for keys, and a small drum kit. Mono floats at 44.1 kHz, engine-free;
/// <see cref="LeadPlayer"/> plays them.
/// </summary>
public static class LeadTones
{
    public const int Rate = 44100;

    public static double Hz(double midi) => 440 * Math.Pow(2, (midi - 69) / 12);

    /// <summary>
    /// A string (Karplus-Strong, its loop tuned to a fraction of a sample so high notes aren't sharp) into two stages of
    /// overdrive, which is also what makes it sustain, then a speaker's roll-off.
    /// </summary>
    public static float[] String(double midi, bool bass, double seconds = 3.2)
    {
        var hz = Hz(midi);
        var n = (int)(seconds * Rate);
        var period = Rate / hz - 0.5; // the averaging filter in the loop is half a sample itself
        var size = (int)period;
        var fraction = period - size;
        var tune = (1 - fraction) / (1 + fraction);
        var line = new double[size + 1];
        var rng = new Random(17);
        double soft = 0;
        for (var i = 0; i < size; i++)
        {
            soft += ((rng.NextDouble() * 2 - 1) - soft) * (bass ? 0.25 : 0.55);
            line[i] = soft;
        }

        // Plucked near the bridge: take out what a pick there can't sound.
        var pick = Math.Max(1, size / 7);
        for (var i = size - 1; i >= pick; i--)
        {
            line[i] -= line[i - pick] * 0.8;
        }

        var decay = Math.Pow(0.001, 1 / (hz * (bass ? 5.0 : 7.0)));
        double last = 0, allIn = 0, allOut = 0, dcIn = 0, dc = 0, low1 = 0, low2 = 0, low3 = 0, mid = 0;
        var cut = 1 - Math.Exp(-2 * Math.PI * (bass ? 1500 : 3800) / Rate);
        var body = 1 - Math.Exp(-2 * Math.PI * (bass ? 60 : 180) / Rate);
        var drive = bass ? 2.2 : 9.0;
        var made = new float[n];
        for (int i = 0, at = 0; i < n; i++)
        {
            var x = line[at];
            var averaged = (x + last) * 0.5 * decay;
            last = x;
            var tuned = tune * averaged + allIn - tune * allOut;
            (allIn, allOut) = (averaged, tuned);
            line[at] = tuned;
            at = at + 1 >= size ? 0 : at + 1;

            mid += (x - mid) * body;
            var amp = Math.Tanh((x - mid * (bass ? 0 : 0.7)) * drive);
            amp = Math.Tanh(amp * (bass ? 1.1 : 1.8) + (bass ? 0 : 0.12)); // a little lopsided, like a valve
            dc = amp - dcIn + 0.996 * dc;
            dcIn = amp;
            low1 += (dc - low1) * cut;
            low2 += (low1 - low2) * cut;
            low3 += (low2 - low3) * cut;
            made[i] = (float)low3;
        }

        return Finish(made, 0.003, 0.4);
    }

    public static float[] Keys(double midi, double seconds = 3.2)
    {
        var hz = Hz(midi);
        var made = new float[(int)(seconds * Rate)];
        var bars = new[] { (1.0, 1.0), (2.0, 0.7), (3.0, 0.35), (4.0, 0.3), (6.0, 0.12), (8.0, 0.1) };
        for (var i = 0; i < made.Length; i++)
        {
            var t = i / (double)Rate;
            var spin = 1 + 0.0025 * Math.Sin(2 * Math.PI * 6.2 * t) / (2 * Math.PI * 6.2);
            var sum = 0.0;
            foreach (var (ratio, level) in bars)
            {
                sum += hz * ratio < 9000 ? Math.Sin(2 * Math.PI * hz * ratio * t * spin) * level : 0;
            }

            made[i] = (float)Math.Tanh(sum * 0.9);
        }

        return Finish(made, 0.006, 0.3);
    }

    /// <summary>Kick, snare, hi-hat, tom, crash: the drum lanes in order.</summary>
    public static float[] Drum(int lane)
    {
        var seconds = lane switch { 0 => 0.35, 1 => 0.28, 2 => 0.12, 3 => 0.45, _ => 1.6 };
        var rng = new Random(40 + lane);
        var made = new float[(int)(seconds * Rate)];
        double phase = 0, low = 0, high = 0, before = 0;
        for (var i = 0; i < made.Length; i++)
        {
            var t = i / (double)Rate;
            var white = rng.NextDouble() * 2 - 1;
            low += (white - low) * 0.35;
            high = 0.82 * (high + white - before);
            before = white;
            var (from, to, bend, ring) = lane switch { 0 => (150.0, 48.0, 28.0, 9.0), 1 => (240.0, 185.0, 40.0, 22.0), 3 => (170.0, 105.0, 14.0, 9.0), _ => (0.0, 0.0, 0.0, 0.0) };
            phase += 2 * Math.PI * (to + (from - to) * Math.Exp(-bend * t)) / Rate;
            var tone = Math.Sin(phase) * Math.Exp(-ring * t);
            made[i] = (float)Math.Tanh(lane switch
            {
                0 => 1.6 * tone + 0.5 * low * Math.Exp(-160 * t),
                1 => 0.8 * tone + 1.1 * low * Math.Exp(-16 * t) + 0.4 * high * Math.Exp(-24 * t),
                2 => 0.8 * high * Math.Exp(-38 * t),
                3 => 1.4 * tone + 0.3 * low * Math.Exp(-60 * t),
                _ => 0.8 * high * Math.Exp(-2.6 * t) + 0.4 * low * Math.Exp(-5 * t),
            });
        }

        return Finish(made, 0.0005, 0.03);
    }

    /// <summary>The same loudness for every note, with clean ends.</summary>
    private static float[] Finish(float[] made, double attack, double release)
    {
        var peak = 1e-6f;
        foreach (var x in made)
        {
            peak = Math.Max(peak, Math.Abs(x));
        }

        var (up, down) = ((int)(attack * Rate), (int)(release * Rate));
        for (var i = 0; i < made.Length; i++)
        {
            made[i] *= 0.8f / peak * Math.Min(1f, Math.Min((i + 1f) / Math.Max(1, up), (made.Length - i) / (float)Math.Max(1, down)));
        }

        return made;
    }
}
