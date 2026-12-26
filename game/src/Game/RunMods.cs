using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>
/// Ways to play a song differently, picked on part select (MODIFIERS): its speed, which frets its notes are on, how
/// they're struck, and how long they can be seen. They apply to everyone playing on this PC. A run with any of them is
/// never uploaded, and its bests are kept apart, one set per combination (<see cref="Key"/>), so they never mix with the
/// song's own. The song file isn't touched: <see cref="Apply"/> makes new notes. No Godot here: unit tested.
/// </summary>
public sealed record RunMods
{
    public static readonly RunMods None = new();

    /// <summary>The speeds SONG SPEED steps through, in percent. Only for songs with their own audio.</summary>
    public static readonly int[] Speeds = { 50, 60, 70, 75, 80, 85, 90, 95, 100, 105, 110, 115, 120, 125, 130, 140, 150, 175, 200 };

    public int Speed { get; init; } = 100;

    public NoteOrder Order { get; init; }

    public NoteStrike Strike { get; init; }

    /// <summary>Notes disappear before they reach the strike line.</summary>
    public bool Vanish { get; init; }

    /// <summary>FREESTYLE SOLOS: play anything in a solo (<see cref="Game.Freestyle"/>). Only for songs with their own audio.</summary>
    public bool FreeSolos { get; init; }

    /// <summary>The player's HIT FEEL (Settings → GAMEPLAY). Not a modifier to pick, but a run with one is kept apart the same way.</summary>
    public HitFeel Feel { get; init; } = HitFeel.Standard;

    /// <summary>The tour's HOT START: the Surge meter as the song starts, in percent.</summary>
    public int SurgeStart { get; init; }

    /// <summary>The tour's LOOSE HANDS: this many ms more either way.</summary>
    public int ExtraMs { get; init; }

    public bool Any => this != None;

    /// <summary>The next speed up (dir 1) or down (-1), staying at the ends.</summary>
    public RunMods StepSpeed(int dir)
    {
        var i = Array.IndexOf(Speeds, Speed);
        return this with { Speed = Speeds[Math.Clamp((i < 0 ? Array.IndexOf(Speeds, 100) : i) + Math.Sign(dir), 0, Speeds.Length - 1)] };
    }

    public RunMods StepOrder(int dir) => this with { Order = Step(Order, dir) };

    public RunMods StepStrike(int dir) => this with { Strike = Step(Strike, dir) };

    private static T Step<T>(T value, int dir) where T : struct, Enum
    {
        var all = Enum.GetValues<T>();
        return all[(Array.IndexOf(all, value) + Math.Sign(dir) + all.Length) % all.Length];
    }

    /// <summary>What's on, for a line on screen: "120% SPEED · MIRROR", or "" with nothing on.</summary>
    public string Label => string.Join("  ·  ", Names());

    private IEnumerable<string> Names()
    {
        if (Speed != 100)
        {
            yield return $"{Speed}% SPEED";
        }

        if (Order != NoteOrder.Charted)
        {
            yield return OrderLabel(Order);
        }

        if (Strike != NoteStrike.Charted)
        {
            yield return StrikeLabel(Strike);
        }

        if (Vanish)
        {
            yield return "VANISHING";
        }

        if (FreeSolos)
        {
            yield return "FREESTYLE SOLOS";
        }

        if (SurgeStart > 0 || ExtraMs > 0)
        {
            yield return "TOUR BOOSTS";
        }

        if (!Feel.IsStandard)
        {
            yield return Feel.Preset < 0 ? "YOUR OWN FEEL" : $"{Feel.Name} FEEL";
        }
    }

    public static string OrderLabel(NoteOrder order) => order switch { NoteOrder.Mirror => "MIRROR", NoteOrder.Shuffle => "SHUFFLE", _ => "AS CHARTED" };

    public static string StrikeLabel(NoteStrike strike) => strike switch { NoteStrike.Strums => "ALL STRUMS", NoteStrike.Hopos => "ALL HAMMER-ONS", _ => "AS CHARTED" };

    /// <summary>What goes after the song's key for these bests ("" with nothing on): "#speed120+mirror".</summary>
    public string Key
    {
        get
        {
            var parts = new List<string>();
            if (Speed != 100)
            {
                parts.Add($"speed{Speed}");
            }

            if (Order != NoteOrder.Charted)
            {
                parts.Add(Order.ToString().ToLowerInvariant());
            }

            if (Strike != NoteStrike.Charted)
            {
                parts.Add(Strike.ToString().ToLowerInvariant());
            }

            if (Vanish)
            {
                parts.Add("vanish");
            }

            if (FreeSolos)
            {
                parts.Add("freestyle");
            }

            if (SurgeStart > 0)
            {
                parts.Add($"surge{SurgeStart}");
            }

            if (ExtraMs > 0)
            {
                parts.Add($"ms{ExtraMs}");
            }

            if (!Feel.IsStandard)
            {
                parts.Add(Feel.Code.ToLowerInvariant());
            }

            return parts.Count == 0 ? "" : "#" + string.Join("+", parts);
        }
    }

