using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Tests;

public class HealthTests
{
    /// <summary>Play n notes, hitting the given share of them, spread evenly.</summary>
    private static Health Play(Difficulty difficulty, double hitShare, int notes)
    {
        var h = new Health();
        h.Reset(difficulty);
        var credit = 0.0;
        for (var i = 0; i < notes && !h.Empty; i++)
        {
            credit += hitShare;
            if (credit >= 1)
            {
                credit -= 1;
                h.Hit(surge: false);
            }
            else
            {
                h.Miss();
            }
        }

        return h;
    }

    [Fact]
    public void A_clean_run_fills_the_meter() => Assert.Equal(1f, Play(Difficulty.Expert, 1, 50).Value);

    [Fact]
    public void Twenty_misses_in_a_row_from_the_start_fail_on_hard() => Assert.True(Play(Difficulty.Hard, 0, 20).Empty);

    [Theory]
    [InlineData(Difficulty.Easy)]
    [InlineData(Difficulty.Medium)]
    [InlineData(Difficulty.Hard)]
    [InlineData(Difficulty.Expert)]
    public void Seventy_percent_survives_a_long_song_and_forty_percent_does_not(Difficulty d)
    {
        Assert.False(Play(d, 0.7, 1000).Empty);
        Assert.True(Play(d, 0.4, 1000).Empty);
    }

    [Fact]
    public void Overstrums_hurt_less_than_misses()
    {
        var a = new Health();
        a.Reset(Difficulty.Hard);
        a.Overstrum();
        var b = new Health();
        b.Reset(Difficulty.Hard);
        b.Miss();
        Assert.True(a.Value > b.Value);
    }
}
