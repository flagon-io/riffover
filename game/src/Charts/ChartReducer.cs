using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Charts;

/// <summary>
/// Makes Hard, Medium and Easy from an Expert part, the way hand charters do: each from the one above, keeping the
/// notes that matter most (on the beat, held notes) and dropping what crowds them, with fewer chords and fewer lanes on
/// the way down. The rules are the community's published reduction guidelines, reimplemented (no code copied). Also
/// lines notes up to the beat grid, for RECORD's LINE UP NOTES. Works on beats through the delegates, so it follows the
/// song's tempo map. No Godot: unit tested.
/// </summary>
public static class ChartReducer
{
    /// <summary>Notes closer than this (seconds) start together: one chord.</summary>
    private const double SameTime = 0.001;

    private sealed record Level(Difficulty Difficulty, double Padding, double KickPadding, int MaxGems, int MaxLane, double SustainGap, bool Hopos);

    // Padding: no two kept chords closer than this many beats. Guitar: 1/2, 1, 2 beats. Drums: 1/4, 1/2, 1 beat.
    private static readonly Level[] Guitar =
    {
        new(Difficulty.Hard, 0.5, 0.5, 2, 4, 0.25, true),
        new(Difficulty.Medium, 1, 1, 2, 3, 0.5, false),
        new(Difficulty.Easy, 2, 2, 1, 2, 0.5, false),
    };

    private static readonly Level[] Drums =
    {
        new(Difficulty.Hard, 0.25, 0.5, 3, 4, 0, false),
        new(Difficulty.Medium, 0.5, 1, 2, 4, 0, false),
        new(Difficulty.Easy, 1, 2, 1, 4, 0, false),
    };

    /// <summary>All four difficulties from <paramref name="expert"/>, keyed by <see cref="Chart.Key(Difficulty)"/>.</summary>
    /// <param name="beatAt">Song time → position on the beat grid, in beats.</param>
    public static Dictionary<string, List<Note>> Difficulties(IReadOnlyList<Note> expert, Func<double, double> beatAt, bool drums)
    {
        var parts = new Dictionary<string, List<Note>> { [Chart.Key(Difficulty.Expert)] = expert.Select(n => n.Clone()).OrderBy(n => n.T).ToList() };
        var above = parts[Chart.Key(Difficulty.Expert)];
        foreach (var level in drums ? Drums : Guitar)
        {
            above = Reduce(above, beatAt, drums, level);
            parts[Chart.Key(level.Difficulty)] = above;
        }

        return parts;
    }

    private static List<Note> Reduce(List<Note> above, Func<double, double> beatAt, bool drums, Level level)
    {
        var chords = Chords(above);

        // Keep-priority, lowest first: on the beat before off it, held notes before short ones, then in time order.
        var order = chords
            .Select((c, i) => (Chord: c, Index: i, Beat: beatAt(c[0].T)))
            .OrderBy(x => (OnGrid(x.Beat, 1) ? 0 : OnGrid(x.Beat, 0.5) ? 1 : 2) * 2 + (x.Chord.Any(n => n.Len > 0) ? 0 : 1))
            .ThenBy(x => x.Index)
            .ToList();

        var kept = new List<(double Beat, bool KickOnly)>();
        var keep = new List<List<Note>>();
        foreach (var (chord, _, beat) in order)
        {
            var kickOnly = drums && chord.All(n => n.Lane == 0);
            var padding = kickOnly ? level.KickPadding : level.Padding;
            if (kept.Any(k => Math.Abs(k.Beat - beat) < padding - 1e-6))
            {
                continue;
            }

            kept.Add((beat, kickOnly));
            keep.Add(Shape(chord, drums, level));
        }

        var notes = keep.OrderBy(c => c[0].T).SelectMany(c => c).ToList();
        if (!drums)
        {
            TrimSustains(notes, beatAt, level.SustainGap);
        }

        return notes.OrderBy(n => n.T).ThenBy(n => n.Open ? -1 : n.Lane).ToList();
    }

