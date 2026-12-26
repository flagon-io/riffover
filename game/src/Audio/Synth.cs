using System;
using Godot;

namespace Riffover.Audio;

/// <summary>
/// Procedural placeholder sounds so the demo works with zero assets checked in.
/// Drop real files into res://assets/audio/ (see Crowd.cs) and they take over.
/// None of this is meant to be good; it's meant to be there.
/// </summary>
public static class Synth
{
    private const int Rate = 44100;

    /// <summary>Loopable crowd murmur: band-limited noise with slow, uneven swells.</summary>
    public static AudioStreamWav Murmur(float seconds = 4f)
    {
        var rng = new Random(11);
        var n = (int)(seconds * Rate);
        var fade = (int)(0.25f * Rate);
        var buf = new float[n + fade];
        var band = new BandNoise(rng, 250f, 1800f);
        for (var i = 0; i < buf.Length; i++)
        {
            var t = i / (float)Rate;
            // Sum of slow LFOs whose periods divide the loop length, so the loop is seamless.
            var swell = 0.65f
                + 0.15f * MathF.Sin(MathF.Tau * t * (1f / seconds))
                + 0.10f * MathF.Sin(MathF.Tau * t * (3f / seconds) + 1.3f)
                + 0.08f * MathF.Sin(MathF.Tau * t * (7f / seconds) + 0.4f);
            buf[i] = band.Next() * swell * 0.35f;
        }

        // Blend the overrun past the loop end into the head so the wrap-around is seamless.
        var looped = LoopCrossfade(buf, n, fade);
        var stream = ToStream(looped);
        stream.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        stream.LoopBegin = 0;
        stream.LoopEnd = n;
        return stream;
    }

    /// <summary>A crowd roar that swells in and tails off, with some "whoo" voices on top.</summary>
    public static AudioStreamWav Roar(float seconds = 3.5f, float attack = 0.8f, int seed = 3)
    {
        var rng = new Random(seed);
        var n = (int)(seconds * Rate);
        var buf = new float[n];
        var band = new BandNoise(rng, 300f, 3500f);
        var voices = MakeVoices(rng, 7, 380f, 950f, rising: true);

        for (var i = 0; i < n; i++)
        {
            var t = i / (float)Rate;
            var env = Envelope(t, seconds, attack, release: seconds * 0.45f);
            var flutter = 0.8f + 0.2f * MathF.Sin(MathF.Tau * 5.3f * t) * MathF.Sin(MathF.Tau * 1.7f * t);
            var sample = band.Next() * 0.55f * flutter;
            foreach (var v in voices)
            {
                sample += v.Next(t, seconds) * 0.06f;
            }

            buf[i] = sample * env;
        }

        return ToStream(buf);
    }

    /// <summary>Short cheer for streak milestones.</summary>
    public static AudioStreamWav Cheer() => Roar(1.6f, attack: 0.08f, seed: 7);

    /// <summary>Disappointed crowd: darker noise and falling voices.</summary>
    public static AudioStreamWav Groan(float seconds = 1.4f)
    {
        var rng = new Random(5);
        var n = (int)(seconds * Rate);
        var buf = new float[n];
        var band = new BandNoise(rng, 150f, 900f);
        var voices = MakeVoices(rng, 6, 200f, 330f, rising: false);

        for (var i = 0; i < n; i++)
        {
            var t = i / (float)Rate;
            var env = Envelope(t, seconds, 0.12f, release: seconds * 0.7f);
            var sample = band.Next() * 0.35f;
            foreach (var v in voices)
            {
                sample += v.Next(t, seconds) * 0.09f;
            }

            buf[i] = sample * env;
        }

        return ToStream(buf);
    }

    /// <summary>Drumstick click for the count-in: two sticks knocked together. Accent is the same sound, a little louder.</summary>
    public static AudioStreamWav Click(bool accent) => ToStream(StickClick(accent), stereo: true);

