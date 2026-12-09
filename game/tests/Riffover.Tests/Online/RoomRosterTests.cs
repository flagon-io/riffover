using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>Who plays in a room: the host grants four places first come first served, and the rest of the room watches.</summary>
public class RoomRosterTests
{
    private static readonly Part Guitar = new(Instrument.Guitar, Difficulty.Medium);

    private static RosterPlace P(int pc, int seat = 0) => new(pc, seat);

    private static RoomRoster Grant(RoomRoster previous, params RosterPlace[] order) =>
        RoomRoster.Grant(previous, order.ToHashSet(), order, new Dictionary<int, long>());

    [Fact]
    public void Four_places_go_first_come_first_served()
    {
        var roster = Grant(RoomRoster.Empty, P(1), P(1, 1), P(2), P(3), P(4));
        Assert.Equal(new[] { P(1), P(1, 1), P(2), P(3) }, roster.Players);
        Assert.False(roster.Plays(4));
        Assert.Equal(0, roster.Open);
    }

    [Fact]
    public void A_player_keeps_their_place_and_a_freed_one_goes_to_the_next_claim()
    {
        var roster = Grant(RoomRoster.Empty, P(1), P(2), P(3), P(4), P(5));
        // PC 5 claimed first in this order, but places already given are kept.
        roster = RoomRoster.Grant(roster, new[] { P(5), P(1), P(2), P(3), P(4) }.ToHashSet(), new[] { P(5), P(1), P(2), P(3), P(4) }, new Dictionary<int, long>());
        Assert.False(roster.Plays(5));

        // PC 2 swaps to watching: PC 5 takes the place.
        roster = Grant(roster, P(1), P(3), P(4), P(5));
        Assert.Equal(new[] { P(1), P(3), P(4), P(5) }, roster.Players);
    }

    [Fact]
    public void Seen_tells_a_pc_whether_the_host_read_its_claim()
    {
        var roster = RoomRoster.Grant(RoomRoster.Empty, new HashSet<RosterPlace>(), Array.Empty<RosterPlace>(), new Dictionary<int, long> { [2] = 3 });
        Assert.Equal(3, roster.SeenOf(2));
        Assert.Equal(-1, roster.SeenOf(9));
        Assert.False(roster.SameAs(RoomRoster.Empty));
    }

    [Fact]
    public void A_watching_pc_has_no_local_seat_and_play_brings_player_one_back_first()
    {
        var lobby = new Lobby();
        lobby.Watch();
        Assert.True(lobby.Watching);
        Assert.Equal(0, lobby.LocalCount);
        Assert.False(lobby.CanJoin(InputDevices.Keyboard));
        Assert.Equal(-1, lobby.SeatOf(InputDevices.Keyboard));

        // Four players elsewhere fill every seat, seat 0 included.
        var claims = Enumerable.Range(2, 4).ToDictionary(pc => pc, pc => (IReadOnlyList<RoomSeat>)new[] { new RoomSeat(0, Guitar, false, $"PC {pc}") });
        var map = RoomSeating.Apply(lobby, 1, claims, _ => "?");
        Assert.Equal(4, map.Count);
        Assert.True(lobby.Seats.All(s => s.Owner.IsRemote));

        // One of them leaves: their seat (even seat 0) opens.
        claims.Remove(map[0].Pc);
        RoomSeating.Apply(lobby, 1, claims, _ => "?");
        Assert.True(lobby.Seats[0].Owner.IsOpen);

        lobby.Play(3);
        Assert.False(lobby.Watching);
        Assert.Equal((true, 3), (lobby.Seats[0].Owner.IsLocal, lobby.Seats[0].Owner.Device));
        RoomSeating.Apply(lobby, 1, claims, _ => "?");
        Assert.Equal(new[] { true, false, false, false }, lobby.Seats.Select(s => s.Owner.IsLocal));
        Assert.Equal(4, lobby.Count);
    }