    /// <summary>A chord made easier: fewer gems, fewer lanes, and (below Hard) no hammer-ons.</summary>
    private static List<Note> Shape(List<Note> chord, bool drums, Level level)
    {
        var notes = chord.Select(n => n.Clone()).ToList();
        if (drums)
        {
            // Snare first, then the other pads, then the kick: "nothing is ever paired with the kick" on Easy.
            notes = notes.OrderBy(n => n.Lane == 1 ? 0 : n.Lane == 0 ? 2 : 1).ThenBy(n => n.Lane).Take(level.MaxGems).ToList();
            return notes;
        }

        if (notes.Any(n => n.Open))
        {
            notes = notes.Where(n => n.Open).Take(1).ToList();
        }
        else if (notes.Count > level.MaxGems)
        {
            // Lowest and highest of a big chord; the lowest alone for a single note.
            var sorted = notes.OrderBy(n => n.Lane).ToList();
            notes = level.MaxGems == 1 ? new List<Note> { sorted[0] } : new List<Note> { sorted[0], sorted[^1] };
        }

        foreach (var n in notes.Where(n => !n.Open))
        {
            n.Lane = Math.Min(n.Lane, level.MaxLane);
            if (!level.Hopos)
            {
                n.Hopo = false;
                n.Tap = false;
            }
        }

        // Lanes folded together can make one gem of two.
        return notes.GroupBy(n => (n.Lane, n.Open)).Select(g => g.OrderByDescending(n => n.Len).First()).ToList();
    }

    /// <summary>Sustains end at least <paramref name="gapBeats"/> before the next chord; ones left too short become plain notes.</summary>
    private static void TrimSustains(List<Note> notes, Func<double, double> beatAt, double gapBeats)
    {
        var starts = notes.Select(n => n.T).Distinct().OrderBy(t => t).ToList();
        foreach (var n in notes.Where(n => n.Len > 0))
        {
            var next = starts.FirstOrDefault(t => t > n.T + SameTime, double.NaN);
            if (double.IsNaN(next))
            {
                continue;
            }

            // Walk back from the next chord by the gap, in beats.
            var startBeat = beatAt(n.T);
            var endBeat = Math.Min(beatAt(n.T + n.Len), beatAt(next) - gapBeats);
            if (endBeat - startBeat < 0.5)
            {
                n.Len = 0;
                continue;
            }

            // Back to seconds along the same (locally linear) grid.
            var secPerBeat = (next - n.T) / Math.Max(1e-6, beatAt(next) - startBeat);
            n.Len = Math.Round(Math.Min(n.Len, (endBeat - startBeat) * secPerBeat), 4);
        }
    }

    /// <summary>
    /// Lines notes up to the beat grid: each start (and sustain end) moves <paramref name="strength"/> of the way to the
    /// nearest <paramref name="gridBeats"/> (0.25 = sixteenths); 1 snaps exactly, 0 leaves them. Notes that land
    /// together on one lane become one.
    /// </summary>
    public static List<Note> LineUp(IReadOnlyList<Note> notes, Func<double, double> beatAt, Func<double, double> timeAt, double strength, double gridBeats = 0.25)
    {
        strength = Math.Clamp(strength, 0, 1);
        double Move(double t)
        {
            var b = beatAt(t);
            var target = Math.Round(b / gridBeats) * gridBeats;
            return Math.Round(timeAt(b + (target - b) * strength), 4);
        }

        var moved = notes.Select(n =>
        {
            var c = n.Clone();
            c.T = Move(n.T);
            c.Len = n.Len > 0 ? Math.Max(0, Math.Round(Move(n.T + n.Len) - c.T, 4)) : 0;
            return c;
        });

        // Chords stay chords: notes that started together share the first one's time.
        return moved
            .GroupBy(n => (Math.Round(n.T, 3), n.Lane, n.Open)).Select(g => g.OrderByDescending(n => n.Len).First())
            .OrderBy(n => n.T).ThenBy(n => n.Open ? -1 : n.Lane).ToList();
    }

    private static bool OnGrid(double beat, double step) => Math.Abs(beat / step - Math.Round(beat / step)) * step < 0.06;

    private static List<List<Note>> Chords(List<Note> notes)
    {
        var chords = new List<List<Note>>();
        foreach (var n in notes.OrderBy(n => n.T))
        {
            if (chords.Count > 0 && Math.Abs(chords[^1][0].T - n.T) <= SameTime)
            {
                chords[^1].Add(n);
            }
            else
            {
                chords.Add(new List<Note> { n });
            }
        }

        return chords;
    }
}
