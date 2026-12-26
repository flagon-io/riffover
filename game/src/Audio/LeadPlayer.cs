using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;

namespace Riffover.Audio;

/// <summary>
/// Plays a freestyle solo as it's played: one note at a time for each player, as on one string, bending with the whammy
/// and singing (a slow vibrato) when it's held. Drums ring over each other. The tones are made once, off the main thread,
/// every third semitone, and pitched to the notes between.
/// </summary>
public sealed partial class LeadPlayer : Node
{
    private const int Spacing = 3;
    private const float LevelDb = -5f, DrumDb = -3f, SilentDb = -60f;

    private enum Kind
    {
        Guitar,
        Bass,
        Keys,
        Drums,
    }

    private sealed class Voice
    {
        public required AudioStreamPlayer Player;
        public int Owner = -1;
        public double Pitch, Base, Age;
        public bool Going, Drum;
    }

    private readonly List<Voice> _voices = new();
    private readonly Dictionary<Kind, Task<SortedList<int, float[]>>> _making = new();
    private readonly Dictionary<Kind, SortedList<int, AudioStreamWav>> _tones = new();
    private readonly bool[] _whammy = new bool[8];
    private readonly double[] _bend = new double[8];

    public override void _Ready()
    {
        for (var i = 0; i < 12; i++)
        {
            var player = new AudioStreamPlayer { Name = $"Lead{i}" };
            AddChild(player);
            _voices.Add(new Voice { Player = player });
        }
    }

    private static Kind KindOf(Instrument instrument) => instrument switch
    {
        Instrument.Bass => Kind.Bass, Instrument.Keys => Kind.Keys, Instrument.Drums => Kind.Drums, _ => Kind.Guitar,
    };

    /// <summary>Makes an instrument's tones in the background, before the solo.</summary>
    public void Prepare(Instrument instrument)
    {
        var kind = KindOf(instrument);
        if (_tones.ContainsKey(kind) || _making.ContainsKey(kind))
        {
            return;
        }

        _making[kind] = Task.Run(() =>
        {
            var (from, to) = kind switch { Kind.Drums => (0, 4), Kind.Bass => (28, 52), Kind.Keys => (48, 96), _ => (40, 88) };
            var made = Enumerable.Range(from, to - from + 1).Where(m => kind == Kind.Drums || (m - from) % Spacing == 0).AsParallel()
                .Select(m => (m, kind switch { Kind.Drums => LeadTones.Drum(m), Kind.Keys => LeadTones.Keys(m), _ => LeadTones.String(m, kind == Kind.Bass) })).ToList();
            var tones = new SortedList<int, float[]>();
            foreach (var (m, samples) in made)
            {
                tones[m] = samples;
            }

            return tones;
        });
    }

    /// <summary>A note (its MIDI number, or a drum's lane) from this player; their last one stops.</summary>
    public void Play(int player, Instrument instrument, int note, bool legato)
    {
        var kind = KindOf(instrument);
        if (!Made(kind) || _tones[kind].Count == 0)
        {
            return;
        }

        var drum = kind == Kind.Drums;
        if (!drum)
        {
            Stop(player);
        }

        var tones = _tones[kind];
        var near = tones.Keys.MinBy(k => Math.Abs(k - note));
        var voice = _voices.Where(v => !v.Player.Playing).FirstOrDefault() ?? _voices.MaxBy(v => v.Age)!;
        voice.Player.Stream = tones[near];
        (voice.Owner, voice.Pitch, voice.Base, voice.Age, voice.Going, voice.Drum) = (player, drum ? near : note, near, 0, true, drum);
        voice.Player.PitchScale = PitchOf(voice);
        voice.Player.VolumeDb = drum ? DrumDb : LevelDb - (legato ? 2f : 0f);
        voice.Player.Play(legato ? 0.02f : 0f); // a hammer-on has no pick in it
    }

    /// <summary>The player let go: the note dies away in a moment.</summary>
    public void Stop(int player)
    {
        foreach (var v in _voices.Where(v => v.Owner == player && !v.Drum))
        {
            v.Going = false;
        }
    }

    public void StopAll()
    {
        foreach (var v in _voices)
        {
            v.Going = false;
        }
    }

    public void Whammy(int player, bool down) => _whammy[player % _whammy.Length] = down;

    private bool Made(Kind kind)
    {
        if (_tones.ContainsKey(kind))
        {
            return true;
        }

        if (!_making.TryGetValue(kind, out var task) || !task.IsCompletedSuccessfully)
        {
            return false;
        }

        var list = new SortedList<int, AudioStreamWav>();
        foreach (var (note, samples) in task.Result)
        {
            list[note] = Synth.ToStream(samples);
        }

        _tones[kind] = list;
        _making.Remove(kind);
        return true;
    }

    private float PitchOf(Voice v)
    {
        var bend = v.Drum ? 0 : _bend[v.Owner % _bend.Length] * -2; // the bar all the way down: two semitones
        var sing = v.Drum || v.Age < 0.35 ? 0 : 0.18 * Math.Min(1, (v.Age - 0.35) * 2) * Math.Sin(v.Age * Math.Tau * 5.4);
        return (float)Math.Pow(2, (v.Pitch - v.Base + bend + sing) / 12);
    }

    public override void _Process(double delta)
    {
        for (var i = 0; i < _bend.Length; i++)
        {
            _bend[i] += ((_whammy[i] ? 1 : 0) - _bend[i]) * Math.Min(1, delta * 18);
        }

        foreach (var v in _voices.Where(v => v.Player.Playing))
        {
            v.Age += delta;
            v.Player.PitchScale = PitchOf(v);
            if (!v.Going)
            {
                v.Player.VolumeDb -= (float)delta * (v.Drum ? 60 : 900); // quick, but no click
                if (v.Player.VolumeDb < SilentDb)
                {
                    v.Player.Stop();
                }
            }
        }
    }
}
