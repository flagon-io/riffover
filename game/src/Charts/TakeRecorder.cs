using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Charts;

/// <summary>
/// RECORD: turns what the player plays into notes, as they play it. It's fed the same inputs the judge gets, in song
/// time. Guitar: a strum is a note on every fret held, or an open note with none held. A note rings while its frets
/// stay down (a sustain, once it's long enough). A new fret pressed or lifted soon after a note, with no strum, is a
/// hammer-on or pull-off. Keyboard tap mode and drums: every press is a note, and presses close together are one chord.
/// Nothing is snapped to a beat here: a take is kept as played (<see cref="ChartReducer.LineUp"/> does that, when asked).
/// No Godot: unit tested.
/// </summary>
public sealed class TakeRecorder
{
    /// <summary>Stable id of RECORD, in a recorded take's provenance (how the versions list knows a take).</summary>
    public const string GeneratorId = "riffover-take";

    /// <summary>A note held at least this long is a sustain; shorter ones are plain notes.</summary>
    public const double MinSustainSec = 0.3;

    /// <summary>A fret change this soon after the last note (and with no strum) is a hammer-on or pull-off.</summary>
    public const double HopoWindowSec = 0.3;

    /// <summary>A strum this soon after a fret change takes it over: the frets moved to strum the next note (players fret 50-80 ms ahead).</summary>
    public const double StrumGraceSec = 0.08;

    /// <summary>Presses this close together (taps, drum hits) are one chord.</summary>
    public const double ChordSec = 0.035;

    private readonly bool _drums;
    private readonly List<Note> _notes = new();

    /// <summary>The notes of the last strum, hammer-on or press, still ringing: they end when their frets lift or the next note starts.</summary>
    private readonly List<Note> _ringing = new();

    /// <summary>The notes of the last chord (a single note is a chord of one), for joining presses that land together.</summary>
    private readonly List<Note> _lastChord = new();

    /// <summary>When the last note started (for hammer-ons).</summary>
    private double _lastNoteAt = double.NegativeInfinity;

    /// <summary>A hammer-on or pull-off waiting to see if a strum follows within <see cref="StrumGraceSec"/>.</summary>
    private (double T, int Lane)? _pendingHopo;

    private bool[] _held = new bool[5];

    public TakeRecorder(bool drums) => _drums = drums;

    /// <summary>Every note so far (sustains still ringing count with their length so far), in time order.</summary>
    public IReadOnlyList<Note> Notes => _notes;

    /// <summary>How many notes so far, counting a chord once.</summary>
    public int Count { get; private set; }

    /// <summary>When the take's last note ends (its sustain included).</summary>
    public double LastEnd => _notes.Count == 0 ? 0 : _notes.Max(n => n.T + n.Len);

    /// <summary>A strum (guitar, not tap mode): a note on every held fret, or an open note.</summary>
    public void Strum(double t, bool[] held)
    {
        if (_drums)
        {
            return;
        }

        Settle(t, strumming: true);
        _held = (bool[])held.Clone();
        var lanes = Enumerable.Range(0, Math.Min(5, held.Length)).Where(l => held[l]).ToList();
        StartChord(t, lanes.Count == 0 ? new List<int> { -1 } : lanes);
    }

    /// <summary>Open note from the keyboard's strum key in tap mode.</summary>
    public void TapOpen(double t)
    {
        if (_drums)
        {
            return;
        }

        Settle(t, strumming: true);
        StartChord(t, new List<int> { -1 });
    }

    /// <summary>A press that is a note by itself: a fret in keyboard tap mode, or a drum pad (lane 0 the kick).</summary>
    public void Tap(double t, int lane)
    {
        if (lane is < 0 or > 4)
        {
            return;
        }

        Settle(t, strumming: true);
        if (_lastChord.Count > 0 && t - _lastNoteAt <= ChordSec && _lastChord.All(n => n.Open || n.Lane != lane))
        {
            // Close enough to the last press to be the same chord: join it, at its time.
            var note = new Note { T = _lastNoteAt, Lane = lane };
            _notes.Add(note);
            _lastChord.Add(note);
            if (!_drums)
            {
                _ringing.Add(note);
            }

            return;
        }

        StartChord(t, new List<int> { lane });
    }

