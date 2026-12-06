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
    /// what you hear for a whole song (the count-in starts the audio on the next mix, a few ms to a frame off the
    /// highway), so gems crossed the line just off the beat even when the judge called hits on time. Here every frame
    /// corrects a slice of the error, smoothing the reading jitter while settling within half a second.
    /// </summary>
    public const double PreciseDeadbandSec = 0.0005;

    /// <summary>Share of the error corrected per precise reading (per frame).</summary>
    public const double PreciseSlewFactor = 0.08;

    /// <summary>The readings come from the game's own audio player (see <see cref="PreciseDeadbandSec"/>).</summary>
    public bool Precise { get; set; }

    private int _bigDriftReadings;

    private double _anchorPos;
    private double _anchorLocal;
    private DateTimeOffset _lastStamp = DateTimeOffset.MinValue;

    public bool Running { get; private set; }

    /// <summary>Most recent correction applied, for the debug HUD.</summary>
    public double LastDriftSec { get; private set; }

    public double PositionAt(double localNow) => Running ? _anchorPos + (localNow - _anchorLocal) : _anchorPos;

    public void Set(double position, double localNow, bool running)
    {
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
        var deadband = Precise ? PreciseDeadbandSec : DeadbandSec;
        if (Math.Abs(drift) > deadband)
        {
            _anchorPos += (drift - Math.Sign(drift) * deadband) * (Precise ? PreciseSlewFactor : SlewFactor);
        }
    }
}
