namespace Riffover.Tests.Learn;

/// <summary>
/// Deterministic synthetic "songs" for the learn-pass tests: kick / snare / hats at a known
/// tempo, a bass on the beat, and a harmonic synth melody that climbs and falls on 8ths, with a
/// one-bar break every eight bars (drums stop, one held note) so the charts get sustains.
/// Generated in the test so no binary fixtures live in git.
/// </summary>
public sealed record SongSpec(
    string Name,
    double Bpm,
    double Seconds,
    int SampleRate,
    int Seed,
    bool HalfTime = false,
    double QuietIntroSec = 0,
    double StartOffsetSec = 0,
    double SongDurationSec = 0)
{
    public override string ToString() => Name;
}

public static class SyntheticSongs
{
    public static readonly SongSpec[] Fixtures =
    {
        new("pop120", 120, 40, 44100, Seed: 1, StartOffsetSec: 1.25, SongDurationSec: 43.0),
        new("ballad92", 92, 45, 48000, Seed: 2),
        new("rock150", 150, 35, 44100, Seed: 3, StartOffsetSec: 0.5),
        // Snare only on beat 3: a half-time feel that could read as 70 or 140 BPM.
        new("halftime140", 140, 40, 44100, Seed: 4, HalfTime: true),
        // Eight seconds of quiet pad before the band comes in.
        new("quietintro110", 110, 45, 44100, Seed: 5, QuietIntroSec: 8, StartOffsetSec: 2.0, SongDurationSec: 46.5),
    };

    /// <summary>Small deterministic PRNG (xorshift64*), so fixtures never depend on System.Random's algorithm.</summary>
    private sealed class Rng(int seed)
    {
        private ulong _s = 0x9E3779B97F4A7C15UL ^ (ulong)(seed * 2654435761L + 1);

        public double NextDouble()
        {
            _s ^= _s >> 12;
            _s ^= _s << 25;
            _s ^= _s >> 27;
            return ((_s * 2685821657736338717UL) >> 11) * (1.0 / (1UL << 53));
        }

        public double Noise() => NextDouble() * 2 - 1;
    }

    public static float[] Render(SongSpec spec)
    {
        int sr = spec.SampleRate;
        int n = (int)(spec.Seconds * sr);
        var y = new double[n];
        var rng = new Rng(spec.Seed);
        double beat = 60.0 / spec.Bpm;
        double t0 = spec.QuietIntroSec > 0 ? spec.QuietIntroSec : 0.4;

        // Melody: a scale up for 8 notes, down for 8 (semitones over A3), shifted every 4 bars.
        int[] scale = { 0, 2, 4, 5, 7, 9, 11, 12, 12, 11, 9, 7, 5, 4, 2, 0 };
        int[] shifts = { 0, 5, -3, 2 };

        int beatIndex = 0;
        for (double tb = t0; tb < spec.Seconds - 0.3; tb += beat, beatIndex++)
        {
            int bar = beatIndex / 4;
            int inBar = beatIndex % 4;
            bool breakBar = bar % 8 == 7;
            int shift = shifts[(bar / 4) % shifts.Length];

            if (breakBar)
            {
                if (inBar == 0)
                {
                    // One held note rings through the break.
                    AddSynth(y, sr, tb, 220 * Math.Pow(2, (7 + shift) / 12.0), 4 * beat * 0.95, 0.30, sustain: true);
                }

                continue;
            }

            // Drums.
            bool kick = spec.HalfTime ? inBar == 0 : inBar == 0 || inBar == 2;
            bool snare = spec.HalfTime ? inBar == 2 : inBar == 1 || inBar == 3;
            if (kick)
            {
                AddKick(y, sr, tb, 0.9);
            }

            if (snare)
            {
                AddSnare(y, sr, tb, 0.55, rng);
            }

            AddHat(y, sr, tb, 0.18, rng);
            AddHat(y, sr, tb + beat / 2, 0.11, rng);

            // Bass on the beat.
            AddSynth(y, sr, tb, 55 * Math.Pow(2, shift / 12.0), beat * 0.8, 0.22, sustain: false, harmonics: 3);

            // Melody on 8ths.
            for (int h = 0; h < 2; h++)
            {
                int step = (beatIndex * 2 + h) % scale.Length;
                double f = 220 * Math.Pow(2, (scale[step] + shift) / 12.0);
                AddSynth(y, sr, tb + h * beat / 2, f, beat / 2 * 0.9, h == 0 ? 0.26 : 0.18, sustain: false);
            }
        }

        if (spec.QuietIntroSec > 0)
        {
            // Soft sustained pad (A minor) under the intro, fading in.
            int end = (int)(spec.QuietIntroSec * sr);
            double[] chord = { 220, 261.63, 329.63 };
            for (int i = 0; i < end && i < n; i++)
            {
                double t = (double)i / sr;
                double env = 0.03 * Math.Min(1, t / 2.0) * (1 - 0.3 * (t / spec.QuietIntroSec));
                double v = 0;
                foreach (var f in chord)
                {
                    v += Math.Sin(2 * Math.PI * f * t);
                }

                y[i] += env * v / chord.Length;
            }
        }

        var outp = new float[n];
        for (int i = 0; i < n; i++)
        {
            outp[i] = (float)Math.Clamp(y[i] * 0.6, -1, 1);
        }

        return outp;
    }

    private static void AddKick(double[] y, int sr, double at, double amp)
    {
        int s = (int)(at * sr), len = (int)(0.35 * sr);
        double phase = 0;
        for (int i = 0; i < len && s + i < y.Length; i++)
        {
            double t = (double)i / sr;
            double f = 48 + 90 * Math.Exp(-t * 35);
            phase += 2 * Math.PI * f / sr;
            y[s + i] += amp * Math.Sin(phase) * Math.Exp(-t * 9);
        }
    }

    private static void AddSnare(double[] y, int sr, double at, double amp, Rng rng)
    {
        int s = (int)(at * sr), len = (int)(0.25 * sr);
        double prev = 0;
        for (int i = 0; i < len && s + i < y.Length; i++)
        {
            double t = (double)i / sr;
            double noise = rng.Noise();
            double hp = noise - prev * 0.6;
            prev = noise;
            y[s + i] += amp * (0.7 * hp * Math.Exp(-t * 22) + 0.5 * Math.Sin(2 * Math.PI * 185 * t) * Math.Exp(-t * 18));
        }
    }

    private static void AddHat(double[] y, int sr, double at, double amp, Rng rng)
    {
        int s = (int)(at * sr), len = (int)(0.06 * sr);
        double prev = 0;
        for (int i = 0; i < len && s + i < y.Length; i++)
        {
            double t = (double)i / sr;
            double noise = rng.Noise();
            double hp = noise - prev;
            prev = noise;
            y[s + i] += amp * 0.5 * hp * Math.Exp(-t * 70);
        }
    }

    private static void AddSynth(double[] y, int sr, double at, double freq, double dur, double amp, bool sustain, int harmonics = 5)
    {
        int s = (int)(at * sr), len = (int)(dur * sr);
        double decay = sustain ? 0.6 : 3.5;
        for (int i = 0; i < len && s + i < y.Length; i++)
        {
            double t = (double)i / sr;
            double env = Math.Min(1, t / 0.004) * Math.Exp(-t * decay) * Math.Min(1, (dur - t) / 0.02);
            double v = 0;
            for (int h = 1; h <= harmonics; h++)
            {
                v += Math.Sin(2 * Math.PI * freq * h * t) / h;
            }

            y[s + i] += amp * env * v * 0.6;
        }
    }
}
