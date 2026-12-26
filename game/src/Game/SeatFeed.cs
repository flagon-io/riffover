using System;
using System.Collections.Generic;

namespace Riffover.Game;

/// <summary>
/// A seat's state at one moment, as the PC that judges it shares it: the part, ready, the numbers
/// the HUD shows, and how each note on its highway went. <see cref="Seq"/> only goes up, so an
/// older snapshot arriving late is ignored. <see cref="Held"/> is the frets (lanes) held down, one bit per lane, so other PCs
/// see the player's hands.
/// </summary>
public sealed record SeatSnapshot(int Seat, long Seq, Part Part, bool Ready, int Score, int Streak, int Multiplier, float Health, float SurgeMeter,
    bool SurgeActive, int AccuracyPct, bool Out, int Hits, int Misses, IReadOnlyList<NoteMark> Marks, int Held = 0, int MaxStreak = 0, int Perfects = 0) : ISeatState
{
    /// <summary>A seat nothing has been heard from yet: its part, no score.</summary>
    public static SeatSnapshot Empty(int seat, Part part) =>
        new(seat, -1, part, false, 0, 0, 1, Riffover.Game.Health.Start, 0, false, 0, false, 0, 0, Array.Empty<NoteMark>());

    int ISeatState.Index => Seat;

    public NoteMark Mark(int index) => index >= 0 && index < Marks.Count ? Marks[index] : NoteMark.Pending;
}

/// <summary>
/// Where seats played on other PCs come from, and where this PC's go. Each PC judges its own players
/// and shares their state; nobody judges anyone else's inputs. A network layer implements this; the
/// game publishes its local seats' snapshots and reads remote seats' latest ones each frame, and
/// neither call may wait on the network: local play never waits on anything remote. With no remote
/// seats in the lobby, the game doesn't touch the feed at all.
/// </summary>
public interface ISeatFeed
{
    /// <summary>Shares a local seat's state. Returns at once (an implementation queues it and sends it in the background).</summary>
    void Publish(SeatSnapshot snapshot);

    /// <summary>The newest state heard for a seat played elsewhere; false when nothing has arrived. Never waits.</summary>
    bool TryLatest(int seat, out SeatSnapshot snapshot);
}

/// <summary>
/// A feed in memory: the newest snapshot per seat. One instance shared by two lobbies stands in for
/// two PCs in tests; offline, the game holds one that nothing publishes to.
/// </summary>
public sealed class InMemorySeatFeed : ISeatFeed
{
    private readonly Dictionary<int, SeatSnapshot> _latest = new();

    public void Publish(SeatSnapshot snapshot)
    {
        if (!_latest.TryGetValue(snapshot.Seat, out var had) || snapshot.Seq > had.Seq)
        {
            _latest[snapshot.Seat] = snapshot;
        }
    }

    public bool TryLatest(int seat, out SeatSnapshot snapshot) => _latest.TryGetValue(seat, out snapshot!);

    /// <summary>Forgets a seat (its player left).</summary>
    public void Forget(int seat) => _latest.Remove(seat);
}
