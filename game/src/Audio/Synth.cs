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

    /// <summary>Drumstick click for the count-in. Accent is higher and louder.</summary>
    public static AudioStreamWav Click(bool accent)
    {
        var rng = new Random(accent ? 1 : 2);
        var seconds = 0.09f;
        var n = (int)(seconds * Rate);
        var buf = new float[n];
        var freq = accent ? 2600f : 2000f;
        var hp = 0f;
        var prev = 0f;
        for (var i = 0; i < n; i++)
        {
            var t = i / (float)Rate;
            var noise = (float)(rng.NextDouble() * 2 - 1);
            // Crude one-pole high-pass so the noise is "tick" rather than "hiss".
            hp = 0.92f * (hp + noise - prev);
            prev = noise;
            var body = MathF.Sin(MathF.Tau * freq * t) * MathF.Exp(-t * 70f);
            var snap = hp * MathF.Exp(-t * 160f);
            buf[i] = (body * 0.6f + snap * 0.5f) * (accent ? 0.9f : 0.65f);
        }

        return ToStream(buf);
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

    private static AudioStreamWav ToStream(float[] samples)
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
            Stereo = false,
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
