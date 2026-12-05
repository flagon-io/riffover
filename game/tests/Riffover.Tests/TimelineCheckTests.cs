using Riffover.Bridge;

namespace Riffover.Tests;

public class TimelineCheckTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Desktop_player_that_restamps_and_advances_stays_ok()
    {
        var c = new TimelineCheck();
        for (var i = 0; i <= 200; i++)
        {
            var now = T0.AddSeconds(i * 0.05);
            var stamp = T0.AddSeconds(Math.Floor(i * 0.05 / 3) * 3);
            Assert.True(c.Update("a", PlaybackState.Playing, (stamp - T0).TotalSeconds + 10, 200, stamp, now), $"poll {i}");
        }
    }

    [Fact]
    public void One_stamp_at_play_start_is_ok()
    {
        // Some apps stamp once when playback starts; extrapolating from it works.
        var c = new TimelineCheck();
        c.Update("a", PlaybackState.Paused, 10, 200, T0, T0);
        for (var i = 1; i <= 400; i++)
        {
            Assert.True(c.Update("a", PlaybackState.Playing, 10, 200, T0.AddSeconds(0.1), T0.AddSeconds(i * 0.05)), $"poll {i}");
        }
    }

    [Fact]
    public void No_length_is_ok_briefly_then_bad()
    {
        var c = new TimelineCheck();
        Assert.True(c.Update("a", PlaybackState.Playing, 0, 0, T0, T0));
        var ok = true;
        for (var i = 1; i <= 40; i++)
        {
            ok = c.Update("a", PlaybackState.Playing, 0, 0, T0, T0.AddSeconds(i * 0.05));
        }

        Assert.False(ok);
    }

    [Fact]
    public void Restamped_but_frozen_position_is_bad()
    {
        var c = new TimelineCheck();
        var ok = true;
        for (var i = 0; i <= 200; i++)
        {
            ok = c.Update("a", PlaybackState.Playing, 42, 200, T0.AddSeconds(Math.Floor(i * 0.05)), T0.AddSeconds(i * 0.05));
        }

        Assert.False(ok);
    }

    [Fact]
    public void Stamp_that_predates_play_start_is_bad()
    {
        var c = new TimelineCheck();
        c.Update("a", PlaybackState.Paused, 50, 200, T0.AddSeconds(-100), T0);
        var ok = true;
        for (var i = 1; i <= 100; i++)
        {
            ok = c.Update("a", PlaybackState.Playing, 50, 200, T0.AddSeconds(-100), T0.AddSeconds(i * 0.05));
        }

        Assert.False(ok);
    }

    [Fact]
    public void Restart_jumping_back_is_not_a_freeze()
    {
        var c = new TimelineCheck();
        Assert.True(c.Update("a", PlaybackState.Playing, 30, 200, T0, T0));
        Assert.True(c.Update("a", PlaybackState.Playing, 0, 200, T0.AddSeconds(3), T0.AddSeconds(3)));
        Assert.True(c.Update("a", PlaybackState.Playing, 3, 200, T0.AddSeconds(6), T0.AddSeconds(6)));
    }

    [Fact]
    public void Track_change_resets_the_verdict()
    {
        var c = new TimelineCheck();
        for (var i = 0; i <= 40; i++)
        {
            c.Update("a", PlaybackState.Playing, 0, 0, T0, T0.AddSeconds(i * 0.05));
        }

        Assert.True(c.Update("b", PlaybackState.Playing, 0, 180, T0.AddSeconds(3), T0.AddSeconds(3)));
    }
}