    /// <summary>
    /// Two hickory sticks knocked together, as interleaved stereo at 44.1 kHz. A short noise strike rings a handful of
    /// wood modes (a low knock around 600 Hz up to a quick 5 kHz snap), each a damped resonator that dies in a few ms,
    /// so it's a dry "tock" rather than a beep. Each channel gets its own strike and slightly detuned modes, the right a
    /// fraction of a millisecond later, for a little width without sounding like two clicks.
    /// </summary>
    public static float[] StickClick(bool accent)
    {
        var n = (int)(0.08f * Rate);
        var left = StickChannel(seed: 21, detune: 1.000f, n);
        var right = StickChannel(seed: 22, detune: 1.013f, n);
        const int delay = 8; // ~0.18 ms
        var peak = 1e-6f;
        for (var i = 0; i < n; i++)
        {
            peak = MathF.Max(peak, MathF.Max(MathF.Abs(left[i]), MathF.Abs(i >= delay ? right[i - delay] : 0)));
        }

        var level = 0.62f / peak;
        var gain = accent ? 1.3f : 1f; // the first beat about 2 dB up, same sound
        var fade = (int)(0.012f * Rate);
        var buf = new float[n * 2];
        for (var i = 0; i < n; i++)
        {
            var tail = i > n - fade ? (n - i) / (float)fade : 1f;
            buf[i * 2] = MathF.Tanh(left[i] * level * 1.1f) * gain * tail;
            buf[i * 2 + 1] = MathF.Tanh((i >= delay ? right[i - delay] : 0) * level * 1.1f) * gain * tail;
        }

        return buf;
    }

    private static float[] StickChannel(int seed, float detune, int n)
    {
        var rng = new Random(seed);
        var pitch = detune; // the same sticks every beat; the accent is only louder
        // (Hz, amplitude, decay time constant in seconds): the stick's wood modes, lowest the knock, highest the snap.
        var modes = new (float F, float A, float Tau)[]
        {
            (620f, 0.60f, 0.009f),
            (1240f, 1.00f, 0.007f),
            (2130f, 0.70f, 0.0055f),
            (3350f, 0.42f, 0.004f),
            (5100f, 0.22f, 0.0025f),
        };
        var y1 = new float[modes.Length];
        var y2 = new float[modes.Length];
        var c1 = new float[modes.Length];
        var c2 = new float[modes.Length];
        for (var m = 0; m < modes.Length; m++)
        {
            var r = MathF.Exp(-1f / (modes[m].Tau * Rate));
            var w = MathF.Tau * modes[m].F * pitch / Rate;
            c1[m] = 2 * r * MathF.Cos(w);
            c2[m] = -r * r;
        }

        var strike = (int)(0.0014f * Rate); // the moment the sticks touch
        var outBuf = new float[n];
        var hp = 0f;
        var prev = 0f;
        for (var i = 0; i < n; i++)
        {
            var x = 0f;
            if (i < strike)
            {
                var win = 0.5f - 0.5f * MathF.Cos(MathF.Tau * i / strike);
                x = (float)(rng.NextDouble() * 2 - 1) * win;
            }

            var sum = 0f;
            for (var m = 0; m < modes.Length; m++)
            {
                var y = c1[m] * y1[m] + c2[m] * y2[m] + x * modes[m].A;
                y2[m] = y1[m];
                y1[m] = y;
                sum += y * MathF.Sin(MathF.Tau * modes[m].F * pitch / Rate); // even out the resonators' gain
            }

            // A breath of the strike itself, high-passed, for the contact.
            hp = 0.85f * (hp + x - prev);
            prev = x;
            outBuf[i] = sum + hp * 0.25f;
        }

        return outBuf;
    }

