using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>The latency simulator: messages held each way, in order, and the shared start still lands together.</summary>
public class DelayedRoomTransportTests
{
    private double _t = 1_000;

    private readonly LoopbackRelay _relay;

    public DelayedRoomTransportTests() => _relay = new LoopbackRelay(() => _t + 1_700_000_000_000, seed: 5);

    private static List<RoomEvent> Drain(RoomClient c)
    {
        c.Poll();
        var events = new List<RoomEvent>();
        while (c.TryEvent(out var e))
        {
            events.Add(e);
        }

        return events;
    }

    /// <summary>Moves time on a frame at a time (60 fps), polling both PCs, until <paramref name="until"/> or the time runs out.</summary>
    private List<RoomEvent> Run(RoomClient host, RoomClient guest, double forMs)
    {
        var heard = new List<RoomEvent>();
        for (var end = _t + forMs; _t < end;)
        {
            _t += 1000.0 / 60;
            Drain(host);
            heard.AddRange(Drain(guest));
        }

        return heard;
    }

    private void Frames(int n, params RoomClient[] pcs)
    {
        for (var f = 0; f < n; f++)
        {
            _t += 1000.0 / 60;
            foreach (var pc in pcs)
            {
                Drain(pc);
            }
        }
    }

    [Theory]
    [InlineData("120,30", 120, 30)]
    [InlineData("250", 250, 0)]
    [InlineData("80.5,10", 80.5, 10)]
    public void Reads_the_flag(string text, double rtt, double jitter) =>
        Assert.Equal((rtt, jitter), DelayedRoomTransport.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("fast")]
    [InlineData("-5")]
    [InlineData("100,-1")]
    [InlineData("1,2,3")]
    public void Rejects_anything_else(string text) => Assert.Null(DelayedRoomTransport.Parse(text));

    [Fact]
    public void Messages_wait_their_turn_and_keep_their_order()
    {
        var host = new RoomClient(new DelayedRoomTransport(_relay.Connect(), () => _t, 200, 400, seed: 2), () => _t, "Chase", null, "test", null);

        // Nothing comes back before a whole round trip has passed.
        host.Poll();
        _t += 150;
        Drain(host);
        Assert.Equal("", host.Code);
        Frames(60, host);
        Assert.Matches("^[2-9A-HJKMNP-Z]{6}$", host.Code);

        var guest = new RoomClient(new DelayedRoomTransport(_relay.Connect(), () => _t, 200, 0, seed: 1), () => _t, "Sam", null, "test", host.Code);
        Frames(60, host, guest);
        Assert.True(guest.InRoom);

        // Jitter of 400 ms on 100 ms each way can't reorder: the last seats sent are the ones that stick.
        for (var i = 0; i < 10; i++)
        {
            host.SendSeats(new[] { new RoomSeat(0, new Part(Instrument.Guitar, Difficulty.Hard), false, $"take {i}") });
            _t += 5;
            host.Poll();
        }

        var names = new List<string>();
        for (var f = 0; f < 120; f++)
        {
            _t += 1000.0 / 60;
            Drain(host);
            foreach (var e in Drain(guest).OfType<RoomSeatsChanged>())
            {
                names.Add(guest.SeatsOf(e.Pc).Single().Name);
            }
        }

        var takes = names.Select(n => int.Parse(n["take ".Length..])).ToList();
        Assert.Equal(takes.OrderBy(t => t), takes); // several can land in one poll, but never out of order
        Assert.Equal(9, takes.Last());
    }

    [Fact]
    public void A_far_away_guest_still_starts_with_the_host()
    {
        var host = new RoomClient(_relay.Connect(), () => _t + 500, "Chase", null, "test", null);
        Drain(host);
        var guest = new RoomClient(new DelayedRoomTransport(_relay.Connect(), () => _t + 9_000_000, 300, 0), () => _t + 9_000_000, "Sam", null, "test", host.Code);
        Run(host, guest, 6_000); // joined, and the clocks settled over the slow line
        Assert.True(guest.Clock.Synced);

        var hostAt = host.StartIn("x", 3000);
        var start = Run(host, guest, 1_000).OfType<RoomStart>().Single();

        // The same instant on each PC's own clock, within a frame, though the guest heard about it 150 ms late.
        Assert.InRange(start.AtLocalMs - 9_000_000 - (hostAt - 500), -17, 17);
    }
}