    /// <summary>
    /// The frets changed with no strum: ends ringing notes whose fret lifted, and (unless <paramref name="hopos"/> is
    /// off, as in keyboard tap mode, where every press is already a note) maybe a hammer-on or pull-off.
    /// </summary>
    public void Frets(double t, bool[] held, bool hopos = true)
    {
        Settle(t, strumming: false);
        var was = _held;
        _held = (bool[])held.Clone();

        // Lifting a fret ends what it was ringing.
        foreach (var note in _ringing.ToList())
        {
            if (!note.Open && note.Lane < held.Length && !held[note.Lane])
            {
                End(note, t);
            }
        }

        if (_drums || !hopos)
        {
            return;
        }

        // A hammer-on: a higher fret pressed. A pull-off: the top fret lifted with a lower one still down.
        var top = Top(held);
        var wasTop = Top(was);
        if (top >= 0 && top != wasTop && t - _lastNoteAt <= HopoWindowSec && _notes.Count > 0)
        {
            var pressedHigher = top > wasTop && !was[top];
            var pulledOff = top < wasTop && wasTop >= 0 && !held[wasTop];
            if (pressedHigher || pulledOff)
            {
                _pendingHopo = (t, top);
            }
        }
    }

    /// <summary>Song time has reached <paramref name="t"/>: a waiting hammer-on that no strum took over becomes a note.</summary>
    public void Advance(double t) => Settle(t, strumming: false);

    /// <summary>The take is over: notes still ringing end here.</summary>
    public void Finish(double t)
    {
        Settle(t, strumming: false);
        foreach (var note in _ringing.ToList())
        {
            End(note, t);
        }
    }

    /// <summary>A copy of the take's notes, in time order (open notes first in a chord, as charts keep them).</summary>
    public List<Note> Take() => _notes.Select(n => n.Clone()).OrderBy(n => n.T).ThenBy(n => n.Open ? -1 : n.Lane).ToList();

    /// <summary>Notes still ringing grow with time (for drawing them while recording).</summary>
    public void Ring(double t)
    {
        foreach (var note in _ringing)
        {
            note.Len = Math.Max(0, t - note.T);
        }
    }

    /// <summary>Whether a note is still ringing (its fret is down).</summary>
    public bool IsRinging(Note note) => _ringing.Contains(note);

    private void Settle(double t, bool strumming)
    {
        if (_pendingHopo is not { } hopo)
        {
            return;
        }

        if (strumming && t - hopo.T <= StrumGraceSec)
        {
            _pendingHopo = null; // the strum plays it
            return;
        }

        if (strumming || t - hopo.T > StrumGraceSec)
        {
            _pendingHopo = null;
            StartChord(hopo.T, new List<int> { hopo.Lane }, hopo: true);
        }
    }

    private void StartChord(double t, List<int> lanes, bool hopo = false)
    {
        foreach (var note in _ringing.ToList())
        {
            End(note, t);
        }

        _lastChord.Clear();
        foreach (var lane in lanes)
        {
            var note = lane < 0 ? new Note { T = t, Lane = 0, Open = true } : new Note { T = t, Lane = lane, Hopo = hopo };
            _notes.Add(note);
            _lastChord.Add(note);
            // Drum hits and open notes don't ring; frets do while held.
            if (!_drums && (lane >= 0 || hopo))
            {
                _ringing.Add(note);
            }
        }

        _lastNoteAt = t;
        Count++;
    }

    private void End(Note note, double t)
    {
        _ringing.Remove(note);
        var held = t - note.T;
        note.Len = held >= MinSustainSec ? Math.Round(held, 4) : 0;
    }

    private static int Top(bool[] held)
    {
        for (var l = Math.Min(5, held.Length) - 1; l >= 0; l--)
        {
            if (held[l])
            {
                return l;
            }
        }

        return -1;
    }
}
