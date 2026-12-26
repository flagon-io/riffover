using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

/// <summary>MODIFIERS: what they do to a part's notes, to judging, and to where the scores go.</summary>
public sealed class RunModsTests
{
    private static Note N(double t, int lane, double len = 0) => new() { T = t, Lane = lane, Len = len };

    /// <summary>Four minutes of runs, repeats, chords and long sustains, always playable.</summary>
    private static List<Note> Part(int first = 0)
    {
        var rng = new Random(7);
        var notes = new List<Note>();
        for (var i = 0; i < 1200; i++)
        {
            var t = 1 + i * 0.2;
            var size = rng.Next(6) == 0 ? 2 : 1;
            foreach (var lane in Enumerable.Range(first, 5 - first).OrderBy(_ => rng.Next()).Take(size))
            {
                notes.Add(N(t, lane, rng.Next(12) == 0 ? 0.15 : 0));
            }
        }

        return notes;
    }

    [Fact]
    public void Nothing_on_changes_nothing()
    {
        var part = Part();
        Assert.Same(part, RunMods.None.Apply(part, Instrument.Guitar, "k"));
        Assert.False(RunMods.None.Any);
        Assert.Equal("", RunMods.None.Key);
        Assert.Equal("", RunMods.None.Label);
        Assert.False(new RunMods().Any);
    }

    [Fact]
    public void The_chart_itself_is_never_touched()
    {
        var part = Part();
        var before = part.Select(n => (n.T, n.Lane, n.Hopo, n.Strum)).ToList();
        new RunMods { Order = NoteOrder.Shuffle, Strike = NoteStrike.Hopos }.Apply(part, Instrument.Guitar, "k");
        Assert.Equal(before, part.Select(n => (n.T, n.Lane, n.Hopo, n.Strum)));
    }

    [Fact]
    public void Mirror_swaps_sides_and_leaves_open_notes_and_the_kick()
    {
        var mirror = new RunMods { Order = NoteOrder.Mirror };
        var open = N(9, 0);
        open.Open = true;
        Assert.Equal(new[] { 4, 3, 2, 1, 0 }, mirror.Apply(Enumerable.Range(0, 5).Select(l => N(l, l)).ToList(), Instrument.Guitar, "k").Select(n => n.Lane));
        Assert.Equal(0, mirror.Apply(new[] { open }, Instrument.Guitar, "k")[0].Lane);
        Assert.Equal(new[] { 0, 4, 3, 2, 1 }, mirror.Apply(Enumerable.Range(0, 5).Select(l => N(l, l)).ToList(), Instrument.Drums, "k").Select(n => n.Lane));
    }

    [Fact]
    public void A_mirrored_drum_part_has_no_cymbal_on_red()
    {
        var crash = N(1, 4);
        crash.Cymbal = true;
        var played = new RunMods { Order = NoteOrder.Mirror }.Apply(new[] { crash }, Instrument.Drums, "k")[0];
        Assert.Equal((1, false), (played.Lane, played.Cymbal));
    }

    [Theory]
    [InlineData(Instrument.Guitar, 0)]
    [InlineData(Instrument.Drums, 1)]
    public void Shuffle_is_as_playable_as_the_chart_and_the_same_every_time(Instrument instrument, int first)
    {
        var part = Part(first);
        var mods = new RunMods { Order = NoteOrder.Shuffle };
        var played = mods.Apply(part, instrument, "band|song|200");
        Assert.Equal(played.Select(n => n.Lane), mods.Apply(part, instrument, "band|song|200").Select(n => n.Lane));
        Assert.NotEqual(played.Select(n => n.Lane), mods.Apply(part, instrument, "band|other|200").Select(n => n.Lane));
        Assert.Equal(part.Select(n => n.T).Order(), played.Select(n => n.T).Order());

        static List<string> Chords(IEnumerable<Note> notes) => notes.GroupBy(n => n.T).OrderBy(g => g.Key).Select(g => string.Join("", g.Select(n => n.Lane).Order())).ToList();
        var (was, now) = (Chords(part), Chords(played));
        Assert.All(played, n => Assert.InRange(n.Lane, first, 4));
        for (var i = 0; i < was.Count; i++)
        {
            Assert.Equal(was[i].Length, now[i].Length);
            Assert.Equal(now[i].Length, now[i].Distinct().Count());
            if (i > 0 && was[i] == was[i - 1])
            {
                Assert.Equal(now[i - 1], now[i]); // a repeated chord stays repeated
            }
        }

        Assert.All(Enumerable.Range(first, 5 - first), l => Assert.InRange(played.Count(n => n.Lane == l), played.Count / 10, played.Count)); // spread over every lane
    }

