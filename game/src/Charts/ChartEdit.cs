using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Charts;

/// <summary>
/// The chart editor's model: one part's notes, a cursor that moves along the song's beat grid by the snap, and the edits
/// (toggle a gem, open notes, sustains, hammer-ons, delete), each undoable. The editor draws it on the highway, with the
/// strike line as the cursor. Times are song seconds, and the beat grid comes in through the delegates. No Godot: unit tested.
/// </summary>
public sealed class ChartEdit
{
    /// <summary>Stable id of the editor, in an edited chart's provenance (how the versions list knows an edit).</summary>
    public const string GeneratorId = "riffover-edit";

    /// <summary>Snaps, as divisions of a beat: quarter notes, eighths, triplets, sixteenths, sextuplets, thirty-seconds.</summary>
    public static readonly int[] Divisions = { 1, 2, 3, 4, 6, 8 };

    /// <summary>Notes this close to the cursor are "at" it.</summary>
    private const double Near = 0.012;

    private const int UndoDepth = 200;

    private readonly Func<double, double> _beatAt;
    private readonly Func<double, double> _timeAt;
    private readonly List<List<Note>> _undo = new();
    private readonly List<List<Note>> _redo = new();
    private List<Note> _notes;

    public ChartEdit(IEnumerable<Note> notes, Func<double, double> beatAt, Func<double, double> timeAt, double duration)
    {
        _notes = notes.Select(n => n.Clone()).OrderBy(n => n.T).ToList();
        _beatAt = beatAt;
        _timeAt = timeAt;
        Duration = Math.Max(1, duration);
    }

    public double Duration { get; }

    /// <summary>Song time of the cursor (on the snap grid unless set otherwise).</summary>
    public double Cursor { get; private set; }

    /// <summary>Index into <see cref="Divisions"/>; 3 = sixteenths.</summary>
    public int Snap { get; private set; } = 3;

    /// <summary>The snap as players read it: 1/4, 1/8, 1/12, 1/16, 1/24, 1/32.</summary>
    public string SnapLabel => $"1/{Divisions[Snap] * 4}";

    /// <summary>Changed since it was opened or last saved.</summary>
    public bool Dirty { get; private set; }

    public IReadOnlyList<Note> Notes => _notes;

    /// <summary>Note events, a chord counted once.</summary>
    public int Count => _notes.Select(n => Math.Round(n.T, 3)).Distinct().Count();

    public IEnumerable<Note> AtCursor => _notes.Where(n => Math.Abs(n.T - Cursor) <= Near);

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>"12.3": bar and beat of the cursor (4/4 from the first beat), for the HUD.</summary>
    public string Position
    {
        get
        {
            var b = Math.Max(0, _beatAt(Cursor));
            var beat = Math.Floor(b + 1e-6);
            return $"{(int)(beat / 4) + 1}.{(int)(beat % 4) + 1}";
        }
    }

    /// <summary>The nearest grid point (at the snap) to a song time.</summary>
    public double SnapTime(double t)
    {
        var div = Divisions[Snap];
        var b = _beatAt(Math.Clamp(t, 0, Duration));
        return Clamp(_timeAt(Math.Round(b * div) / div));
    }

    public void MoveTo(double t, bool snap = true) => Cursor = snap ? SnapTime(t) : Clamp(t);

    /// <summary>One snap forward (+) or back (−) along the grid.</summary>
    public void Step(int dir)
    {
        var div = Divisions[Snap];
        var b = Math.Round(_beatAt(Cursor) * div) / div;
        Cursor = Clamp(_timeAt(b + dir / (double)div));
    }

    /// <summary>A bar (four beats) forward or back, landing on a bar line.</summary>
    public void StepBars(int dir)
    {
        var b = _beatAt(Cursor);
        var bar = Math.Floor(b / 4 + 1e-6) * 4;
        // Back from inside a bar lands on its own bar line first.
        var target = dir > 0 ? bar + 4 * dir : b - bar > 1e-3 ? bar + 4 * (dir + 1) : bar + 4 * dir;
        Cursor = Clamp(_timeAt(target));
    }

    /// <summary>Coarser (−) or finer (+) snap. The cursor stays where it is.</summary>
    public void ChangeSnap(int dir) => Snap = Math.Clamp(Snap + dir, 0, Divisions.Length - 1);

