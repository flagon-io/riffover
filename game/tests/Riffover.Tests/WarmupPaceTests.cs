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
    public void Brings_in_more_while_frames_are_quick_and_one_kind_after_a_slow_one()
    {
        var pace = new WarmupPace();
        for (var i = 0; i < 5; i++)
        {
            Assert.True(pace.Reveal(0.016, workersFree: false));
        }

        Assert.Equal(WarmupPace.MostKinds, pace.Step);
        pace.Reveal(0.04, workersFree: true); // neither quick nor slow
        Assert.Equal(WarmupPace.MostKinds, pace.Step);
        pace.Reveal(0.8, workersFree: true);
        Assert.Equal(1, pace.Step);
    }

    [Fact]
    public void After_a_slow_frame_the_workers_catch_up_first()
    {
        var pace = new WarmupPace();
        Assert.False(pace.Reveal(0.8, workersFree: false));
        Assert.False(pace.Reveal(0.016, workersFree: false)); // quick again, but they're still at it
        Assert.True(pace.Reveal(0.016, workersFree: true));
        Assert.True(pace.Reveal(0.016, workersFree: false));
    }

    [Fact]
    public void Catching_up_never_lasts_forever()
    {
        var pace = new WarmupPace();
        for (var t = 0.0; t < WarmupPace.LongestWaitSec; t += 0.5)
        {
            pace.Reveal(0.5, workersFree: false);
        }

        Assert.True(pace.Reveal(0.5, workersFree: false));
    }
}
