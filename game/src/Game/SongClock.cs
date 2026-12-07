using System;
using Riffover.Bridge;

namespace Riffover.Game;

/// <summary>
/// Smooth song position for gameplay.
///
/// SMTC only tells us "position P as of wall time W", and only refreshes occasionally. We run
/// our own monotonic clock between updates and nudge it toward each fresh reading, snapping only
/// on big jumps (seeks, track changes). The game can also drive it directly, e.g. during the
/// count-in pre-roll, when the music app is paused but the highway should already be scrolling.
///
/// All "local" times are monotonic seconds (Time.GetTicksUsec() / 1e6).
/// </summary>
public sealed class SongClock
{
    /// <summary>Drift beyond this (seen twice in a row) is treated as a seek: jump instead of slewing.</summary>
    public const double SnapThresholdSec = 0.3;

    /// <summary>
    /// Fraction of the observed drift corrected per fresh reading. Small: once audio is rolling our
    /// monotonic clock is accurate, and SMTC readings are jittery. Chasing them makes the notes
    /// wobble against the music, which feels like the timing window is tiny.
    /// </summary>
    public const double SlewFactor = 0.12;

    /// <summary>Drift smaller than this is reading jitter: ignored.</summary>
    public const double DeadbandSec = 0.03;

    /// <summary>
    /// Precise readings (the game's own player, read from the audio mix every frame): the clock locks onto them. The
    /// 30 ms deadband above is for a music app's jittery readings; on our own audio it left the clock up to 30 ms off
    /// what you hear for a whole song, so gems crossed the line just off the beat even when the judge called hits on
    /// time. Here the error halves every <see cref="PreciseHalfLifeSec"/> of real time, whatever the frame rate (like
    /// osu!'s interpolating clock): enough to filter the mix's few-ms reading jitter, quick enough to settle within a
    /// few tenths of a second. No deadband, and the clock never runs backwards.
    /// </summary>
    public const double PreciseHalfLifeSec = 0.1;

    /// <summary>Precise readings further off than this, twice in a row, are a seek: jump.</summary>
    public const double PreciseSnapSec = 0.05;

    /// <summary>The readings come from the game's own audio player (see <see cref="PreciseHalfLifeSec"/>).</summary>
    public bool Precise { get; set; }

    private double _lastReadingLocal = double.NaN;

    private int _bigDriftReadings;

    private double _anchorPos;
    private double _anchorLocal;
    private DateTimeOffset _lastStamp = DateTimeOffset.MinValue;

    public bool Running { get; private set; }

    /// <summary>
    /// Song seconds per real second: 1, or less when practice slows the song down. Set it with the clock stopped or just
    /// before <see cref="Set"/>: it doesn't re-anchor.
    /// </summary>
    public double Rate { get; set; } = 1;

    /// <summary>Most recent correction applied, for the debug HUD.</summary>
    public double LastDriftSec { get; private set; }

    public double PositionAt(double localNow) => Running ? _anchorPos + (localNow - _anchorLocal) * Rate : _anchorPos;

    public void Set(double position, double localNow, bool running)
    {
        _lastReadingLocal = double.NaN;
        _anchorPos = position;
        _anchorLocal = localNow;
        Running = running;
    }

    public void Reset()
    {
        Set(0, 0, false);
        _lastStamp = DateTimeOffset.MinValue;
        LastDriftSec = 0;
    }

    /// <summary>Feed a snapshot from the media bridge.</summary>
    public void Observe(MediaSnapshot snap, double localNow, DateTimeOffset wallNow)
    {
        if (snap.State != PlaybackState.Playing)
        {
            // Keep running through a blip: music apps report "paused" for a frame or two while
            // buffering. Freezing here and snapping on resume makes the whole highway jump. A real
            // pause is the game's call (it stops the clock when it brings up the pause menu).
            if (!Running)
            {
                _anchorPos = snap.PositionSec;
            }

            _lastStamp = snap.PositionUpdatedAt;
            return;
        }

        var target = snap.EstimatePosition(wallNow);

        if (!Running)
        {
            Godot.GD.Print($"[clock] started at {target:0.000}s");
            Set(target, localNow, running: true);
            _lastStamp = snap.PositionUpdatedAt;
            return;
        }

        // Between fresh readings our own clock is the better estimate; don't re-correct.
        if (snap.PositionUpdatedAt == _lastStamp)
        {
            return;
        }

        _lastStamp = snap.PositionUpdatedAt;
        var drift = target - PositionAt(localNow);
        LastDriftSec = drift;
        var dt = double.IsNaN(_lastReadingLocal) ? 0 : Math.Clamp(localNow - _lastReadingLocal, 0, 0.1);
        _lastReadingLocal = localNow;
        if (Precise)
        {
            if (Math.Abs(drift) > PreciseSnapSec)
            {
                if (++_bigDriftReadings >= 2)
                {
                    Godot.GD.Print($"[clock] snapped {drift:+0.000;-0.000}s to {target:0.000}s");
                    Set(target, localNow, running: true);
                    _bigDriftReadings = 0;
                }

                return;
            }

            _bigDriftReadings = 0;
            var correction = drift * (1 - Math.Pow(2, -dt / PreciseHalfLifeSec));
            _anchorPos += Math.Max(correction, -dt * Rate * 0.9); // slow down, never step back
            return;
        }

        if (Math.Abs(drift) > SnapThresholdSec)
        {
            // One wild reading is noise; two agreeing readings are a real seek.
            if (++_bigDriftReadings >= 2)
            {
                Godot.GD.Print($"[clock] snapped {drift:+0.000;-0.000}s to {target:0.000}s");
                Set(target, localNow, running: true);
                _bigDriftReadings = 0;
            }

            return;
        }

        _bigDriftReadings = 0;
        if (Math.Abs(drift) > DeadbandSec)
        {
            _anchorPos += (drift - Math.Sign(drift) * DeadbandSec) * SlewFactor;
        }
    }
}
