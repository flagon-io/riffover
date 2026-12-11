using Riffover.Charts;
using Riffover.Game;
using Riffover.Game.Vocals;

namespace Riffover.Tests.Vocals;

/// <summary>What the vocal track shows at a moment: notes in place, the lyric line, the pitch cursor.</summary>
public class VocalTrackTests
{
    /// <summary>"Hel- lo + world" (C4, E4, a slide to G4, spoken "hey") from 1 s, then "Low notes" an octave down from 6 s.</summary>
    private static VocalPart Part()
    {
        var part = new VocalPart();
        void N(double t, double len, int pitch, string lyric) => part.Notes.Add(new VocalNote { T = t, Len = len, Pitch = pitch, Lyric = lyric });
        N(1.0, 0.4, 60, "Hel-");
        N(1.5, 0.4, 64, "lo");
        N(1.9, 0.4, 67, "+");
        N(2.5, 0.4, 0, "hey#");
        part.Phrases.Add(new Phrase { T = 1.0, Len = 2.0 });
        N(6.0, 0.5, 48, "Low");
        N(6.6, 0.5, 50, "notes");
        part.Phrases.Add(new Phrase { T = 6.0, Len = 1.2 });
        return part;
    }

    [Fact]
    public void Notes_scroll_in_from_the_right_and_reach_now_when_due()
    {
        var part = Part();

        var early = VocalTrack.At(part, 0);
        var due = VocalTrack.At(part, 1.0);

        var first = early.Notes.Single(n => n.Index == 0);
        Assert.True(first.X0 > early.NowX);
        Assert.Equal(due.NowX, due.Notes.Single(n => n.Index == 0).X0, 9);
        // Five seconds in view: the second line (from 6 s) isn't there yet at 0 s.
        Assert.DoesNotContain(early.Notes, n => n.Index == 4);
    }

    [Fact]
    public void Higher_notes_sit_higher_and_slides_start_from_the_note_before()
    {
        var view = VocalTrack.At(Part(), 1.0);
        var c = view.Notes.Single(n => n.Index == 0);
        var e = view.Notes.Single(n => n.Index == 1);
        var slide = view.Notes.Single(n => n.Index == 2);

        Assert.True(e.Y > c.Y);
        Assert.True(slide.Slide);
        Assert.Equal(e.Y, slide.FromY, 9);
        Assert.True(slide.Y > slide.FromY);
        Assert.True(view.Notes.Single(n => n.Index == 3).Spoken);
    }

    [Fact]
    public void The_range_follows_the_line_and_the_next_with_room_around_it()
    {
        var view = VocalTrack.At(Part(), 1.0);

        // This line (C4 to G4) and the next (C3 to D3): all of it, at least an octave and a half.
        Assert.True(view.Low < 48 && view.High > 67);
        Assert.True(view.High - view.Low >= VocalTrack.MinSpan);
        Assert.All(view.Notes.Where(n => !n.Spoken), n => Assert.InRange(n.Y, 0.01, 0.99));
    }

    [Fact]
    public void The_lyric_line_lights_up_as_it_is_sung()
    {
        var part = Part();

        var before = VocalTrack.At(part, 0.5);
        var during = VocalTrack.At(part, 1.6);

        Assert.Equal(new[] { "Hel", "lo", "hey" }, before.Line.Select(s => s.Text));
        Assert.True(before.Line[0].JoinsNext);
        Assert.All(before.Line, s => Assert.Equal(VocalSyllableState.Upcoming, s.State));
        Assert.Equal(new[] { VocalSyllableState.Sung, VocalSyllableState.Singing, VocalSyllableState.Upcoming }, during.Line.Select(s => s.State));
        // "lo" is still being sung through its slide.
        Assert.Equal(VocalSyllableState.Singing, VocalTrack.At(part, 2.1).Line[1].State);
        Assert.Equal("Low notes", during.NextLine);
    }

    [Fact]
    public void Between_lines_the_next_line_is_shown()
    {
        var view = VocalTrack.At(Part(), 4.5);

        Assert.Equal(new[] { "Low", "notes" }, view.Line.Select(s => s.Text));
        Assert.Equal("", view.NextLine);
    }

