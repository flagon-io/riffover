using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Charts.Learn;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class FreestyleTests
{
    /// <summary>120 BPM, a note a beat from 1 s to 20 s; the solo is from 5 s to 13 s.</summary>
    private static Judge Solo(IReadOnlyList<Phrase>? surge = null, bool drums = false)
    {
        var judge = new Judge();
        judge.SetLeniency(Leniency.Standard, Difficulty.Expert, drums);
        judge.Load(Enumerable.Range(2, 38).Select(i => new Note { T = i * 0.5, Lane = 1 }), 0, _ => 0.5, hopos: !drums, surge: surge);
        judge.UseFreestyle(new[] { new Phrase { T = 5, Len = 8 } }, t => t * 2);
        judge.UseSolos(new[] { new Phrase { T = 5, Len = 8 } });
        return judge;
    }

    private static bool[] Held(params int[] frets) => Enumerable.Range(0, 5).Select(frets.Contains).ToArray();

    private static void Run(Judge judge, double from, double to, Action<double>? each = null)
    {
        for (var i = (int)Math.Round(from * 100); i < (int)Math.Round(to * 100); i++)
        {
            judge.Update(i / 100.0, 0.01, Held());
            each?.Invoke(i / 100.0);
        }
    }

    [Fact]
    public void Nothing_in_a_freestyle_solo_can_go_wrong()
    {
        var judge = Solo();
        var ended = new List<FreestyleResult>();
        judge.FreestyleEnded += ended.Add;
        Assert.Equal(22, judge.Playable);
        void HitCharted(double t)
        {
            if (Math.Abs(t * 2 - Math.Round(t * 2)) < 1e-9 && t is >= 1 and < 5 or >= 13 and < 20 && Math.Abs(t * 2 - Math.Round(t * 2)) < 1e-9)
            {
                judge.Strum(t, Held(1));
            }
        }

        Run(judge, 0, 5, HitCharted);
        var streak = judge.Streak;
        Assert.Equal(8, streak);
        var random = new Random(1);
        Run(judge, 5, 13, t =>
        {
            if (random.Next(9) == 0)
            {
                judge.Strum(t, Held(random.Next(5), random.Next(5)));
            }
            else if (random.Next(9) == 0)
            {
                judge.FretsChanged(t, Held(random.Next(5)));
            }
        });
        Assert.Equal(streak, judge.Streak);
        Assert.Equal(0, judge.Misses + judge.Overstrums);
        Run(judge, 13, 21, HitCharted);
        Assert.Equal((22, 0, 0, 1.0), (judge.Hits, judge.Misses, judge.Overstrums, judge.Accuracy));
        Assert.Single(ended);
    }

    [Fact]
    public void Playing_nothing_costs_nothing_and_pays_nothing()
    {
        var judge = Solo();
        Run(judge, 0, 5, t => { if (t >= 1 && Math.Abs(t * 2 - Math.Round(t * 2)) < 1e-9) judge.Strum(t, Held(1)); });
        var (score, streak) = (judge.Score, judge.Streak);
        FreestyleResult? result = null;
        judge.FreestyleEnded += r => result = r;
        Run(judge, 5, 13);
        judge.Strum(13, Held(1));
        judge.Update(13.05, 0.01, Held());
        Assert.Equal("NOT A NOTE", result?.Call);
        Assert.Equal(streak + 1, judge.Streak);
        Assert.Equal(score + 50, judge.Score);
    }

    [Fact]
    public void The_first_note_after_a_solo_still_waits_for_the_fingers()
    {
        var judge = Solo();
        Run(judge, 0, 12.98, x => { if (x is >= 1 and < 5 && Math.Abs(x * 2 - Math.Round(x * 2)) < 1e-9) judge.Strum(x, Held(1)); });
        judge.Update(13.01, 0.01, Held());
        judge.Strum(13.01, Held()); // the strum lands first
        judge.FretsChanged(13.04, Held(1));
        Assert.Equal((9, 0, 0), (judge.Hits, judge.Misses, judge.Overstrums));
    }

    [Theory]
    [InlineData(4.88)] // a little early
    [InlineData(13.2)] // still going when it ends, before the next note
    public void The_edges_are_free_too(double t)
    {
        var judge = Solo();
        Run(judge, 0, t, x => { if (x is >= 1 and < 5 && Math.Abs(x * 2 - Math.Round(x * 2)) < 1e-9 || Math.Abs(x - 13) < 1e-9) judge.Strum(x, Held(1)); });
        judge.Strum(t, Held(4));
        judge.Update(t + 0.1, 0.1, Held(4));
        Assert.Equal(0, judge.Overstrums);
        Assert.True(judge.Streak >= 8);
        judge.Strum(18.25, Held(4));
        Assert.Equal(1, judge.Overstrums); // back to normal afterwards
    }

    [Fact]
    public void Frets_hammer_on_and_let_go_only_while_a_note_rings()
    {
        var judge = Solo();
        var played = new List<(int Mask, bool Legato)?>();
        judge.FreestylePlayed += n => played.Add(n is { } x ? (x.Mask, x.Legato) : null);
        judge.FretsChanged(6, Held(0)); // nothing rings yet
        judge.Strum(6.1, Held(0));
        judge.FretsChanged(6.3, Held(0, 2)); // hammer-on
        judge.FretsChanged(6.4, Held(2)); // letting go under it changes nothing
        judge.FretsChanged(6.5, Held()); // stops
        judge.FretsChanged(6.6, Held(3)); // and stays stopped
        judge.Strum(6.8, Held());
        Assert.Equal(new (int, bool)?[] { (1, false), (5, true), null, (0, false) }, played);
    }

    private static FreestyleResult Play(IEnumerable<(double T, int Mask)> notes)
    {
        var run = new FreestyleRun(new Phrase { T = 0, Len = 16 }, 60, t => t * 2);
        foreach (var (t, mask) in notes)
        {
            run.Play(t, mask, false);
        }

        return run.Finish();
    }

    [Fact]
    public void A_real_solo_beats_mashing_and_a_few_good_notes()
    {
        var random = new Random(3);
        var solo = Play(Enumerable.Range(0, 64).Where(i => i % 8 != 7).Select(i => (i * 0.25 + (random.NextDouble() - 0.5) * 0.04, 1 << (i * 3 % 5))));
        var mash = Play(Enumerable.Range(0, 200).Select(i => (i * 0.0799, 1 << random.Next(5))));
        var oneNote = Play(Enumerable.Range(0, 64).Select(i => (i * 0.25, 1)));
        var few = Play(new[] { (0.0, 1), (0.5, 2), (1.0, 4) });
        Assert.True(solo.Rating > 0.95, $"{solo}");
        Assert.True(solo.Rating > mash.Rating + 0.1, $"{solo} {mash}");
        Assert.True(solo.Rating > oneNote.Rating + 0.2, $"{solo} {oneNote}");
        Assert.True(few.Rating < 0.45, $"{few}");
        Assert.InRange(solo.Bonus, 5000, 6000); // hitting all 60 charted notes would have paid 6,000
    }

    [Fact]
    public void A_solo_played_well_makes_up_for_the_Surge_in_it()
    {
        var surge = new[] { new Phrase { T = 1, Len = 1 }, new Phrase { T = 6, Len = 2 } };
        foreach (var plays in new[] { true, false })
        {
            var judge = Solo(surge);
            Run(judge, 0, 14, t => { if (plays && t is > 5 and < 13 && (int)Math.Round(t * 100) % 25 == 0) judge.Tap(t, (int)(t * 4) % 5); });
            Assert.Equal(plays ? 0.25f : 0, judge.SurgeMeter, 3);
        }
    }

    [Theory]
    [InlineData("Guitar Solo 1b", Instrument.Guitar, true)]
    [InlineData("Solo", Instrument.Guitar, true)]
    [InlineData("Drum Solo", Instrument.Guitar, false)]
    [InlineData("Drum Solo", Instrument.Drums, true)]
    [InlineData("Solo", Instrument.Drums, false)]
    [InlineData("Organ solo A", Instrument.Keys, true)]
    [InlineData("Chorus 1", Instrument.Guitar, false)]
    public void Sections_say_whose_solo_it_is(string name, Instrument instrument, bool solo) => Assert.Equal(solo, Freestyle.IsSoloFor(name, instrument));

    [Fact]
    public void Solo_sections_next_to_each_other_are_one_and_short_ones_dont_count()
    {
        var chart = new Chart { Sections = new() };
        foreach (var (t, name) in new[] { (0.0, "Intro"), (10.0, "Solo A"), (15.0, "Solo B"), (20.0, "Verse"), (30.0, "Solo C"), (31.0, "Outro") })
        {
            chart.Sections.Add(new Section { T = t, Name = name });
        }

        chart.Parts["guitar"] = new() { ["expert"] = Enumerable.Range(0, 80).Select(i => new Note { T = i * 0.5 }).ToList() };
        var solo = Assert.Single(Freestyle.SolosOf(chart, Instrument.Guitar, Difficulty.Expert));
        Assert.Equal((10, 10), (solo.T, solo.Len));
        Assert.Empty(Freestyle.SolosOf(chart, Instrument.Drums, Difficulty.Expert));
        Assert.Empty(Freestyle.SolosOf(chart, Instrument.Vocals, Difficulty.Expert));
    }

    [Fact]
    public void Every_fret_is_in_the_scale_and_higher_frets_sound_higher()
    {
        for (var root = 0; root < 12; root++)
        {
            foreach (var instrument in new[] { Instrument.Guitar, Instrument.Bass, Instrument.Keys })
            {
                var notes = Enumerable.Range(0, 5).Select(f => Freestyle.Pitch(1 << f, root, instrument, false)).ToList();
                Assert.Equal(notes.OrderBy(n => n), notes);
                Assert.All(notes.Append(Freestyle.Pitch(0, root, instrument, true)), n => Assert.Contains((n - root + 120) % 12, new[] { 0, 3, 5, 7, 10 }));
                Assert.Equal(notes[4], Freestyle.Pitch(0b10011, root, instrument, false)); // lower fingers may stay down
            }
        }
    }

    [Theory]
    [InlineData(new[] { 40, 43, 45, 47, 50, 52, 55 }, 4)] // E minor pentatonic
    [InlineData(new[] { 45, 48, 52, 57, 60, 64 }, 9)] // an A minor chord
    [InlineData(new[] { 43, 47, 50, 48, 52, 55, 50, 54, 57 }, 4)] // G, C and D: G major, so E minor's notes
    public void The_scale_is_found_from_the_sound(int[] midi, int root)
    {
        const int rate = 44100;
        var mono = new float[rate * midi.Length];
        for (var i = 0; i < mono.Length; i++)
        {
            var hz = 440 * Math.Pow(2, (midi[i / rate] - 69) / 12.0);
            for (var h = 1; h <= 5; h++)
            {
                mono[i] += (float)(Math.Sin(2 * Math.PI * hz * h * i / rate) / h / h * 0.3);
            }
        }

        Assert.Equal(root, ScaleFinder.Root(ScaleFinder.Chroma(mono, rate)));
        Assert.Null(ScaleFinder.Root(ScaleFinder.Chroma(new float[rate], rate)));
    }

    [Fact]
    public void Freestyle_runs_keep_their_own_bests()
    {
        var mods = RunMods.None with { FreeSolos = true };
        Assert.Equal("#freestyle", mods.Key);
        Assert.False(mods.For(Instrument.Vocals).Any);
    }

    [Fact]
    public void Lead_notes_are_in_tune_and_never_clip()
    {
        foreach (var midi in new[] { 28, 40, 52, 64, 76, 88 })
        {
            foreach (var samples in new[] { Audio.LeadTones.String(midi, midi < 40, 1.5), Audio.LeadTones.Keys(midi, 1.5) })
            {
                Assert.InRange(samples.Max(Math.Abs), 0.5f, 0.81f);
                Assert.InRange(samples.Average(), -0.01, 0.01);
                Assert.Equal(0, samples[^1], 2);

                // The period the wave repeats at, to a fraction of a sample.
                const int rate = Audio.LeadTones.Rate;
                var hz = Audio.LeadTones.Hz(midi);
                double At(double lag)
                {
                    var (whole, part, sum) = ((int)lag, lag - (int)lag, 0.0);
                    for (var i = 8000; i < 16000; i++)
                    {
                        sum += samples[i] * (samples[i + whole] * (1 - part) + samples[i + whole + 1] * part);
                    }

                    return sum;
                }

                // Over a dozen periods, a small error in pitch adds up to one that shows (over more, the wave one period out fits too).
                const int periods = 12;
                var best = Enumerable.Range(-60, 121).MaxBy(c => At(periods * rate / (hz * Math.Pow(2, c / 1200.0))));
                Assert.InRange(best, -8, 8); // cents
            }
        }
    }
}
