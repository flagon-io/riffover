using Riffover.Charts;
using Riffover.Game;
using Riffover.Online;

namespace Riffover.Tests;

public class GhostRunTests
{
    private static Replay Human => FixtureCases.All().First(c => c.Name == "guitar-expert-human").Replay;

    [Fact]
    public void Its_score_climbs_to_the_runs_own()
    {
        foreach (var c in FixtureCases.All())
        {
            var result = ReplayRunner.Run(c.Replay);
            var ghost = GhostRun.From(c.Replay, "YOUR BEST");
            Assert.Equal(result.Score, ghost.Final);
            Assert.Equal(result.Score, ghost.At(1e6));
            Assert.Equal(0, ghost.At(-10));
            var before = 0;
            for (var t = 0.0; t < c.Replay.EndedAt / 1e6; t += 0.25)
            {
                Assert.True(ghost.At(t) >= before, $"{c.Name} lost points at {t}");
                before = ghost.At(t);
            }
        }
    }

    [Fact]
    public void The_score_changes_at_the_moment_it_changed()
    {
        var ghost = new GhostRun("A", new[] { (1.0, 50), (2.0, 100), (2.0, 150), (3.0, 200) });
        Assert.Equal(0, ghost.At(0.99));
        Assert.Equal(50, ghost.At(1.0));
        Assert.Equal(150, ghost.At(2.0));
        Assert.Equal(150, ghost.At(2.9));
        Assert.Equal(200, ghost.At(3.0));
        Assert.Equal(0, new GhostRun("A", Array.Empty<(double, int)>()).At(5));
    }

    /// <summary>Watching drives a judge frame by frame, at whatever rate the PC draws: the run must come out as it was played.</summary>
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void Watched_at_any_frame_rate_every_note_goes_as_it_did(int fps)
    {
        var replay = Human;
        var expected = ReplayRunner.Run(replay);
        var chart = replay.Chart.ToChart();
        var judge = new Judge();
        judge.SetLeniency(replay.Leniency, Difficulty.Expert);
        judge.Load(chart.Parts[replay.Chart.Instrument][replay.Chart.Difficulty], replay.PlayableFrom / 1e6, chart.BeatLengthAt, hopos: true,
            chart.HopoThreshold, chart.Surge![replay.Chart.Instrument][replay.Chart.Difficulty]);
        var held = new bool[5];
        var next = 0;
        for (var t = 0.0; t < replay.EndedAt / 1e6 + 1; t += 1.0 / fps)
        {
            for (; next < replay.Events.Count && replay.Events[next].T / 1e6 <= t; next++)
            {
                ReplayRunner.Apply(judge, replay.Events[next], held);
            }

            judge.Update(t, 1.0 / fps, held);
        }

        Assert.Equal(expected.Hits, judge.Hits);
        Assert.Equal(expected.Misses, judge.Misses);
        Assert.Equal(expected.Overstrums, judge.Overstrums);
        Assert.Equal(expected.MaxStreak, judge.MaxStreak);
        Assert.InRange(judge.Score, expected.Score * 0.99, expected.Score * 1.01); // sustains pay per frame
    }

    [Fact]
    public void A_friends_run_arrives_as_steps_and_anything_else_is_no_ghost()
    {
        var ghost = FriendsClient.ParseGhost("""{"player":{"username":"bob","display_name":"Bob"},"score":300,"steps":[[1000,50],[2500,300]]}""")!;
        Assert.Equal("Bob", ghost.Name);
        Assert.Equal(50, ghost.At(2.4));
        Assert.Equal(300, ghost.Final);
        foreach (var bad in new[] { "", "[]", "{}", """{"player":{"username":"bob"},"steps":[]}""", """{"player":{"username":"bob"},"steps":[[1]]}""", """{"player":3,"steps":"no"}""" })
        {
            Assert.Null(FriendsClient.ParseGhost(bad));
        }
    }

    [Fact]
    public void The_best_run_is_kept_per_part_and_a_damaged_file_is_as_good_as_none()
    {
        var dir = Path.Combine(Path.GetTempPath(), "riffover-best-" + Guid.NewGuid().ToString("N"));
        try
        {
            var best = new BestReplays(dir);
            var part = new Part(Instrument.Guitar, Difficulty.Expert);
            Assert.False(best.Has("a|b|1", part));
            Assert.Null(best.Load("a|b|1", part));
            var replay = Human;
            best.Save("a|b|1", part, replay);
            best.Save("a|b|1", part, replay); // a better one replaces it
            Assert.True(best.Has("a|b|1", part));
            Assert.False(best.Has("a|b|1", part with { Difficulty = Difficulty.Hard }));
            Assert.Equal(replay.Events, best.Load("a|b|1", part)!.Events);
            var file = Assert.Single(Directory.GetFiles(dir));
            File.WriteAllText(file, "{ \"id\": 3");
            Assert.Null(best.Load("a|b|1", part));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
