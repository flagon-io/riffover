using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class WarmupPaceTests
{
    [Fact]
    public void Settles_once_the_queue_is_done_and_stays_quiet()
    {
        var pace = new WarmupPace();
        pace.Wait(100, workersFree: false, 0.016);
        pace.Wait(100, workersFree: true, 0.016);
        pace.Wait(140, workersFree: true, 0.016); // more turned up: count again
        for (var i = 0; i < WarmupPace.QuietFrames - 1; i++)
        {
            pace.Wait(140, workersFree: true, 0.016);
        }

        Assert.False(pace.Settled);
        pace.Wait(140, workersFree: true, 0.016);
        Assert.True(pace.Settled);
        Assert.False(pace.TimedOut);
    }

    [Fact]
    public void Never_waits_forever()
    {
        var pace = new WarmupPace();
        for (var t = 0.0; t < WarmupPace.LongestWaitSec + 1; t += 0.5)
        {
            pace.Wait(100, workersFree: false, 0.5);
        }

        Assert.True(pace.Settled);
        Assert.True(pace.TimedOut);
    }

    [Fact]
    public void Brings_in_more_while_frames_are_quick_and_less_after_a_slow_one()
    {
        var pace = new WarmupPace();
        pace.Revealed(0.016);
        pace.Revealed(0.016);
        pace.Revealed(0.016);
        Assert.Equal(8, pace.Step);
        pace.Revealed(0.1);
        Assert.Equal(8, pace.Step);
        pace.Revealed(0.8);
        Assert.Equal(2, pace.Step);
        pace.Revealed(0.8);
        pace.Revealed(0.8);
        Assert.Equal(1, pace.Step);
    }
}
