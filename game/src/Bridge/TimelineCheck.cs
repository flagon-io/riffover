using System;

namespace Riffover.Bridge;

/// <summary>
/// Decides whether a media session reports a song position the game can follow. Desktop
/// players do; many browser players report no length, or a position that never moves.
///
/// Signs of an unusable timeline, for the current track:
/// - no length (or an invalid update stamp) for longer than a brief track-change gap;
/// - after playback starts, the position stamp isn't refreshed (so extrapolating from it
///   would include the time spent paused);
/// - while playing, the stamp is refreshed but the position barely moves (twice in a row);
/// - extrapolating from the stamp runs well past the end of the song.
///
/// A frozen verdict is cleared by a later stamp that advances normally. Everything resets
/// when the track (or app) changes.
/// </summary>
public sealed class TimelineCheck
{
    private static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan StaleAfterPlay = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan MinStampGap = TimeSpan.FromSeconds(2);

    private string _track = "";
    private PlaybackState _lastState = PlaybackState.Unknown;
    private DateTimeOffset _playingSince = DateTimeOffset.MinValue;
    private bool _sawPlayStart;
    private DateTimeOffset _missingSince = DateTimeOffset.MinValue;
    private DateTimeOffset _refStamp = DateTimeOffset.MinValue;
    private double _refPos;
    private int _frozenStrikes;
    private bool _frozen;

    /// <summary>Feeds one poll. Returns true while the timeline looks usable.</summary>
    public bool Update(string track, PlaybackState state, double position, double duration, DateTimeOffset stamp, DateTimeOffset now)
    {
        if (track != _track)
        {
            _track = track;
            _playingSince = DateTimeOffset.MinValue;
            _sawPlayStart = false;
            _missingSince = DateTimeOffset.MinValue;
            _refStamp = DateTimeOffset.MinValue;
            _frozenStrikes = 0;
            _frozen = false;
        }

        var playing = state == PlaybackState.Playing;
        if (playing && _lastState != PlaybackState.Playing)
        {
            _playingSince = now;
            _sawPlayStart = _lastState is PlaybackState.Paused or PlaybackState.Stopped;
        }

        _lastState = state;

        // No length, or a stamp that isn't a real time: allow a moment for a track change.
        var validStamp = stamp.Year >= 2000;
        if (duration <= 1 || (playing && !validStamp))
        {
            if (_missingSince == DateTimeOffset.MinValue)
            {
                _missingSince = now;
            }

            return now - _missingSince < GracePeriod;
        }

        _missingSince = DateTimeOffset.MinValue;

        if (!playing)
        {
            _refStamp = DateTimeOffset.MinValue;
            return !_frozen;
        }

        // Playback started but the stamp still predates it.
        if (_sawPlayStart && now - _playingSince > StaleAfterPlay && stamp < _playingSince - TimeSpan.FromSeconds(1))
        {
            return false;
        }

        // Restamped, but the position didn't keep up with the clock.
        if (_refStamp == DateTimeOffset.MinValue)
        {
            _refStamp = stamp;
            _refPos = position;
        }
        else if (stamp - _refStamp >= MinStampGap)
        {
            var wall = (stamp - _refStamp).TotalSeconds;
            var advanced = position - _refPos;
            if (advanced < -1)
            {
                _frozenStrikes = 0; // a seek back (or a restart), not a freeze
            }
            else if (advanced < wall * 0.25)
            {
                _frozen |= ++_frozenStrikes >= 2;
            }
            else
            {
                _frozenStrikes = 0;
                _frozen = false;
            }

            _refStamp = stamp;
            _refPos = position;
        }

        if (_frozen)
        {
            return false;
        }

        // The stamp is so old that extrapolating runs far past the end of the song.
        var estimate = position + Math.Max(0, (now - stamp).TotalSeconds);
        return estimate <= duration + 10;
    }
}
