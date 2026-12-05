using Riffover.Charts;

namespace Riffover.Tests.Record;

/// <summary>The chart editor's model: moving along the grid, toggling gems, sustains, hammer-ons and undo.</summary>
public class ChartEditTests
{
    // 120 BPM: a beat every half second.
    private static ChartEdit Edit(params Note[] notes) => new(notes, t => t * 2, b => b / 2, 60);

    [Fact]
    public void The_cursor_steps_by_the_snap_and_by_bars()
    {
        var e = Edit();
        e.Step(1);
        Assert.Equal(0.125, e.Cursor); // a sixteenth
        e.ChangeSnap(-3);
        Assert.Equal("1/4", e.SnapLabel);
        e.Step(1);
        Assert.Equal(0.5, e.Cursor); // snapped to the grid, then a beat on
        e.StepBars(1);
        Assert.Equal(2.0, e.Cursor);
        Assert.Equal("2.1", e.Position);
        e.MoveTo(2.6);
        e.StepBars(-1);
        Assert.Equal(2.0, e.Cursor); // back to its own bar line first
        e.StepBars(-1);
        Assert.Equal(0.0, e.Cursor);
        e.Step(-1);
        Assert.Equal(0.0, e.Cursor); // never before the song
    }

    [Fact]
    public void Toggling_adds_and_removes_gems_and_makes_chords()
    {
        var e = Edit();
        e.MoveTo(1.0);
        e.Toggle(0);
        e.Toggle(2);
        Assert.Equal(new[] { 0, 2 }, e.AtCursor.Select(n => n.Lane).OrderBy(l => l));
        Assert.Equal(1, e.Count);
        e.Toggle(0);
        Assert.Equal(new[] { 2 }, e.AtCursor.Select(n => n.Lane));
        Assert.True(e.Dirty);
    }

    [Fact]
    public void Open_notes_and_gems_replace_each_other()
    {
        var e = Edit(new Note { T = 1.0, Lane = 1 });
        e.MoveTo(1.0);
        e.ToggleOpen();
        Assert.True(Assert.Single(e.AtCursor).Open);
        e.Toggle(3);
        Assert.Equal(3, Assert.Single(e.AtCursor).Lane);
    }

    [Fact]
    public void Sustains_grow_and_shrink_by_the_snap()
    {
        var e = Edit(new Note { T = 1.0, Lane = 1 }, new Note { T = 1.0, Lane = 3 });
        e.MoveTo(1.0);
        e.ChangeSnap(-3); // quarters
        e.Sustain(1);
        e.Sustain(1);
        Assert.All(e.AtCursor, n => Assert.Equal(1.0, n.Len, 3));
        e.Sustain(-1);
        e.Sustain(-1);
        Assert.All(e.AtCursor, n => Assert.Equal(0, n.Len));
    }

    [Fact]
    public void Hammer_ons_toggle_for_the_whole_chord()
    {
        var e = Edit(new Note { T = 1.0, Lane = 1 }, new Note { T = 1.0, Lane = 2, Hopo = true });
        e.MoveTo(1.0);
        e.ToggleHopo();
        Assert.All(e.AtCursor, n => Assert.True(n.Hopo));
        e.ToggleHopo();
        Assert.All(e.AtCursor, n => Assert.False(n.Hopo));
    }

    [Fact]
    public void Placing_while_playing_snaps_and_never_removes()
    {
        var e = Edit();
        e.Place(2, 1.06); // sixteenths: 1.0 is nearest... 1.125 is 0.065 away, 1.0 is 0.06
        e.Place(2, 1.01);
        var n = Assert.Single(e.Notes);
        Assert.Equal(1.0, n.T);
    }

    [Fact]
    public void Undo_and_redo_walk_the_edits()
    {
        var e = Edit();
        e.MoveTo(1.0);
        e.Toggle(0);
        e.Toggle(1);
        Assert.True(e.Undo());
        Assert.Single(e.Notes);
        Assert.True(e.Undo());
        Assert.Empty(e.Notes);
        Assert.False(e.Undo());
        Assert.True(e.Redo());
        Assert.Single(e.Notes);
        e.Toggle(4); // a new edit clears what could be redone
        Assert.False(e.CanRedo);
    }

    [Fact]
    public void Jumping_moves_between_notes()
    {
        var e = Edit(new Note { T = 1.0, Lane = 1 }, new Note { T = 3.25, Lane = 2 });
        e.JumpToNote(1);
        Assert.Equal(1.0, e.Cursor);
        e.JumpToNote(1);
        Assert.Equal(3.25, e.Cursor);
        e.JumpToNote(-1);
        Assert.Equal(1.0, e.Cursor);
        e.Toggle(1);
        e.DeleteAtCursor();
        Assert.Single(e.Notes);
    }
}