    [Fact]
    public void The_cursor_shows_the_sung_pitch_in_the_octave_of_the_note()
    {
        var part = Part();
        var judge = new VocalJudge();
        judge.Load(part, Difficulty.Expert);

        Assert.Null(VocalTrack.At(part, 1.2, judge).CursorY);

        // E4 due; sung an octave down, dead on.
        judge.Sing(new PitchReading(1.6, 52, 1, -20));
        var view = VocalTrack.At(part, 1.6, judge);
        var e = view.Notes.Single(n => n.Index == 1);

        Assert.NotNull(view.CursorY);
        Assert.Equal(e.Y, view.CursorY!.Value, 9);
        Assert.Equal(1, view.CursorOnPitch);

        // Unvoiced: no cursor.
        judge.Sing(PitchReading.Unvoiced(1.7, -70));
        Assert.Null(VocalTrack.At(part, 1.7, judge).CursorY);
    }

    [Fact]
    public void Notes_carry_how_they_were_sung()
    {
        var part = Part();
        var judge = new VocalJudge();
        judge.Load(part, Difficulty.Expert);
        for (var t = 1.0; t <= 1.4; t += 0.01)
        {
            judge.Sing(new PitchReading(t, 60, 1, -20));
        }

        judge.Advance(1.6);
        var view = VocalTrack.At(part, 1.6, judge);

        Assert.Equal(NoteMark.Hit, view.Notes.Single(n => n.Index == 0).Mark);
        Assert.True(view.Notes.Single(n => n.Index == 0).Fill > 0.9);
        Assert.NotNull(view.PhraseFill);
    }

    /// <summary>A harmony a third above "Hel- lo" (1 s), resting while the lead sings "Low notes" (6 s).</summary>
    private static VocalPart Harmony()
    {
        var part = new VocalPart();
        part.Notes.Add(new VocalNote { T = 1.0, Len = 0.4, Pitch = 64, Lyric = "Hel-" });
        part.Notes.Add(new VocalNote { T = 1.5, Len = 0.4, Pitch = 67, Lyric = "lo" });
        part.Phrases.Add(new Phrase { T = 1.0, Len = 1.0 });
        return part;
    }

    [Fact]
    public void The_other_lines_show_as_guides_and_frame_the_track_while_this_one_rests()
    {
        var lead = Part();
        var harmony = Harmony();

        var together = VocalTrack.At(harmony, 1.0, guides: new[] { lead, harmony });
        Assert.Equal(2, together.Notes.Count);
        Assert.Contains(together.Guides, g => g.Index == 0); // the lead's "Hel-" under it
        Assert.All(together.Guides, g => Assert.False(g.Spoken)); // spoken lead notes aren't guides

        var resting = VocalTrack.At(harmony, 6.2, guides: new[] { lead, harmony });
        Assert.Empty(resting.Notes);
        Assert.InRange(resting.Low, 30, 48); // framed on the lead's low line, not a default range
        Assert.Contains(resting.Guides, g => g.Index == 4);
        Assert.Equal(resting.Guides.Count, resting.GuideOf.Count);
        Assert.All(resting.GuideOf, at => Assert.Equal(0, at)); // every guide here is the lead's: the first line passed
    }
}

/// <summary>Which vocal lines a chart offers a singer.</summary>
public class VocalLineTests
{
    private static VocalPart Line(int notes)
    {
        var part = new VocalPart();
        for (var i = 0; i < notes; i++)
        {
            part.Notes.Add(new VocalNote { T = i, Len = 0.5, Pitch = 60, Lyric = "la" });
        }

        return part;
    }

    [Fact]
    public void The_lead_then_each_harmony_with_notes()
    {
        var chart = new Chart { Vocals = new() { [Chart.LeadVocals] = Line(10), ["harm1"] = Line(10), ["harm2"] = Line(0), ["harm3"] = Line(4) } };

        Assert.Equal(new[] { 0, 1, 3 }, chart.VocalLines());
        Assert.Equal(4, chart.VocalLine(3)!.Notes.Count);
        Assert.Same(chart.LeadVocalPart, chart.VocalLine(2)); // an empty harmony falls back to the lead
        Assert.Equal("HARMONY 3", Chart.VocalLineName(3));
        Assert.Empty(new Chart().VocalLines());
    }
}

