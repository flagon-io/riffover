using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Tests;

/// <summary>Practice: which section, where the music starts, when the loop goes round, and the speeds.</summary>
public class PracticeTests
{
    private static List<Section> Sections() => new()
    {
        new Section { T = 0, Name = "Intro" },
        new Section { T = 12, Name = "Verse 1" },
        new Section { T = 40, Name = "Solo" },
    };

    [Fact]
    public void Practices_the_section_a_time_falls_in_with_a_run_up_before_it()
    {
        var p = Practice.At(Sections(), 60, 45);

        Assert.Equal("Solo", p.Name);
        Assert.Equal((40, 60), (p.Start, p.End));
        Assert.Equal(38, p.From);
        Assert.Equal("SOLO · 0:40", p.Label);
        Assert.Equal(0, Practice.At(Sections(), 60, 1).From); // no run-up before the top of the song
        Assert.Equal("0:20", Practice.At(SectionBreakdown.Chunks(new List<double>(), 60), 60, 25).Label); // named by its time already
    }

    [Fact]
    public void Looping_skips_notes_outside_the_section_and_goes_round_after_its_end()
    {
        var p = new Practice(Sections(), 60, 1);

        Assert.True(p.Skips(11));
        Assert.False(p.Skips(12));
        Assert.True(p.Skips(40));
        Assert.False(p.PastEnd(40.2));
        Assert.True(p.PastEnd(40.4));

        p.Loop = false; // play on to the end of the song
        Assert.False(p.Skips(40));
        Assert.False(p.PastEnd(55));
    }

    [Fact]
    public void Moving_section_stops_at_either_end_and_starts_the_count_again()
    {
        var p = new Practice(Sections(), 60, 0);
        p.Lap(new List<NoteState>());

        Assert.False(p.Move(-1));
        Assert.True(p.Move(1));
        Assert.Equal(("Verse 1", 0, true), (p.Name, p.Loops, p.Pending));
        Assert.True(p.Move(1));
        Assert.False(p.Move(1));
    }

    [Fact]
    public void Speed_steps_down_to_half_and_back()
    {
        var p = new Practice(Sections(), 60, 0);

        Assert.False(p.ChangeSpeed(1));
        foreach (var _ in Practice.Speeds.Skip(1))
        {
            Assert.True(p.ChangeSpeed(-1));
        }

        Assert.Equal("50%", p.SpeedLabel);
        Assert.False(p.ChangeSpeed(-1));
        Assert.True(p.ChangeSpeed(1));
        Assert.Equal(0.6, p.Speed);
    }

    [Fact]
    public void A_lap_scores_the_sections_notes_only()
    {
        var p = new Practice(Sections(), 60, 1);
        NoteState N(double t, bool hit) => new(new Note { T = t }) { Hit = hit, Missed = !hit };
        var notes = new List<NoteState> { N(5, false), N(13, true), N(14, true), N(15, false), N(20, true), N(41, false) };

        Assert.Equal(75, p.Lap(notes));
        Assert.Equal((1, 75), (p.Loops, p.LastPct));
    }
}
