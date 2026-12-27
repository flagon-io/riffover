using System;

namespace Riffover.Game;

/// <summary>
/// The pace of getting the stage's shaders ready (Main.Warmup.cs): wait until the engine has worked through what it
/// queued, then bring the stage in, more kinds of piece a frame while frames are quick, one after a slow one. Pure C#, for
/// the tests.
/// </summary>
public sealed class WarmupPace
{
    /// <summary>Frames in a row with nothing new queued before the queue counts as done.</summary>
    public const int QuietFrames = 3;

    /// <summary>Waiting for the queue stops after this long whatever happens, so the game always starts.</summary>
    public const double LongestWaitSec = 60;

    /// <summary>At most this many new kinds of piece a frame: each may make the frame wait for a shader.</summary>
    public const int MostKinds = 2;

    private const double QuickFrameSec = 0.03, SlowFrameSec = 0.06;

    private int _quiet;
    private long _queued = -1;
    private double _waited;
    private bool _catchUp;

    /// <summary>The queue is done (or has had long enough): time to bring pieces in.</summary>
    public bool Settled { get; private set; }

    /// <summary>It took longer than <see cref="LongestWaitSec"/>.</summary>
    public bool TimedOut { get; private set; }

    /// <summary>How many new kinds of piece to bring in this frame.</summary>
    public int Step { get; private set; } = 1;

    /// <summary>One frame of waiting: how many compiles were ever queued, and whether the workers have got through them.</summary>
    public void Wait(long queued, bool workersFree, double dt)
    {
        _waited += dt;
        _quiet = workersFree && queued == _queued ? _quiet + 1 : 0;
        _queued = queued;
        TimedOut = _waited >= LongestWaitSec;
        Settled |= _quiet >= QuietFrames || TimedOut;
    }

    /// <summary>
    /// One frame of bringing pieces in, and how long the last one took. False: nothing this frame. After a slow one the
    /// engine's workers finish what they have first, so the next shader the drawing waits for doesn't queue behind them.
    /// </summary>
    public bool Reveal(double dt, bool workersFree)
    {
        _waited += dt;
        _catchUp = (_catchUp || dt > SlowFrameSec) && !workersFree && _waited < LongestWaitSec;
        Step = dt < QuickFrameSec ? Math.Min(Step * 2, MostKinds) : dt > SlowFrameSec ? 1 : Step;
        return !_catchUp;
    }
}
