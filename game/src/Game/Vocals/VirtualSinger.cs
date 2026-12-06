using System;
using System.Collections.Generic;
using Riffover.Charts;

namespace Riffover.Game.Vocals;

/// <summary>
/// A stand-in microphone that sings a <see cref="VocalPart"/>: a vowel-like tone (a fundamental
/// and falling overtones, with a little vibrato) on each note's pitch, gliding on slides, and a
/// breathy burst on spoken notes, silent between notes. Its knobs make a worse singer on purpose:
/// off by some semitones, an octave down, late, or skipping notes. It drives the vocal judge in
/// tests and stands in for a microphone in dev builds, so vocals can be played and scored with no
/// microphone at all. Fills buffers in song time, in order, at any chunk size; engine-free.
/// </summary>
public sealed class VirtualSinger
{
    private static readonly double[] Vowel = { 0.6, 1.0, 0.7, 0.45, 0.3, 0.18, 0.1 };

    private readonly IReadOnlyList<VocalNote> _notes;
    private readonly int _rate;
    private readonly Random _rng;
    private readonly HashSet<int> _skipped = new();
    private double _phase;
    private int _cursor;

    public VirtualSinger(VocalPart part, int sampleRate, int seed = 1)
    {
        _notes = part.Notes;
        _rate = sampleRate;
        _rng = new Random(seed);
    }

    /// <summary>Semitones off every note (0.5 is a quarter tone sharp).</summary>
    public double OffBy { get; init; }

    /// <summary>Octaves to sing in (-1: a low voice an octave under the part).</summary>
    public int Octave { get; init; }

    /// <summary>Seconds late on every note.</summary>
    public double Late { get; init; }

    /// <summary>The share of notes left unsung, picked at random (seeded).</summary>
    public double Skip
    {
        get => _skip;
        init
        {
            _skip = value;
            var rng = new Random(7919);
            for (var i = 0; i < _notes.Count; i++)
            {
                if (rng.NextDouble() < value)
                {
                    _skipped.Add(i);
                }
            }
        }
    }

    private readonly double _skip;

    /// <summary>Peak level, 0 to 1.</summary>
    public double Loudness { get; init; } = 0.3;

    /// <summary>Vibrato depth in semitones (either way).</summary>
    public double Vibrato { get; init; } = 0.15;

    /// <summary>Renders the samples from song time <paramref name="t0"/> into <paramref name="buffer"/>; calls must move forward in time.</summary>
    public void Fill(Span<float> buffer, double t0)
    {
        for (var s = 0; s < buffer.Length; s++)
        {
            var t = t0 + s / (double)_rate;
            buffer[s] = (float)Sample(t);
        }
    }

    /// <summary>The whole part from <paramref name="from"/> to <paramref name="to"/> seconds.</summary>
    public float[] Render(double from, double to)
    {
        var outp = new float[Math.Max(0, (int)((to - from) * _rate))];
        Fill(outp, from);
        return outp;
    }

    private double Sample(double t)
    {
        var sung = t - Late;
        while (_cursor < _notes.Count && _notes[_cursor].T + _notes[_cursor].Len < sung)
        {
            _cursor++;
        }

        if (_cursor >= _notes.Count || sung < _notes[_cursor].T || _skipped.Contains(_cursor))
        {
            return 0;
        }

        var n = _notes[_cursor];
        var into = sung - n.T;
        // Short fades so notes don't click.
        var env = Math.Min(1, Math.Min(into, n.Len - into) / 0.01);
        if (n.Spoken)
        {
            return Loudness * env * 0.6 * (_rng.NextDouble() * 2 - 1);
        }

        var pitch = n.Pitch;
        double midi = pitch;
        if (n.Slide && _cursor > 0)
        {
            var from = _notes[_cursor - 1].Pitch;
            midi = from + (pitch - from) * Math.Clamp(into / Math.Max(1e-6, n.Len), 0, 1);
        }

        midi += OffBy + 12 * Octave + Vibrato * Math.Sin(2 * Math.PI * 5.5 * t);
        _phase += 2 * Math.PI * PitchDetector.HzOf(midi) / _rate;
        if (_phase > 2 * Math.PI * 1000)
        {
            _phase -= 2 * Math.PI * 1000;
        }

        double sum = 0, norm = 0;
        for (var h = 0; h < Vowel.Length; h++)
        {
            sum += Vowel[h] * Math.Sin((h + 1) * _phase);
            norm += Vowel[h];
        }

        return Loudness * env * sum / norm;
    }
}
