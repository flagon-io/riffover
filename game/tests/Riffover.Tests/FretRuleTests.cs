using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Tests;

/// <summary>Holding every fret mustn't play everything: only notes the held frets actually play count.</summary>
public class FretRuleTests
{
    private const double Beat = 0.5;

    private static Judge Load(IEnumerable<Note> notes)
    {
        var judge = new Judge();
        judge.Load(notes, playableFrom: 0, _ => Beat);
        return judge;
    }

    /// <summary>Strum every note on time with the given frets held the whole song.</summary>
    private static Judge StrumAll(List<Note> notes, bool[] held)
    {
        var judge = Load(notes);
        var t = 0.0;
        foreach (var at in notes.Select(n => n.T).Distinct().OrderBy(x => x))
        {
            judge.Update(at - 0.005, at - 0.005 - t, held);
            judge.Strum(at, held);
            t = at;
        }

        judge.Update(t + 1, 1, held);
        return judge;
    }

    [Fact]
    public void Holding_all_frets_only_plays_orange_notes()
    {
        var rng = new Random(7);
        var notes = Enumerable.Range(0, 200).Select(i => new Note { T = 1 + i * Beat / 2, Lane = rng.Next(5) }).ToList();
        var judge = StrumAll(notes, new[] { true, true, true, true, true });
        var orange = notes.Count(n => n.Lane == 4);
        Assert.True(judge.Hits <= orange, $"{judge.Hits} hits with every fret held; only {orange} notes are orange");
    }

    [Fact]
    public void Anchoring_lower_frets_still_plays_a_single_note()
    {
        var notes = new List<Note> { new() { T = 1, Lane = 2 } };
        var judge = StrumAll(notes, new[] { true, true, true, false, false });
        Assert.Equal(1, judge.Hits);
    }

    [Fact]
    public void A_fret_above_the_note_misses_it()
    {
        var notes = new List<Note> { new() { T = 1, Lane = 1 } };
        var judge = StrumAll(notes, new[] { false, true, true, false, false });
        Assert.Equal(0, judge.Hits);
    }

    [Fact]
    public void A_chord_needs_exactly_its_frets_above_its_lowest()
    {
        var chord = new List<Note> { new() { T = 1, Lane = 0 }, new() { T = 1, Lane = 2 } };
        Assert.Equal(0, StrumAll(chord, new[] { true, true, true, false, false }).Hits);
        Assert.Equal(2, StrumAll(chord, new[] { true, false, true, false, false }).Hits);
    }
}
