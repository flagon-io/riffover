using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>The room outliving its host (docs/online-multiplayer.md, "Rooms and seats"): over the in-memory relay with the relay's rules.</summary>
public class RoomHandoffTests
{
    private double _t = 1_000;

    private LoopbackRelay _relay;

    public RoomHandoffTests() => _relay = new LoopbackRelay(() => _t + 1_700_000_000_000, seed: 11) { PassesHost = true };

    private (RoomClient Client, IRoomTransport Line) Pc(string name, double clockOffset, string? code = null, string? token = null)
    {
        var line = _relay.Connect();
        var pc = new RoomClient(line, () => _t + clockOffset, name, token, "test", code);
        Drain(pc);
        return (pc, line);
    }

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

    private static void DrainAll(params RoomClient[] pcs)
    {
        for (var i = 0; i < 3; i++)
        {
            foreach (var pc in pcs)
            {
                Drain(pc);
            }
        }
    }

    private void Settle(params RoomClient[] pcs)
    {
        for (var i = 0; i < 20; i++)
        {
            _t += 200;
            DrainAll(pcs);
        }
    }

    private static RoomSeat Seat(int seat) => new(seat, new Part(Instrument.Guitar, Difficulty.Expert), true, "");

    private (RoomClient A, RoomClient B, RoomClient C, IRoomTransport ALine) Room3(string? tokenB = "b", string? tokenC = "c")
    {
        var (a, aLine) = Pc("Chase", 500, token: "a");
        var (b, _) = Pc("Sam", 9_000, a.Code, tokenB);
        var (c, _) = Pc("Alex", -300, a.Code, tokenC);
        DrainAll(a, b, c);
        return (a, b, c, aLine);
    }

    [Fact]
    public void The_host_leaving_passes_the_room_to_the_first_pc_that_joined()
    {
        var (a, b, c, _) = Room3();
        a.Leave();
        var events = Drain(b);
        Assert.Contains(events, e => e is RoomHostChanged { From: 1, FromName: "Chase" });
        Assert.True(b.IsHost);
        Drain(c);
        Assert.Equal(b.You, c.Host);
        Assert.Equal(1, _relay.RoomCount);

        // The new host's picks reach the room.
        b.PickSong(new RoomSong("x", "Metal Madness", "Sectoid", "abc"));
        Assert.Contains(Drain(c), e => e is RoomSongPicked { Song.Key: "x" });
    }

    [Fact]
    public void A_new_host_keeps_who_plays_in_their_order_and_says_so()
    {
        var (a, b, c, _) = Room3();
        c.SendSeats(new[] { Seat(0) });
        DrainAll(a, b, c);
        b.SendSeats(new[] { Seat(0) });
        DrainAll(a, b, c);
        a.SendSeats(new[] { Seat(0) });
        DrainAll(a, b, c);
        Assert.Equal(new[] { new RosterPlace(3, 0), new RosterPlace(2, 0), new RosterPlace(1, 0) }, c.Roster.Players);

        a.Leave();
        DrainAll(b, c);
        Assert.Equal(new[] { new RosterPlace(3, 0), new RosterPlace(2, 0) }, b.Roster.Players);
        Assert.Equal(b.Roster.Players, c.Roster.Players);
        Assert.True(c.MySeatsSettled);

        // Claims after the change queue behind the players who had places.
        var (d, _) = Pc("Kim", 0, b.Code, "d");
        d.SendSeats(new[] { Seat(0) });
        DrainAll(b, c, d);
        Assert.Equal(new[] { new RosterPlace(3, 0), new RosterPlace(2, 0), new RosterPlace(4, 0) }, d.Roster.Players);
    }

    [Fact]
    public void The_host_can_pass_the_room_on_and_still_counts_as_having_its_pick()
    {
        var (a, b, c, _) = Room3();
        a.SendSeats(new[] { Seat(0) });
        DrainAll(a, b, c);
        a.PickSong(new RoomSong("x", "Metal Madness", "Sectoid", "abc"));
        DrainAll(a, b, c);
        b.Answer("x", RoomHave.Have);
        c.Answer("x", RoomHave.Have);
        DrainAll(a, b, c);

        a.PassHost(b.You);
        var events = Drain(a);
        Assert.Contains(events, e => e is RoomHostChanged { From: 1 });
        Assert.False(a.IsHost);
        DrainAll(a, b, c);
        Assert.True(b.IsHost);
        Assert.Equal(3, b.Pcs.Count);
        Assert.Equal(RoomHave.Have, b.HaveOf(a.You)); // the old host answered its own pick
        Assert.True(b.EveryoneHas);

        // Only the host may pass it on.
        a.PassHost(c.You);
        DrainAll(a, b, c);
        Assert.True(b.IsHost);
    }

    [Fact]
    public void Only_a_signed_in_pc_may_take_over_where_opening_a_room_needs_an_account()
    {
        _relay = new LoopbackRelay(() => _t, seed: 5) { PassesHost = true, RequireAccountToOpen = true };
        var (a, b, c, _) = Room3(tokenB: null, tokenC: "c");
        a.PassHost(b.You); // a guest can't host
        DrainAll(a, b, c);
        Assert.True(a.IsHost);

        a.Leave();
        DrainAll(b, c);
        Assert.True(c.IsHost);
        Assert.Equal(c.You, b.Host);

        // With only guests left, the host leaving closes the room.
        c.Leave();
        Assert.Contains(Drain(b), e => e is RoomClosed { Code: "host-left" });
    }

    [Fact]
    public void A_host_away_half_a_minute_passes_the_room_on_mid_song_and_the_new_host_sends_late_pcs_into_the_song()
    {
        var (a, b, c, aLine) = Room3();
        Settle(a, b, c);
        a.PickSong(new RoomSong("x", "Metal Madness", "Sectoid", "abc"));
        var zero = a.Clock.ToRelay(a.StartIn("x", 3000));
        Settle(a, b, c);

        aLine.Close(); // the host's game crashed
        _t += LoopbackRelay.HostAwayMs - 1000;
        DrainAll(b, c);
        Assert.Equal(1, b.Host);

        _t += 1000;
        Settle(b, c);
        Assert.True(b.IsHost);
        Assert.Equal(b.You, c.Host);

        // A PC that missed the start asks the new host, who knows where the song is.
        c.RequestCatchUp();
        Drain(b);
        var catchUp = Assert.Single(Drain(c).OfType<RoomCatchUp>());
        Assert.Equal("x", catchUp.Key);
        Assert.Equal(zero, catchUp.ZeroRelayMs, 3);
        Assert.Equal(-1, catchUp.PausedAtSec);
    }

    [Fact]
    public void The_host_taking_back_its_pick_clears_it_everywhere()
    {
        var (a, b, c, _) = Room3();
        a.PickSong(new RoomSong("x", "Metal Madness", "Sectoid", "abc"));
        DrainAll(a, b, c);
        Assert.NotNull(c.Song);
        a.ClearSong();
        Assert.Null(a.Song);
        Assert.Contains(Drain(c), e => e is RoomSongCleared);
        Assert.Null(c.Song);
    }

    [Fact]
    public void On_this_network_the_room_still_closes_with_its_host()
    {
        _relay = new LoopbackRelay(() => _t, seed: 5);
        var (a, b, c, _) = Room3();
        a.Leave();
        Assert.Contains(Drain(b), e => e is RoomClosed { Code: "host-left" });
        Assert.Contains(Drain(c), e => e is RoomClosed { Code: "host-left" });
    }
}
