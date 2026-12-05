using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Tests;

public class SurgeTests
{
    private const double Beat = 0.5;

    /// <summary>A single green note every beat for a minute, with phrases on beats 16, 64 and 112, 8 beats each.</summary>
    private static Judge Loaded(out List<Note> notes)
    {
        notes = Enumerable.Range(0, 120).Select(i => new Note { T = 1 + i * Beat, Lane = 0 }).ToList();
        var phrases = new[] { 16, 64, 112 }.Select(b => new Phrase { T = 1 + b * Beat - 0.01, Len = 8 * Beat }).ToList();
        var judge = new Judge();
        judge.Load(notes, playableFrom: 0, _ => Beat, surge: phrases);
        return judge;
    }

    private static void PlayThrough(Judge judge, double until, Func<NoteState, bool>? skip = null)
    {
        var held = new bool[5];
        foreach (var n in judge.Notes.Where(n => n.T <= until).ToList())
        {
            judge.Update(n.T - 0.01, 0.01, held);
            if (skip?.Invoke(n) == true)
            {
                continue;
            }

            held[0] = true;
            judge.Strum(n.T, held);
            held[0] = false;
            judge.FretsChanged(n.T + 0.01, held);
        }

        judge.Update(until, 0.01, held);
    }

    [Fact]
    public void A_phrase_is_the_notes_starting_inside_it()
    {
        var judge = Loaded(out _);
        var phrases = judge.Notes.Where(n => n.SurgePhrase >= 0).GroupBy(n => n.SurgePhrase).ToList();
        Assert.Equal(3, phrases.Count);
        Assert.All(phrases, p => Assert.Equal(8, p.Count()));
        Assert.Equal(1 + 16 * Beat, phrases[0].First().T, 3);
    }

    [Fact]
    public void Without_phrases_there_is_no_surge_to_earn()
    {
        var notes = Enumerable.Range(0, 120).Select(i => new Note { T = 1 + i * Beat, Lane = 0 }).ToList();
        var judge = new Judge();
        judge.Load(notes, playableFrom: 0, _ => Beat);
        Assert.All(judge.Notes, n => Assert.Equal(-1, n.SurgePhrase));
    }

    [Fact]
    public void Completing_a_phrase_fills_a_quarter_and_two_make_it_ready()
    {
        var judge = Loaded(out _);
        PlayThrough(judge, 1 + 24 * Beat);
        Assert.Equal(0.25f, judge.SurgeMeter, 3);
        Assert.False(judge.SurgeReady);

        PlayThrough(judge, 1 + 72 * Beat);
        Assert.Equal(0.5f, judge.SurgeMeter, 3);
        Assert.True(judge.SurgeReady);
    }

    [Fact]
    public void Missing_one_note_loses_the_phrase()
    {
        var judge = Loaded(out _);
        var victim = judge.Notes.First(n => n.SurgePhrase == 0);
        PlayThrough(judge, 1 + 24 * Beat, n => n == victim);
        Assert.Equal(0f, judge.SurgeMeter);
        Assert.All(judge.Notes.Where(n => n.SurgePhrase == 0), n => Assert.True(n.SurgeLost));
    }

    [Fact]
    public void Surge_doubles_the_multiplier_then_drains_over_32_beats_per_full_meter()
    {
        var judge = Loaded(out _);
        PlayThrough(judge, 1 + 72 * Beat);
        var before = judge.Multiplier;
        Assert.True(judge.ActivateSurge());
        Assert.Equal(before * 2, judge.Multiplier);

        // Half a meter lasts 16 beats.
        var held = new bool[5];
        judge.Update(1 + 72 * Beat + 15 * Beat, 15 * Beat, held);
        Assert.True(judge.SurgeActive);
        judge.Update(1 + 72 * Beat + 17 * Beat, 2 * Beat, held);
        Assert.False(judge.SurgeActive);
        Assert.Equal(before == 0 ? 0 : judge.BaseMultiplier, judge.Multiplier);
    }

    [Fact]
    public void Cannot_activate_below_half_a_meter()
    {
        var judge = Loaded(out _);
        PlayThrough(judge, 1 + 24 * Beat);
        Assert.False(judge.ActivateSurge());
        Assert.False(judge.SurgeActive);
    }
}
