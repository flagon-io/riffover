using System;
using Riffover.Charts;

namespace Riffover.Bridge;

public enum PlaybackState
{
    Unknown,
    Stopped,
    Paused,
    Playing,
}

/// <summary>
/// A point-in-time read of what the music app that's driving the game is doing.
/// Immutable so it can be handed from the polling thread to the main thread safely.
/// </summary>
/// <param name="TimelineOk">
/// False when the app doesn't report a usable song position (no length, or a position that
/// never moves). Many browser players do this. Such a session can't be learned or played.
/// </param>
public sealed record MediaSnapshot(
    string AppId,
    string Title,
    string Artist,
    string Album,
    PlaybackState State,
    double PositionSec,
    double DurationSec,
    DateTimeOffset PositionUpdatedAt,
    bool CanSeek,
    bool TimelineOk = true)
{
    public static readonly MediaSnapshot None = new(
        "", "", "", "", PlaybackState.Unknown, 0, 0, DateTimeOffset.MinValue, false);

    public bool HasTrack => !string.IsNullOrWhiteSpace(Title);

    /// <summary>The app's name for display, as Windows shows it (see <see cref="PlayerApps"/>).</summary>
    public string AppName => PlayerApps.DisplayName(AppId);

    /// <summary>
    /// Identity of the song, independent of which app plays it (see <see cref="TrackKeys"/>).
    /// The game resolves it against the library, so small duration differences between apps
    /// still find the same chart.
    /// </summary>
    public string TrackKey => HasTrack ? TrackKeys.Make(Artist, Title, DurationSec) : "";

    /// <summary>
    /// Apps only publish a position when something changes (play, pause, seek, and
    /// occasionally while playing), stamped with PositionUpdatedAt. Extrapolate from it.
    /// </summary>
    public double EstimatePosition(DateTimeOffset now)
    {
        if (State != PlaybackState.Playing || PositionUpdatedAt == DateTimeOffset.MinValue)
        {
            return PositionSec;
        }

        var elapsed = (now - PositionUpdatedAt).TotalSeconds;
        var estimate = PositionSec + Math.Max(0, elapsed);
        return DurationSec > 0 ? Math.Min(estimate, DurationSec) : estimate;
    }
}
