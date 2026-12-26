using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class SongGoalsTests
{
    private static readonly Part Lead = new(Instrument.Guitar, Difficulty.Hard);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(20, 15)]
    [InlineData(60, 25)]
    [InlineData(379, 125)]
    [InlineData(5000, 200)]
    public void The_streak_fits_the_song(int notes, int streak) => Assert.Equal(streak, SongGoals.StreakFor(notes));

    [Fact]
    public void The_streak_can_always_be_held()
    {
        Assert.All(Enumerable.Range(1, 1000), n => Assert.InRange(SongGoals.StreakFor(n), 1, n));
    }

    [Fact]
    public void A_full_combo_earns_everything()
    {
        Assert.Equal(4, SongGoals.Count(SongGoals.Of(100, 300, 300, true)));
        Assert.Equal(GoalSet.Finish, SongGoals.Of(89, 10, 300, false));
        Assert.Equal(GoalSet.Finish | GoalSet.Accuracy | GoalSet.Streak, SongGoals.Of(90, 100, 300, false));
    }

    [Fact]
    public void Goals_from_different_runs_add_up_and_stay()
    {
        var scores = new Scores();
        scores.Record("a", Lead, 5000, 70, 100, 1, goals: SongGoals.Of(70, 100, 300, false));
        scores.Record("a", Lead, 4000, 92, 30, 2, goals: SongGoals.Of(92, 30, 300, false)); // a lower score still earns its goal
        Assert.Equal(GoalSet.Finish | GoalSet.Accuracy | GoalSet.Streak, scores.Get("a", Lead.Instrument, Lead.Difficulty)!.Goals);
        scores.Record("a", Lead, 9000, 80, 30, 2, goals: SongGoals.Of(80, 30, 300, false)); // and a better one keeps them
        var best = scores.Get("a", Lead.Instrument, Lead.Difficulty)!;
        Assert.Equal((9000, 3), (best.Score, SongGoals.Count(best.Goals)));
    }
}
