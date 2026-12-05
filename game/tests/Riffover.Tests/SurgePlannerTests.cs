using Riffover.Charts;

namespace Riffover.Tests;

/// <summary>Where Riffover puts Surge phrases on a part without its own: at the song's turns, never on a timer.</summary>
public class SurgePlannerTests
{
    private const double Beat = 0.5; // 120 BPM: a 4/4 bar is 2 s

    private static List<double> Bars(int count) => Enumerable.Range(0, count).Select(b => b * 4 * Beat).ToList();

    /// <summary>Eighth notes on every bar from bar 0 to <paramref name="bars"/>, lanes walking.</summary>
    private static List<Note> Eighths(int bars, Func<int, bool>? playBar = null) =>
        Enumerable.Range(0, bars * 8).Where(i => playBar?.Invoke(i / 8) ?? true)
            .Select(i => new Note { T = i * Beat / 2, Lane = i % 5 }).ToList();

    private static void AssertSane(List<Phrase> phrases, List<Note> notes, List<double> bars)
    {
        Assert.Equal(phrases.OrderBy(p => p.T), phrases);
        foreach (var p in phrases)
        {
            Assert.Contains(bars, b => Math.Abs(b - p.T) < 0.001); // starts on a bar line
            Assert.True(p.T >= bars[4] - 0.001, $"phrase at {p.T} is in the opening bars");
            Assert.True(notes.Select(n => n.T).Distinct().Count(p.Contains) >= 4);
        }

        foreach (var (a, b) in phrases.Zip(phrases.Skip(1)))
        {
            Assert.True(b.T - (a.T + a.Len) >= 6 * 4 * Beat - 0.01, $"phrases at {a.T} and {b.T} are too close");
        }
    }

    [Fact]
    public void Phrases_lead_into_the_charts_sections()
    {
        var notes = Eighths(64);
        var bars = Bars(66);
        var sections = new[] { 0, 16, 32, 48 }.Select(b => new Section { T = b * 4 * Beat, Name = b == 32 ? "Chorus" : "Verse" }).ToList();

        var phrases = SurgePlanner.Plan(notes, bars, sections, _ => Beat);

        AssertSane(phrases, notes, bars);
        Assert.Equal(new[] { 16, 32, 48 }.Select(b => b * 4 * Beat), phrases.Select(p => Math.Round(p.T + p.Len, 3)));
        Assert.All(phrases, p => Assert.Equal(4 * Beat * 2, p.Len, 3)); // two bars: about five seconds at this tempo
    }

    [Fact]
    public void Without_sections_a_change_in_the_playing_is_a_turn()
    {
        // Sparse verse for 12 bars, then a busy riff: the phrase leads into the riff.
        var notes = Eighths(12).Where((_, i) => i % 4 == 0).Concat(Eighths(32).Where(n => n.T >= 12 * 4 * Beat)).ToList();
        var bars = Bars(34);

        var phrases = SurgePlanner.Plan(notes, bars, null, _ => Beat);

        AssertSane(phrases, notes, bars);
        Assert.Contains(phrases, p => Math.Abs(p.T + p.Len - 12 * 4 * Beat) < 0.001 || Math.Abs(p.T - 12 * 4 * Beat) < 0.001);
    }

    [Fact]
    public void A_phrase_takes_in_the_sustain_it_ends_on()
    {
        var notes = Eighths(64);
        notes.RemoveAll(n => n.T >= 15.5 * 4 * Beat && n.T < 16.5 * 4 * Beat);
        notes.Add(new Note { T = 16 * 4 * Beat, Lane = 2, Len = 3 * Beat }); // held across the turn
        notes = notes.OrderBy(n => n.T).ToList();
        var bars = Bars(66);
        var sections = new[] { 0, 16, 40 }.Select(b => new Section { T = b * 4 * Beat, Name = "Part" }).ToList();

        var phrases = SurgePlanner.Plan(notes, bars, sections, _ => Beat);

        var lead = Assert.Single(phrases, p => Math.Abs(p.T - 14 * 4 * Beat) < 0.001);
        Assert.True(lead.Contains(16 * 4 * Beat), "the held note at the turn is in the phrase");
    }

    [Fact]
    public void Steady_playing_gets_phrases_on_8_bar_groups_about_every_25_seconds()
    {
        var notes = Eighths(100);
        var bars = Bars(102);

        var phrases = SurgePlanner.Plan(notes, bars, null, _ => Beat);

        AssertSane(phrases, notes, bars);
        Assert.InRange(phrases.Count, 6, 9); // 200 s of playing
        Assert.All(phrases, p => Assert.Equal(0, Math.Round(p.T + p.Len, 3) / (4 * Beat) % 8, 3)); // each leads into an 8-bar group
        Assert.Equal(phrases.Select(p => p.T), SurgePlanner.Plan(notes, bars, null, _ => Beat).Select(p => p.T)); // deterministic
    }

    [Fact]
    public void Choruses_win_over_other_sections()
    {
        var notes = Eighths(40);
        var bars = Bars(42);
        // Turns at 8, 16, 24, 32; only room for one or two phrases this close together.
        var sections = new[] { 0, 8, 16, 24, 32 }.Select(b => new Section { T = b * 4 * Beat, Name = b == 24 ? "Chorus 1" : "Verse" }).ToList();

        var phrases = SurgePlanner.Plan(notes, bars, sections, _ => Beat);

        Assert.Contains(phrases, p => Math.Abs(p.T + p.Len - 24 * 4 * Beat) < 0.001);
    }

    [Fact]
    public void A_whole_chart_gets_the_same_phrases_on_every_difficulty()
    {
        var chart = new Chart
        {
            Beats = Enumerable.Range(0, 300).Select(b => b * Beat).ToList(),
            Parts = { ["guitar"] = new() { ["expert"] = Eighths(60), ["easy"] = Eighths(60).Where((_, i) => i % 4 == 0).ToList() } },
            Sections = new[] { 0, 16, 32, 48 }.Select(b => new Section { T = b * 4 * Beat, Name = "S" }).ToList(),
        };

        var phrases = SurgePlanner.Plan(chart, Instrument.Guitar);

        Assert.Equal(3, phrases.Count);
        Assert.Empty(SurgePlanner.Plan(chart, Instrument.Drums));
    }
}
