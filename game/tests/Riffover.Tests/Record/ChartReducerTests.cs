using Riffover.Charts;

namespace Riffover.Tests.Record;

/// <summary>Lower difficulties made from Expert, and lining notes up to the beat.</summary>
public class ChartReducerTests
{
    // 120 BPM: a beat every half second.
    private static double BeatAt(double t) => t * 2;
    private static double TimeAt(double b) => b / 2;

    private static Note N(double t, int lane, double len = 0) => new() { T = t, Lane = lane, Len = len };

    [Fact]
    public void Each_difficulty_is_sparser_than_the_one_above()
    {
        // Sixteenths for four bars.
        var expert = Enumerable.Range(0, 64).Select(i => N(i * 0.125, i % 5)).ToList();
        var parts = ChartReducer.Difficulties(expert, BeatAt, drums: false);
        var counts = new[] { "expert", "hard", "medium", "easy" }.Select(k => parts[k].Count).ToArray();
        Assert.Equal(64, counts[0]);
        Assert.True(counts[0] > counts[1] && counts[1] > counts[2] && counts[2] > counts[3], string.Join(",", counts));
        Assert.Equal(32, counts[1]); // eighths: one every half beat
        Assert.Equal(16, counts[2]); // quarters
        Assert.Equal(8, counts[3]); // halves
    }

    [Fact]
    public void Lower_difficulties_keep_the_notes_on_the_beat()
    {
        // An off-beat note just before a beat note: Medium keeps the beat.
        var expert = new List<Note> { N(0.25, 1), N(0.5, 3) };
        var medium = ChartReducer.Difficulties(expert, BeatAt, drums: false)["medium"];
        var note = Assert.Single(medium);
        Assert.Equal(0.5, note.T);
    }

    [Fact]
    public void Chords_thin_out_and_easy_has_none()
    {
        var expert = new List<Note> { N(0, 0), N(0, 2), N(0, 4) };
        var parts = ChartReducer.Difficulties(expert, BeatAt, drums: false);
        Assert.Equal(new[] { 0, 4 }, parts["hard"].Select(n => n.Lane));
        Assert.Equal(new[] { 0, 3 }, parts["medium"].Select(n => n.Lane)); // orange folds onto blue
        Assert.Equal(new[] { 0 }, parts["easy"].Select(n => n.Lane));
    }

    [Fact]
    public void Easy_uses_three_lanes_and_no_hammer_ons()
    {
        var expert = new List<Note> { N(0, 4), new() { T = 1, Lane = 3, Hopo = true } };
        var parts = ChartReducer.Difficulties(expert, BeatAt, drums: false);
        Assert.All(parts["easy"], n => Assert.InRange(n.Lane, 0, 2));
        Assert.DoesNotContain(parts["medium"], n => n.Hopo);
        Assert.Contains(parts["hard"], n => n.Hopo);
    }

    [Fact]
    public void Sustains_end_before_the_next_note()
    {
        var expert = new List<Note> { N(0, 0, 2.0), N(1.0, 1) };
        var medium = ChartReducer.Difficulties(expert, BeatAt, drums: false)["medium"];
        var held = medium.First(n => n.T == 0);
        Assert.True(held.Len <= 0.75 + 1e-6, $"{held.Len}"); // half a beat before the next note at 1.0 s
        Assert.True(held.Len > 0);
    }

    [Fact]
    public void Drums_keep_the_snare_over_the_kick_on_easy()
    {
        var expert = new List<Note> { N(0, 0), N(0, 1), N(0, 3) };
        var parts = ChartReducer.Difficulties(expert, BeatAt, drums: true);
        Assert.Equal(new[] { 1 }, parts["easy"].Select(n => n.Lane));
        Assert.Equal(2, parts["medium"].Count);
        Assert.DoesNotContain(parts["medium"], n => n.Lane == 0);
    }

    [Fact]
    public void Lining_up_snaps_to_sixteenths_or_moves_part_way()
    {
        var notes = new List<Note> { N(0.27, 1), N(0.27, 3), N(1.01, 2, 0.48) };
        var tight = ChartReducer.LineUp(notes, BeatAt, TimeAt, 1);
        Assert.Equal(new[] { 0.25, 0.25, 1.0 }, tight.Select(n => n.T));
        Assert.Equal(0.5, tight[2].Len, 3);

        var gentle = ChartReducer.LineUp(notes, BeatAt, TimeAt, 0.5);
        Assert.Equal(0.26, gentle[0].T, 3);

        var off = ChartReducer.LineUp(notes, BeatAt, TimeAt, 0);
        Assert.Equal(0.27, off[0].T, 3);
    }
}
