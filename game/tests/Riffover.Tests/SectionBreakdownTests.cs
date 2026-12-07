using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Tests;

/// <summary>The results screen's section by section breakdown, and the section it suggests practicing.</summary>
public class SectionBreakdownTests
{
    private static NoteState N(double t, bool hit, bool skipped = false) =>
        new(new Note { T = t }) { Hit = hit, Missed = !hit && !skipped, Skipped = skipped };

    private static List<Section> S(params (double T, string Name)[] s) => s.Select(x => new Section { T = x.T, Name = x.Name }).ToList();

    [Fact]
    public void Counts_each_sections_hits_and_leaves_out_skipped_notes_and_empty_sections()
    {
        var sections = S((0, "Intro"), (10, "Verse 1"), (20, "Break"), (30, "Chorus"));
        var notes = new List<NoteState>
        {
            N(1, true), N(2, true),
            N(11, true), N(12, false), N(13, false), N(14, true, skipped: true),
            N(31, true),
        };

        var r = SectionBreakdown.Of(notes, sections, 40);

        Assert.Equal(new[] { "Intro", "Verse 1", "Chorus" }, r.Select(x => x.Name));
        Assert.Equal((2, 2), (r[0].Hits, r[0].Total));
        Assert.Equal((1, 3), (r[1].Hits, r[1].Total));
        Assert.Equal(33, r[1].Pct);
        Assert.Equal((10, 20), (r[1].Start, r[1].End)); // ends where the next section starts, empty or not
        Assert.Equal(40, r[2].End);
    }

    [Fact]
    public void A_run_that_stopped_early_counts_only_the_notes_it_reached()
    {
        var sections = S((0, "Verse"), (10, "Chorus"));
        var notes = new List<NoteState> { N(1, true), N(2, false), new(new Note { T = 11 }), new(new Note { T = 12 }) };

        var r = SectionBreakdown.Of(notes, sections, 20);

        Assert.Equal("Verse", Assert.Single(r).Name);
        Assert.Equal((1, 2), (r[0].Hits, r[0].Total));
    }

    [Fact]
    public void Weakest_is_the_lowest_section_with_enough_notes_and_none_when_all_clean()
    {
        SectionResult R(string name, double start, int hits, int total) => new(name, start, start + 10, hits, total);
        var sections = new List<SectionResult> { R("Verse", 0, 9, 10), R("Fill", 10, 0, 3), R("Solo", 20, 12, 20), R("Outro", 30, 6, 10) };

        Assert.Equal("Solo", SectionBreakdown.Weakest(sections)?.Name); // 60%: the Fill has too few notes to count
        Assert.Null(SectionBreakdown.Weakest(new List<SectionResult> { R("Verse", 0, 50, 50), R("Chorus", 10, 99, 100) }));
    }

    [Fact]
    public void A_chart_without_sections_is_cut_on_bar_lines_into_stretches_named_by_time()
    {
        var bars = Enumerable.Range(0, 60).Select(i => i * 2.4).ToList(); // 100 BPM in 4/4
        var sections = SectionBreakdown.Chunks(bars, 130);

        Assert.Equal(new[] { "0:00", "0:21", "0:43", "1:04", "1:26", "1:48" }, sections.Select(s => s.Name));
        Assert.All(sections.Skip(1), s => Assert.Contains(s.T, bars));
    }

    [Fact]
    public void A_short_last_stretch_folds_into_the_one_before()
    {
        var sections = SectionBreakdown.Chunks(new List<double>(), 45); // no beat grid: plain 20 s steps

        Assert.Equal(new[] { 0.0, 20 }, sections.Select(s => s.T)); // 40-45 is too short to stand alone
    }

    [Fact]
    public void Named_sections_get_an_intro_when_the_first_starts_late()
    {
        var chart = new Chart { DurationSec = 100, Sections = S((8, "Verse 1"), (40, "Chorus"), (120, "Past the end")) };

        Assert.Equal(new[] { "Intro", "Verse 1", "Chorus" }, SectionBreakdown.SectionsOf(chart).Select(s => s.Name));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(59.99, "0:59")]
    [InlineData(725, "12:05")]
    public void Clock_reads_minutes_and_seconds(double sec, string text) => Assert.Equal(text, SectionBreakdown.Clock(sec));
}