    [Fact]
    public void Reset_stops_watching()
    {
        var lobby = new Lobby();
        lobby.Watch();
        lobby.Reset();
        Assert.False(lobby.Watching);
        Assert.True(lobby.Seats[0].Owner.IsLocal);
    }

    [Fact]
    public void Only_players_with_a_place_are_seated()
    {
        var lobby = new Lobby();
        var claims = new Dictionary<int, IReadOnlyList<RoomSeat>> { [2] = new[] { new RoomSeat(0, Guitar, false, "A"), new RoomSeat(1, Guitar, false, "B") } };
        var map = RoomSeating.Apply(lobby, 1, claims, _ => "?", (pc, seat) => seat == 0);
        Assert.Equal((2, 0), map.Single().Value);
    }

    // ---- Over the in-memory relay ----------------------------------------------------------------------------

    private double _t = 1_000;
    private readonly LoopbackRelay _relay;

    public RoomRosterTests() => _relay = new LoopbackRelay(() => _t, seed: 3);

    private RoomClient Pc(string name, string? code = null) => new(_relay.Connect(), () => _t, name, null, "test", code);

    private static void Pump(params RoomClient[] pcs)
    {
        for (var i = 0; i < 6; i++)
        {
            foreach (var pc in pcs)
            {
                pc.Poll();
                while (pc.TryEvent(out _))
                {
                }
            }
        }
    }

    private static RoomSeat Seat(int seat) => new(seat, Guitar, false, "");

    [Fact]
    public void Six_pcs_hang_out_four_players_play_and_the_others_take_freed_places()
    {
        var host = Pc("Host");
        Pump(host);
        var pcs = new List<RoomClient> { host };
        for (var i = 0; i < 5; i++)
        {
            pcs.Add(Pc($"Friend {i}", host.Code));
        }

        var all = pcs.ToArray();
        Pump(all);
        Assert.Equal(6, host.Pcs.Count);

        // Host brings two players; then every friend claims one.
        host.SendSeats(new[] { Seat(0), Seat(1) });
        Pump(all);
        foreach (var friend in pcs.Skip(1))
        {
            friend.SendSeats(new[] { Seat(0) });
            Pump(all);
        }

        foreach (var pc in all)
        {
            Assert.Equal(4, pc.Roster.Players.Count);
            Assert.True(pc.MySeatsSettled);
            Assert.Equal(host.Roster.Players, pc.Roster.Players);
        }

        Assert.True(pcs[1].Roster.Plays(pcs[1].You) && pcs[2].Roster.Plays(pcs[2].You));
        Assert.False(pcs[3].Roster.Plays(pcs[3].You)); // turned down: the places were taken
        Assert.False(pcs[4].IsPlaying(pcs[4].You, 0));

        // Friend 1 swaps to watching; friend 2 (who claimed first of those waiting) gets the place.
        pcs[2].SendSeats(Array.Empty<RoomSeat>());
        Pump(all);
        Assert.False(host.Roster.Plays(pcs[2].You));
        Assert.True(pcs[3].IsPlaying(pcs[3].You, 0));
        Assert.Equal(4, pcs[5].Roster.Players.Count);
    }

    [Fact]
    public void A_pc_that_leaves_frees_its_places_and_a_late_joiner_hears_the_roster()
    {
        var host = Pc("Host");
        Pump(host);
        var a = Pc("A", host.Code);
        Pump(host, a);
        host.SendSeats(new[] { Seat(0) });
        a.SendSeats(new[] { Seat(0), Seat(1), Seat(2) });
        Pump(host, a);
        Assert.Equal(4, host.Roster.Players.Count);

        var late = Pc("Late", host.Code);
        Pump(host, a, late);
        Assert.Equal(host.Roster.Players, late.Roster.Players);

        late.SendSeats(new[] { Seat(0) });
        Pump(host, a, late);
        Assert.False(late.IsPlaying(late.You, 0));

        a.Leave();
        Pump(host, late);
        Assert.True(late.IsPlaying(late.You, 0));
        Assert.Equal(2, host.Roster.Players.Count);
    }