    /// <summary>What these mean for one instrument: a singer only has the speed, and drums have no hammer-ons.</summary>
    public RunMods For(Instrument instrument) => instrument switch
    {
        Instrument.Vocals => None with { Speed = Speed },
        Instrument.Drums => this with { Strike = NoteStrike.Charted, Feel = Feel.For(instrument) },
        _ => this,
    };

    /// <summary>The part's notes as they'll be played. The same song always shuffles the same way, so bests compare.</summary>
    public IReadOnlyList<Note> Apply(IReadOnlyList<Note> notes, Instrument instrument, string songKey)
    {
        var mine = For(instrument);
        if (mine.Order == NoteOrder.Charted && mine.Strike == NoteStrike.Charted)
        {
            return notes;
        }

        var drums = instrument == Instrument.Drums;
        var made = notes.Select(n => n.Clone()).OrderBy(n => n.T).ThenBy(n => n.Lane).ToList();
        if (mine.Order == NoteOrder.Mirror)
        {
            foreach (var n in made.Where(n => !n.Open))
            {
                n.Lane = !drums ? 4 - n.Lane : n.Lane == 0 ? 0 : 5 - n.Lane; // the kick stays under the foot
            }
        }
        else if (mine.Order == NoteOrder.Shuffle)
        {
            Shuffle(made, drums, Seed(songKey));
        }

        if (drums)
        {
            foreach (var n in made.Where(n => n.Lane <= 1))
            {
                n.Cymbal = false; // no cymbal on the red pad
            }
        }

        if (mine.Strike != NoteStrike.Charted)
        {
            foreach (var n in made)
            {
                n.Tap = false;
                n.Strum = mine.Strike == NoteStrike.Strums;
                n.Hopo = mine.Strike == NoteStrike.Hopos;
            }
        }

        return made;
    }

    /// <summary>
    /// Other lanes for every note, as playable as before: a chord keeps its size, the same chord again stays the same, a
    /// change of fret stays a change, and nothing lands on a lane still held.
    /// </summary>
    private static void Shuffle(List<Note> notes, bool drums, uint seed)
    {
        var first = drums ? 1 : 0;
        var heldUntil = new double[5];
        List<int> before = new(), after = new();
        for (var i = 0; i < notes.Count;)
        {
            var chord = notes.Skip(i).TakeWhile(n => n.T - notes[i].T <= 0.012).ToList();
            i += chord.Count;
            var movable = chord.Where(n => !n.Open && n.Lane >= first).GroupBy(n => n.Lane).OrderBy(g => g.Key).ToList();
            if (movable.Count == 0)
            {
                continue;
            }

            var from = movable.Select(g => g.Key).ToList();
            var t = chord[0].T;
            var free = Enumerable.Range(first, 5 - first).Where(l => heldUntil[l] <= t + 0.001).ToList();
            List<int> to;
            if (from.SequenceEqual(before) && after.All(free.Contains))
            {
                to = after;
            }
            else
            {
                to = from;
                for (var tries = 0; tries < 8 && free.Count >= from.Count; tries++)
                {
                    var pool = free.ToList();
                    to = from.Select(_ =>
                    {
                        var at = (int)(Next(ref seed) % (uint)pool.Count);
                        var lane = pool[at];
                        pool.RemoveAt(at);
                        return lane;
                    }).OrderBy(l => l).ToList();
                    if (!to.SequenceEqual(after))
                    {
                        break;
                    }
                }
            }

            for (var k = 0; k < movable.Count; k++)
            {
                foreach (var n in movable[k])
                {
                    n.Lane = to[k];
                    heldUntil[n.Lane] = Math.Max(heldUntil[n.Lane], n.T + n.Len);
                }
            }

            (before, after) = (from, to);
        }
    }

    /// <summary>The same number for the same song on every PC and in every build (string.GetHashCode isn't).</summary>
    private static uint Seed(string key)
    {
        var h = 2166136261u;
        foreach (var c in key)
        {
            h = (h ^ c) * 16777619u;
        }

        return h == 0 ? 1 : h;
    }

    private static uint Next(ref uint s)
    {
        s ^= s << 13;
        s ^= s >> 17;
        s ^= s << 5;
        return s >> 3;
    }
}

/// <summary>Which frets the notes are on.</summary>
public enum NoteOrder
{
    Charted,
    Mirror,
    Shuffle,
}

/// <summary>How a guitar part's notes are struck.</summary>
public enum NoteStrike
{
    Charted,
    Strums,
    Hopos,
}
