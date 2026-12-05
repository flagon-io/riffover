using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Tests;

/// <summary>How the judge plays what community charts mark: lanes, drum fills, solos and big rock endings.</summary>
public class JudgeLaneTests
{
    private static readonly bool[] None = new bool[5];

    private static Judge Drums(IEnumerable<Note> notes)
    {
        var judge = new Judge();
        judge.Load(notes, playableFrom: 0, _ => 0.5, hopos: false);
        return judge;
    }

    [Fact]
    public void A_roll_lane_takes_late_hits_that_would_otherwise_miss()
    {
        var notes = Enumerable.Range(0, 8).Select(i => new Note { T = 1 + i * 0.4, Lane = 1 }).ToList();
        var lane = new LaneMarker { T = 1, Len = 3.2, Kind = LaneKind.Single };

        foreach (var withLane in new[] { true, false })
        {
            var judge = Drums(notes.Select(n => n.Clone()));
            if (withLane)
            {
                judge.UseLanes(new[] { lane }, trillsAsTaps: false);
            }

            // Every hit 0.18 s behind: too late for the hit window, not for a lane.
            foreach (var i in Enumerable.Range(0, 8))
            {
                var t = 1.18 + i * 0.4;
                judge.Update(t, 0.01, None);
                judge.Tap(t, 1);
            }

            judge.Update(3, 0.01, None);
            Assert.Equal(withLane ? 8 : 0, judge.Hits);
            Assert.Equal(withLane ? 0 : 8, judge.Misses);
        }
    }

    [Fact]
    public void A_trill_is_played_by_fretting_alone()
    {
        var notes = Enumerable.Range(0, 8).Select(i => new Note { T = 1 + i * 0.12, Lane = i % 2 == 0 ? 1 : 2 }).ToList();
        var judge = new Judge();
        judge.Load(notes, playableFrom: 0, _ => 0.5, hopos: true, hopoThreshold: 0);
        judge.UseLanes(new[] { new LaneMarker { T = 1, Len = 1, Kind = LaneKind.Double } }, trillsAsTaps: true);
        foreach (var n in judge.Notes.ToList())
        {
            var held = new bool[5];
            held[n.Lane] = true;
            judge.Update(n.T, 0.01, held);
            judge.FretsChanged(n.T, held); // no strum
        }

        Assert.Equal(8, judge.Hits);
    }

    [Fact]
    public void Hitting_a_fills_last_note_with_surge_ready_turns_it_on()
    {
        var notes = new[] { 1.0, 1.25, 1.5, 1.75, 2.0, 3.0 }.Select(t => new Note { T = t, Lane = 1 }).ToList();
        var judge = Drums(notes);
        judge.UseFills(new[] { new Phrase { T = 1, Len = 1 } }); // its end is included: the note at 2.0
        Assert.Equal(new[] { 2.0 }, judge.Notes.Where(n => n.Activation).Select(n => n.T));

        judge.DebugSetSurge(0.5f, active: false);
        foreach (var t in new[] { 1.0, 1.25, 1.5, 1.75 })
        {
            judge.Tap(t, 1);
            Assert.False(judge.SurgeActive);
        }

        judge.Tap(2.0, 1);
        Assert.True(judge.SurgeActive);
    }

    [Fact]
    public void Missing_a_fills_last_note_with_surge_ready_costs_nothing()
    {
        var notes = new[] { 1.0, 2.0, 3.0 }.Select(t => new Note { T = t, Lane = 1 }).ToList();
        var judge = Drums(notes);
        judge.UseFills(new[] { new Phrase { T = 1.5, Len = 0.5 } });
        judge.DebugSetSurge(0.5f, active: false);
        judge.Tap(1.0, 1);
        judge.Update(2.5, 0.01, None);
        Assert.Equal(1, judge.Streak);
        Assert.Equal(0, judge.Misses);
        Assert.False(judge.SurgeActive);

        // Without Surge ready it's an ordinary note.
        var plain = Drums(notes.Select(n => n.Clone()));
        plain.UseFills(new[] { new Phrase { T = 1.5, Len = 0.5 } });
        plain.Tap(1.0, 1);
        plain.Update(2.5, 0.01, None);
        Assert.Equal(0, plain.Streak);
        Assert.Equal(1, plain.Misses);
    }

    [Fact]
    public void A_solo_pays_a_bonus_when_it_ends()
    {
        var notes = Enumerable.Range(0, 10).Select(i => new Note { T = 1 + i * 0.5, Lane = 1 }).ToList();
        var results = new List<(int Hit, int Total, int Bonus)>();
        var judge = Drums(notes);
        judge.UseSolos(new[] { new Phrase { T = 2, Len = 2.5 } }); // notes at 2.0 .. 4.0: five
        judge.SoloEnded += (h, t, b) => results.Add((h, t, b));
        foreach (var n in judge.Notes.ToList())
        {
            judge.Update(n.T, 0.01, None);
            if (n.T == 3.0)
            {
                Assert.Equal((2, 5), judge.ActiveSolo);
                continue; // miss one in the solo
            }

            judge.Tap(n.T, 1);
        }

        judge.Update(9, 0.01, None);
        Assert.Equal(new[] { (4, 5, 4 * 50) }, results);
        Assert.Null(judge.ActiveSolo);
    }

    [Fact]
    public void A_big_rock_ending_pays_out_only_if_the_last_note_is_hit()
    {
        foreach (var hitLast in new[] { true, false })
        {
            var notes = new[] { 1.0, 2.0, 2.5, 3.0, 4.0 }.Select(t => new Note { T = t, Lane = 1 }).ToList();
            var judge = Drums(notes);
            judge.UseBigRockEnding(new Phrase { T = 1.5, Len = 2 }); // 1.5 .. 3.5, then the note at 4.0
            Assert.Equal(2, judge.Playable);
            var settled = new List<(bool, int)>();
            judge.EndingSettled += (paid, points) => settled.Add((paid, points));

            judge.Tap(1.0, 1);
            for (var t = 1.6; t < 3.4; t += 0.1)
            {
                judge.Update(t, 0.01, None);
                judge.Tap(t, 2); // freestyle
            }

            Assert.True(judge.EndingPoints > 0);
            var before = judge.Score;
            var points = judge.EndingPoints;
            if (hitLast)
            {
                judge.Tap(4.0, 1);
            }

            judge.Update(5, 0.01, None);
            Assert.Equal(new[] { (hitLast, points) }, settled);
            Assert.Equal(hitLast ? before + points + 50 * judge.Multiplier : before, judge.Score);
            Assert.Equal(0, judge.Misses - (hitLast ? 0 : 1));
        }
    }
}