    [Fact]
    public void Turned_down_only_counts_claims_the_host_has_read()
    {
        var host = Pc("Host");
        Pump(host);
        var a = Pc("A", host.Code);
        var late = Pc("Late", host.Code);
        Pump(host, a, late);
        host.SendSeats(new[] { Seat(0), Seat(1) });
        a.SendSeats(new[] { Seat(0), Seat(1) });
        Pump(host, a, late);
        Assert.Empty(host.TurnedDown); // a player the host adds later isn't claimed yet, so isn't turned down
        Assert.Empty(a.TurnedDown);

        late.SendSeats(new[] { Seat(0) });
        Assert.Empty(late.TurnedDown); // not read by the host yet
        Pump(host, a, late);
        Assert.Equal(new[] { 0 }, late.TurnedDown);
    }

    [Fact]
    public void A_watcher_sees_every_players_snapshot_seat_0_included()
    {
        var host = Pc("Host");
        Pump(host);
        var b = Pc("B", host.Code);
        var c = Pc("C", host.Code);
        var watcher = Pc("Watcher", host.Code);
        var all = new[] { host, b, c, watcher };
        Pump(all);
        host.SendSeats(new[] { Seat(0), Seat(1) });
        b.SendSeats(new[] { Seat(0) });
        c.SendSeats(new[] { Seat(0) });
        watcher.SendSeats(Array.Empty<RoomSeat>());
        Pump(all);

        var lobby = new Lobby();
        lobby.Watch();
        watcher.MapSeats(RoomSeating.Apply(lobby, watcher.You, watcher.Pcs.ToDictionary(p => p.Id, p => watcher.SeatsOf(p.Id)), watcher.NameOf, watcher.IsPlaying));
        Assert.Equal(4, lobby.Count);

        _t += 100;
        foreach (var (pc, seats) in new[] { (host, 2), (b, 1), (c, 1) })
        {
            for (var seat = 0; seat < seats; seat++)
            {
                pc.Publish(SeatSnapshot.Empty(seat, Guitar) with { Seq = 1, Score = 100 * (pc.You * 10 + seat + 1) });
            }
        }

        _t += 100;
        Pump(all);
        for (var seat = 0; seat < 4; seat++)
        {
            Assert.True(watcher.TryLatest(seat, out var snap), $"lobby seat {seat}");
            Assert.True(snap.Score > 0, $"lobby seat {seat}");
        }
    }

    [Fact]
    public void Watchers_dont_hold_up_the_song()
    {
        var host = Pc("Host");
        Pump(host);
        var player = Pc("Player", host.Code);
        var watcher = Pc("Watcher", host.Code);
        Pump(host, player, watcher);
        host.SendSeats(new[] { Seat(0) });
        player.SendSeats(new[] { Seat(0) });
        watcher.SendSeats(Array.Empty<RoomSeat>());
        Pump(host, player, watcher);

        host.PickSong(new RoomSong("k", "T", "A", "c"));
        Pump(host, player, watcher);
        player.Answer("k", RoomHave.Have);
        watcher.Answer("k", RoomHave.Cant);
        Pump(host, player, watcher);
        Assert.True(host.EveryoneHas);
    }

    [Fact]
    public void Only_the_host_says_who_plays()
    {
        var host = Pc("Host");
        Pump(host);
        var guest = Pc("Guest", host.Code);
        Pump(host, guest);
        host.SendSeats(new[] { Seat(0) });
        Pump(host, guest);
        var before = guest.Roster.Players.ToList();

        // A guest's own roster message is dropped by the relay and ignored by every PC.
        var line = _relay.Connect();
        var rogue = new RoomClient(line, () => _t, "Rogue", null, "test", host.Code);
        Pump(host, guest, rogue);
        line.Send("{\"type\":\"roster\",\"players\":[{\"pc\":3,\"seat\":0}],\"seen\":{}}");
        Pump(host, guest, rogue);
        Assert.Equal(before, guest.Roster.Players);
    }
}