    /// <summary>Muted-string clunk for misses and overstrums: short, low, a little detuned.</summary>
    public static AudioStreamWav Miss()
    {
        var rng = new Random(5);
        var seconds = 0.2f;
        var n = (int)(seconds * Rate);
        var buf = new float[n];
        var lp = 0f;
        for (var i = 0; i < n; i++)
        {
            var t = i / (float)Rate;
            var bend = 1f - 0.12f * t / seconds;
            var saw = 0f;
            foreach (var f in new[] { 98f, 103.5f, 147f })
            {
                var ph = f * bend * t % 1f;
                saw += ph * 2f - 1f;
            }

            lp += 0.12f * (saw / 3f - lp); // dull it
            var thump = (float)(rng.NextDouble() * 2 - 1) * MathF.Exp(-t * 90f);
            buf[i] = (lp * 0.8f + thump * 0.25f) * MathF.Exp(-t * 18f);
        }

        return ToStream(buf);
    }

    /// <summary>Surge going on: <see cref="SurgeZapSamples"/> as a stereo stream.</summary>
    public static AudioStreamWav SurgeZap() => ToStream(SurgeZapSamples(), stereo: true);

    /// <summary>
    /// Surge going on, as interleaved stereo at 44.1 kHz, about half a second: a short bright zap (a tone diving from
    /// 1.6 kHz to 380 Hz in 90 ms), a soft low whoom under it (220 Hz falling to 70), and a crackle of tiny band-passed
    /// sparks that thins out as it fades, each channel its own, so it spreads across the stereo field. Soft-clipped and
    /// kept well under full scale: it lands on top of the song, so it's short and never harsh.
    /// </summary>
    public static float[] SurgeZapSamples()
    {
        const float seconds = 0.55f;
        var n = (int)(seconds * Rate);
        var buf = new float[n * 2];
        for (var ch = 0; ch < 2; ch++)
        {
            var rng = new Random(40 + ch);
            var crackle = new BandNoise(rng, 1800f, 7000f);
            float zapPhase = 0, whoomPhase = 0, spark = 0;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)Rate;
                var zapHz = 380f + 1220f * MathF.Exp(-t / 0.03f);
                zapPhase += zapHz / Rate;
                var zap = MathF.Tanh(MathF.Sin(MathF.Tau * zapPhase) * 2.2f) * MathF.Min(1f, t * 1500f) * MathF.Exp(-t / 0.05f) * 0.2f;

                var whoomHz = 70f + 150f * MathF.Exp(-t / 0.12f);
                whoomPhase += whoomHz / Rate;
                var whoom = MathF.Sin(MathF.Tau * whoomPhase) * MathF.Min(1f, t * 200f) * MathF.Exp(-t / 0.16f) * 0.38f;

                // Sparks: random onsets, densest at the start, each a few ms of bright noise.
                var rate = 20f + 380f * MathF.Exp(-t / 0.12f);
                if (rng.NextDouble() < rate / Rate)
                {
                    spark = 0.5f + 0.5f * (float)rng.NextDouble();
                }

                spark *= 0.9965f; // ~6 ms
                var sparks = crackle.Next() * spark * 0.28f * MathF.Min(1f, (seconds - t) / 0.1f);
                buf[i * 2 + ch] = MathF.Tanh((zap + whoom + sparks) * 1.2f) * 0.62f;
            }
        }

        return buf;
    }

    /// <summary>Soft UI blip for menu moves and confirms.</summary>
    public static AudioStreamWav Blip(float freq, float seconds = 0.06f)
    {
        var n = (int)(seconds * Rate);
        var buf = new float[n];
        for (var i = 0; i < n; i++)
        {
            var t = i / (float)Rate;
            var env = MathF.Min(1f, t * 400f) * MathF.Exp(-t * 55f);
            buf[i] = (MathF.Sin(MathF.Tau * freq * t) * 0.7f + MathF.Sin(MathF.Tau * freq * 2f * t) * 0.15f) * env * 0.5f;
        }

        return ToStream(buf);
    }

    private static float Envelope(float t, float length, float attack, float release)
    {
        var a = attack <= 0 ? 1f : Math.Clamp(t / attack, 0f, 1f);
        var r = Math.Clamp((length - t) / release, 0f, 1f);
        return a * a * (3 - 2 * a) * r;
    }

    private static Voice[] MakeVoices(Random rng, int count, float lo, float hi, bool rising)
    {
        var voices = new Voice[count];
        for (var i = 0; i < count; i++)
        {
            var start = lo + (float)rng.NextDouble() * (hi - lo);
            var drift = (rising ? 1 : -1) * (0.1f + 0.25f * (float)rng.NextDouble());
            voices[i] = new Voice(
                start,
                drift,
                vibratoHz: 4f + 3f * (float)rng.NextDouble(),
                onset: (float)rng.NextDouble() * 0.4f,
                phase: (float)rng.NextDouble() * MathF.Tau);
        }

        return voices;
    }

    /// <summary>
    /// Takes loopLength + fade samples and returns loopLength samples where the head has the
    /// overrun mixed in, so sample[loopLength-1] flows into sample[0] without a click.
    /// </summary>
    private static float[] LoopCrossfade(float[] buf, int loopLength, int fade)
    {
        var result = new float[loopLength];
        Array.Copy(buf, result, loopLength);
        for (var i = 0; i < fade; i++)
        {
            var w = i / (float)fade;
            result[i] = buf[i] * w + buf[loopLength + i] * (1 - w);
        }

        return result;
    }

    internal static AudioStreamWav ToStream(float[] samples, bool stereo = false)
    {
        var data = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            var s = (short)Math.Clamp((int)(samples[i] * short.MaxValue), short.MinValue, short.MaxValue);
            data[i * 2] = (byte)(s & 0xff);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xff);
        }

        return new AudioStreamWav
        {
            Data = data,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Stereo = stereo,
        };
    }

    /// <summary>White noise through a crude band-pass (one-pole HP into one-pole LP).</summary>
    private sealed class BandNoise
    {
        private readonly Random _rng;
        private readonly float _hpA;
        private readonly float _lpA;
        private float _hp, _prevIn, _lp;

        public BandNoise(Random rng, float lowHz, float highHz)
        {
            _rng = rng;
            _hpA = 1f / (1f + MathF.Tau * lowHz / Rate);
            var x = MathF.Tau * highHz / Rate;
            _lpA = x / (1f + x);
        }

        public float Next()
        {
            var input = (float)(_rng.NextDouble() * 2 - 1);
            _hp = _hpA * (_hp + input - _prevIn);
            _prevIn = input;
            _lp += _lpA * (_hp - _lp);
            return _lp * 2.2f;
        }
    }

    private readonly struct Voice
    {
        private readonly float _start, _drift, _vibratoHz, _onset, _phase;

        public Voice(float start, float drift, float vibratoHz, float onset, float phase)
        {
            _start = start;
            _drift = drift;
            _vibratoHz = vibratoHz;
            _onset = onset;
            _phase = phase;
        }

        public float Next(float t, float length)
        {
            if (t < _onset)
            {
                return 0;
            }

            var lt = t - _onset;
            var progress = lt / Math.Max(0.01f, length - _onset);
            // Not phase-accurate (frequency isn't integrated), which slightly exaggerates the
            // pitch drift. Nobody will notice under the noise.
            var freq = _start * (1f + _drift * progress) * (1f + 0.02f * MathF.Sin(MathF.Tau * _vibratoHz * lt));
            var env = Math.Clamp(lt / 0.15f, 0f, 1f) * Math.Clamp((length - t) / 0.4f, 0f, 1f);
            var s = MathF.Sin(MathF.Tau * freq * lt + _phase);
            // Add a couple of harmonics so it reads as a voice-ish buzz rather than a whistle.
            s += 0.4f * MathF.Sin(2 * (MathF.Tau * freq * lt + _phase));
            s += 0.2f * MathF.Sin(3 * (MathF.Tau * freq * lt + _phase));
            return s * env;
        }
    }
}
