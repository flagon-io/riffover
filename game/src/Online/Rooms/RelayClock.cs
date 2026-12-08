using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Online.Rooms;

/// <summary>
/// The room's shared clock: the relay's. From each ping's round trip it estimates the offset between this
/// PC's monotonic clock and the relay's, keeping the estimate from the shortest round trip of the last eight
/// (the one least bent by queueing). Times are milliseconds. No Godot here: unit tested.
/// </summary>
public sealed class RelayClock
{
    public const int Keep = 8;

    private readonly Queue<(double Rtt, double Offset)> _samples = new();

    /// <summary>Whether there's an estimate yet.</summary>
    public bool Synced => _samples.Count > 0;

    /// <summary>Samples so far, up to <see cref="Keep"/>.</summary>
    public int Samples => _samples.Count;

    /// <summary>Relay time minus local time, from the best sample.</summary>
    public double OffsetMs => Best.Offset;

    /// <summary>The best sample's round trip: how far off the offset can be at most is half this.</summary>
    public double RoundTripMs => Best.Rtt;

    private (double Rtt, double Offset) Best => _samples.Count == 0 ? (0, 0) : _samples.MinBy(s => s.Rtt);

    /// <summary>A pong: the local time the ping was sent, the relay's time in the pong, and the local time now.</summary>
    public void Pong(double sentLocalMs, double relayMs, double nowLocalMs)
    {
        var rtt = nowLocalMs - sentLocalMs;
        if (rtt < 0)
        {
            return;
        }

        _samples.Enqueue((rtt, relayMs - (sentLocalMs + rtt / 2)));
        while (_samples.Count > Keep)
        {
            _samples.Dequeue();
        }
    }

    public double ToLocal(double relayMs) => relayMs - OffsetMs;

    public double ToRelay(double localMs) => localMs + OffsetMs;
}