    /// <summary>A gem on <paramref name="lane"/> at the cursor: added, or taken away if it's there. An open note there gives way.</summary>
    public void Toggle(int lane)
    {
        if (lane is < 0 or > 4)
        {
            return;
        }

        Save();
        var there = AtCursor.FirstOrDefault(n => !n.Open && n.Lane == lane);
        if (there != null)
        {
            _notes.Remove(there);
            return;
        }

        _notes.RemoveAll(n => n.Open && Math.Abs(n.T - Cursor) <= Near);
        Insert(new Note { T = Cursor, Lane = lane, Len = AtCursor.Select(n => n.Len).DefaultIfEmpty(0).Max() });
    }

    /// <summary>An open note at the cursor (replacing gems there), or none if one's there.</summary>
    public void ToggleOpen()
    {
        Save();
        var open = AtCursor.FirstOrDefault(n => n.Open);
        _notes.RemoveAll(n => Math.Abs(n.T - Cursor) <= Near);
        if (open == null)
        {
            Insert(new Note { T = Cursor, Lane = 0, Open = true });
        }
    }

    /// <summary>While the song plays: a gem placed at the snap nearest <paramref name="t"/> (never taken away).</summary>
    public void Place(int lane, double t)
    {
        var at = SnapTime(t);
        if (_notes.Any(n => !n.Open && n.Lane == lane && Math.Abs(n.T - at) <= Near))
        {
            return;
        }

        Save();
        Insert(new Note { T = at, Lane = lane });
    }

    /// <summary>Longer (+) or shorter (−) by one snap: every note at the cursor, which is a chord's sustain.</summary>
    public void Sustain(int dir)
    {
        var at = AtCursor.ToList();
        if (at.Count == 0)
        {
            return;
        }

        Save();
        var div = Divisions[Snap];
        foreach (var n in at)
        {
            var end = Math.Round(_beatAt(n.T + n.Len) * div) / div + dir / (double)div;
            var len = _timeAt(end) - n.T;
            n.Len = len < 0.1 ? 0 : Math.Round(Math.Min(len, Duration - n.T), 4);
        }
    }

    /// <summary>The notes at the cursor become hammer-ons (no strum needed), or back to strums.</summary>
    public void ToggleHopo()
    {
        var at = AtCursor.Where(n => !n.Open).ToList();
        if (at.Count == 0)
        {
            return;
        }

        Save();
        var on = !at.All(n => n.Hopo);
        foreach (var n in at)
        {
            n.Hopo = on;
            n.Tap = false;
        }
    }

    public void DeleteAtCursor()
    {
        if (!AtCursor.Any())
        {
            return;
        }

        Save();
        _notes.RemoveAll(n => Math.Abs(n.T - Cursor) <= Near);
    }

    public bool Undo() => Swap(_undo, _redo);

    public bool Redo() => Swap(_redo, _undo);

    /// <summary>Saved: nothing new to lose.</summary>
    public void MarkSaved() => Dirty = false;

    /// <summary>The next note after (+) or before (−) the cursor, for jumping between notes.</summary>
    public void JumpToNote(int dir)
    {
        var next = dir > 0
            ? _notes.Where(n => n.T > Cursor + Near).Select(n => n.T).DefaultIfEmpty(double.NaN).Min()
            : _notes.Where(n => n.T < Cursor - Near).Select(n => n.T).DefaultIfEmpty(double.NaN).Max();
        if (!double.IsNaN(next))
        {
            Cursor = next;
        }
    }

    private bool Swap(List<List<Note>> from, List<List<Note>> to)
    {
        if (from.Count == 0)
        {
            return false;
        }

        to.Add(Copy(_notes));
        _notes = from[^1];
        from.RemoveAt(from.Count - 1);
        Dirty = true;
        return true;
    }

    private void Save()
    {
        _undo.Add(Copy(_notes));
        if (_undo.Count > UndoDepth)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        Dirty = true;
    }

    private void Insert(Note note)
    {
        var i = _notes.FindIndex(n => n.T > note.T);
        _notes.Insert(i < 0 ? _notes.Count : i, note);
    }

    private double Clamp(double t) => Math.Round(Math.Clamp(t, 0, Duration), 4);

    private static List<Note> Copy(List<Note> notes) => notes.Select(n => n.Clone()).ToList();
}
