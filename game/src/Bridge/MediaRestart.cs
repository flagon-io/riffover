using System;
using System.Threading.Tasks;

namespace Riffover.Bridge;

/// <summary>
/// Back to 0:00 of the current track with only the controls every media API has: seek when the app allows it, otherwise
/// Previous (most apps restart the song a few seconds in; some go back a track, so Next recovers). The same steps as
/// <c>WindowsMediaBridge.RestartAsync</c>, for the bridges on macOS and Linux.
/// </summary>
public static class MediaRestart
{
    private const double AtTopSec = 3;
    private const int PollMs = 50;

    public static async Task<bool> RunAsync(Func<MediaSnapshot> current, Func<double, Task<bool>> seek, Func<Task<bool>> previous, Func<Task<bool>> next)
    {
        var before = current();
        if (!before.HasTrack)
        {
            return false;
        }

        bool SameTrack(MediaSnapshot s) => s.HasTrack && s.AppId == before.AppId && s.Title == before.Title && s.Artist == before.Artist;
        bool AtTop(MediaSnapshot s) => s.EstimatePosition(DateTimeOffset.UtcNow) <= AtTopSec;

        async Task<bool> WaitFor(Func<MediaSnapshot, bool> condition, int timeoutMs)
        {
            var until = Environment.TickCount64 + timeoutMs;
            while (Environment.TickCount64 < until)
            {
                if (condition(current()))
                {
                    return true;
                }

                await Task.Delay(PollMs);
            }

            return condition(current());
        }

        // Many apps accept a seek and ignore it, so check it landed.
        if (before.CanSeek && await seek(0) && await WaitFor(s => SameTrack(s) && AtTop(s), 1000))
        {
            return true;
        }

        if (!await previous())
        {
            return false;
        }

        await WaitFor(s => !SameTrack(s) || AtTop(s), 1500);
        await Task.Delay(500);
        if (SameTrack(current()))
        {
            return AtTop(current());
        }

        return await next() && await WaitFor(s => SameTrack(s) && AtTop(s), 2500);
    }
}