    [Fact]
    public void Shuffle_never_lands_on_a_lane_still_held()
    {
        // An extended sustain: one fret held while others are played.
        var notes = new List<Note>();
        for (var bar = 0; bar < 60; bar++)
        {
            notes.Add(N(bar * 2, bar % 5, 1.5));
            notes.AddRange(Enumerable.Range(1, 5).Select(k => N(bar * 2 + k * 0.25, (bar + 1 + k % 4) % 5)));
        }

        var played = new RunMods { Order = NoteOrder.Shuffle }.Apply(notes, Instrument.Guitar, "k");
        Assert.DoesNotContain(played, a => played.Any(b => a != b && a.Lane == b.Lane && b.T > a.T + 0.01 && b.T < a.T + a.Len - 0.01));
    }

    [Fact]
    public void All_strums_and_all_hammer_ons_change_how_the_judge_wants_them()
    {
        var part = new[] { N(1, 0), N(1.5, 1), N(2, 2) };
        Judge Load(NoteStrike strike)
        {
            var j = new Judge();
            j.Load(new RunMods { Strike = strike }.Apply(part, Instrument.Guitar, "k"), 0, _ => 0.5, hopoThreshold: 0.33);
            return j;
        }

        Assert.All(Load(NoteStrike.Strums).Notes, n => Assert.False(n.Hopo));
        Assert.All(Load(NoteStrike.Hopos).Notes, n => Assert.True(n.Hopo));
        Assert.Same(part, new RunMods { Strike = NoteStrike.Hopos }.Apply(part, Instrument.Drums, "k")); // drums have no hammer-ons
    }

    /// <summary>At double speed a note 0.1 s late by the clock is 0.2 s late in the song.</summary>
    [Fact]
    public void A_faster_song_leaves_as_much_time_as_ever()
    {
        foreach (var speed in new[] { 0.5, 1.0, 2.0 })
        {
            foreach (var (late, hit) in new[] { (0.05, true), (0.3, false) })
            {
                var j = new Judge();
                j.SetLeniency(Leniency.Standard, speed: speed);
                j.Load(new[] { N(5, 0) }, 0);
                j.Strum(5 + late * speed, new[] { true, false, false, false, false });
                Assert.Equal(hit ? 1 : 0, j.Hits);
            }
        }
    }

    [Fact]
    public void Every_combination_keeps_its_own_bests()
    {
        var keys = (from s in RunMods.Speeds from o in Enum.GetValues<NoteOrder>() from k in Enum.GetValues<NoteStrike>() from v in new[] { false, true }
            select new RunMods { Speed = s, Order = o, Strike = k, Vanish = v }.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal("#speed120+mirror+vanish", new RunMods { Speed = 120, Order = NoteOrder.Mirror, Vanish = true }.Key);
        Assert.Equal("#speed120", new RunMods { Speed = 120, Order = NoteOrder.Mirror, Vanish = true }.For(Instrument.Vocals).Key);
    }

    [Fact]
    public void A_modified_run_is_saved_here_and_never_uploaded()
    {
        var lobby = new Lobby();
        var run = new RunRules();
        run.Begin(modified: true);
        Assert.False(run.Uploads(lobby, lobby.AccountSeat));
        Assert.True(run.SavesBest(lobby, lobby.AccountSeat, finished: true));
        run.Begin();
        Assert.True(run.Uploads(lobby, lobby.AccountSeat));
    }

    [Fact]
    public void Speed_steps_through_the_list_and_stops_at_the_ends()
    {
        Assert.Equal(105, RunMods.None.StepSpeed(1).Speed);
        Assert.Equal(95, RunMods.None.StepSpeed(-1).Speed);
        Assert.Equal(200, new RunMods { Speed = 200 }.StepSpeed(1).Speed);
        Assert.Equal(50, new RunMods { Speed = 50 }.StepSpeed(-1).Speed);
    }
}
