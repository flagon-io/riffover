using System;
using System.Collections.Generic;

namespace Riffover.Game;

/// <summary>Which judge call an input made, so the replay can record the same.</summary>
public enum SeatCall
{
    None,
    Strum,
    TapOpen,
    Tap,
    Frets,
    Held,
}

/// <summary>How a note on a seat's highway went.</summary>
public enum NoteMark : byte
{
    Pending,
    Hit,
    Missed,
}

/// <summary>
/// What the HUD and the highway show for a seat, wherever it's judged: a <see cref="Seat"/> played on
/// this PC, or the latest <see cref="SeatSnapshot"/> of one played elsewhere.
/// </summary>
public interface ISeatState
{
    int Index { get; }
    Part Part { get; }
    bool Ready { get; }
    int Score { get; }
    int Streak { get; }
    int Multiplier { get; }
    float Health { get; }
    float SurgeMeter { get; }
    bool SurgeActive { get; }
    int AccuracyPct { get; }
    bool Out { get; }
    int Hits { get; }
    int Misses { get; }

    /// <summary>How the seat's note <paramref name="index"/> went (in the order its part's notes load into a judge).</summary>
    NoteMark Mark(int index);
}

/// <summary>
/// One seat on stage: its lobby seat (who, which part), its judge and crowd meter, whether it has
/// dropped out, and how its last input came in (keyboard tap mode only applies to keys). Every seat is
/// one of these, player 1's included. A seat played on this PC is fed inputs; a remote seat's judge
/// only holds its notes for drawing, and its state comes from a feed (<see cref="ISeatFeed"/>).
/// </summary>
public sealed class Seat : ISeatState
{
    public const int LaneCount = 5;

    public Seat(LobbySeat lobby, Judge judge, Health health)
    {
        Lobby = lobby;
        Judge = judge;
        Health = health;
    }

    public Seat(LobbySeat lobby) : this(lobby, new Judge(), new Health())
    {
    }

    public LobbySeat Lobby { get; }

    public int Index => Lobby.Index;

    public Judge Judge { get; }

    public Health Health { get; }

    public Part Part
    {
        get => Lobby.Part;
        set => Lobby.Part = value;
    }

    public bool Ready => Lobby.Ready;

    public bool OnDrums => Part.Instrument == Charts.Instrument.Drums;

    /// <summary>Their crowd meter emptied with fail on while others played on: out for this song.</summary>
    public bool Out { get; set; }

    /// <summary>The song time they dropped out at, or -1.</summary>
    public double OutAt { get; set; } = -1;

    public bool LastInputWasGuitar { get; private set; }

    public int Score => Judge.Score;

    public int Streak => Judge.Streak;

    public int Multiplier => Judge.Multiplier;

    float ISeatState.Health => Health.Value;

    public float SurgeMeter => Judge.SurgeMeter;

    public bool SurgeActive => Judge.SurgeActive;

    public int AccuracyPct => (int)Math.Round(Judge.Accuracy * 100);

    public int Hits => Judge.Hits;

    public int Misses => Judge.Misses;

    public NoteMark Mark(int index)
    {
        var notes = Judge.Notes;
        if (index < 0 || index >= notes.Count)
        {
            return NoteMark.Pending;
        }

        return notes[index].Hit ? NoteMark.Hit : notes[index].Missed ? NoteMark.Missed : NoteMark.Pending;
    }

    /// <summary>A new song: back in, nothing judged yet.</summary>
    public void Begin()
    {
        Out = false;
        OutAt = -1;
    }

    /// <summary>Whether a fret press alone counts as a hit: drums, a drum kit's pads, or the keyboard with tap mode on.</summary>
    public bool TapMode(bool keyboardTap) => OnDrums || LastInputWasPads || (!LastInputWasGuitar && keyboardTap);

    /// <summary>The last input came from a drum kit's pads (they tap on a five-lane part too).</summary>
    public bool LastInputWasPads { get; private set; }

    /// <summary>Plays one input (at song time <paramref name="t"/>, with these frets held) into the judge.</summary>
    public SeatCall Apply(PlayInput input, double t, bool[] held, bool keyboardTap)
    {
        LastInputWasGuitar = input.FromGuitar;
        LastInputWasPads = input.Pads;
        var tap = TapMode(keyboardTap);
        switch (input.Kind)
        {
            case PlayInputKind.Strum when !tap:
                Judge.Strum(t, held);
                return SeatCall.Strum;
            case PlayInputKind.Strum when !OnDrums:
                Judge.TapOpen(t); // keyboard tap mode: the strum key plays open notes
                return SeatCall.TapOpen;
            case PlayInputKind.FretDown when tap:
                Judge.Tap(t, input.Lane);
                return SeatCall.Tap;
            case PlayInputKind.FretDown or PlayInputKind.FretUp when !tap:
                Judge.FretsChanged(t, held);
                return SeatCall.Frets;
            case PlayInputKind.FretDown or PlayInputKind.FretUp:
                return SeatCall.Held; // no judge call, but the frets held at the next tap matter
            default:
                return SeatCall.None;
        }
    }

    /// <summary>This seat's state to share with other PCs (<see cref="ISeatFeed.Publish"/>).</summary>
    public SeatSnapshot Snapshot(long seq)
    {
        var notes = Judge.Notes;
        var marks = new NoteMark[notes.Count];
        for (var i = 0; i < marks.Length; i++)
        {
            marks[i] = Mark(i);
        }

        return new SeatSnapshot(Index, seq, Part, Ready, Score, Streak, Multiplier, Health.Value, SurgeMeter, SurgeActive, AccuracyPct, Out, Hits,
            Misses, marks);
    }
}
