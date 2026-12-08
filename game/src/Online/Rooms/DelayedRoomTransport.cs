using System;
using System.Collections.Generic;

namespace Riffover.Online.Rooms;

/// <summary>
/// A latency simulator for development builds (<c>--net-delay=120,30</c>): wraps a transport and holds every message,
/// each way, for half the round trip plus up to half the jitter, so a room on one PC plays like friends far apart.
/// Messages keep their order, as they do on a WebSocket: one held up holds up the ones behind it. Held messages move
/// on whenever the room polls (<see cref="TryReceive"/>), so the game loop still never waits.
/// </summary>
public sealed class DelayedRoomTransport : IRoomTransport
{
    private readonly IRoomTransport _inner;
    private readonly Func<double> _nowMs;
    private readonly double _oneWayMs, _jitterMs;
    private readonly Random _random;
    private readonly Queue<(double At, string Text)> _out = new(), _in = new();
    private double _lastOut, _lastIn;

    /// <param name="roundTripMs">Added to every round trip (half each way).</param>
    /// <param name="jitterMs">Up to this much more on a round trip, at random per message.</param>
    public DelayedRoomTransport(IRoomTransport inner, Func<double> nowMs, double roundTripMs, double jitterMs, int seed = 0)
    {
        _inner = inner;
        _nowMs = nowMs;
        _oneWayMs = Math.Max(0, roundTripMs) / 2;
        _jitterMs = Math.Max(0, jitterMs) / 2;
        _random = seed == 0 ? new Random() : new Random(seed);
    }

    /// <summary>"120,30" or "120": the round trip and jitter in ms, or null when it doesn't read as that.</summary>
    public static (double RoundTripMs, double JitterMs)? Parse(string text)
    {
        var parts = text.Split(',');
        if (parts.Length is < 1 or > 2
            || !double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rtt) || rtt < 0 || rtt > 5000)
        {
            return null;
        }

        var jitter = 0.0;
        if (parts.Length == 2 && (!double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out jitter) || jitter < 0 || jitter > 5000))
        {
            return null;
        }

        return (rtt, jitter);
    }

    /// <summary>Open until everything held has been passed on, so an error the relay sent before closing still arrives.</summary>
    public RoomTransportState State => _inner.State == RoomTransportState.Closed && _in.Count > 0 ? RoomTransportState.Open : _inner.State;

    public string? CloseReason => _inner.CloseReason;

    public void Send(string text) => _out.Enqueue((Release(ref _lastOut), text));

    public bool TryReceive(out string text)
    {
        var now = _nowMs();
        while (_out.Count > 0 && _out.Peek().At <= now)
        {
            _inner.Send(_out.Dequeue().Text);
        }

        while (_inner.TryReceive(out var arrived))
        {
            _in.Enqueue((Release(ref _lastIn), arrived));
        }

        if (_in.Count > 0 && _in.Peek().At <= now)
        {
            text = _in.Dequeue().Text;
            return true;
        }

        text = null!;
        return false;
    }

    /// <summary>When a message sent now moves on: the delay and its jitter, but never before the one ahead of it.</summary>
    private double Release(ref double last)
    {
        var at = _nowMs() + _oneWayMs + _random.NextDouble() * _jitterMs;
        last = Math.Max(last, at);
        return last;
    }

    public void Close()
    {
        while (_out.Count > 0)
        {
            _inner.Send(_out.Dequeue().Text); // a goodbye still goes, without the wait
        }

        _inner.Close();
    }

    public void Dispose()
    {
        Close();
        _inner.Dispose();
    }
}
