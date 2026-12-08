using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>The room's seats across PCs: the PC that joined first keeps a seat both claim, and the other moves.</summary>
public class RoomSeatingTests
{
    private static readonly Part Drums = new(Instrument.Drums, Difficulty.Hard);

    private static Dictionary<int, IReadOnlyList<RoomSeat>> Claims(params (int Pc, RoomSeat Seat)[] claims) =>
        claims.GroupBy(c => c.Pc).ToDictionary(g => g.Key, g => (IReadOnlyList<RoomSeat>)g.Select(c => c.Seat).ToList());

    [Fact]
    public void A_guest_moves_off_the_hosts_seat_and_takes_the_lowest_free_one()
    {
        var guest = new Lobby(); // its player sits in seat 0, like every PC's player 1
        var moved = RoomSeating.Apply(guest, 2, Claims((1, new RoomSeat(0, Drums, true, "Chase"))), _ => "?");

        Assert.True(moved);
        Assert.Equal(1, guest.AccountSeat);
        Assert.True(guest.Seats[1].Owner.IsLocal);
        Assert.Equal(("1", "Chase", Instrument.Drums, true), (guest.Seats[0].Owner.PeerId, guest.Seats[0].Owner.Name, guest.Seats[0].Part.Instrument, guest.Seats[0].Ready));
    }

    [Fact]
    public void The_host_keeps_its_seat_when_a_later_pc_claims_it_too()
    {
        var host = new Lobby();
        var moved = RoomSeating.Apply(host, 1, Claims((2, new RoomSeat(0, Drums, false, "Sam"))), _ => "?");

        Assert.False(moved);
        Assert.Equal(0, host.AccountSeat);
        Assert.DoesNotContain(host.Seats, s => s.Owner.IsRemote); // Sam's PC moves itself, then claims anew

        RoomSeating.Apply(host, 1, Claims((2, new RoomSeat(1, Drums, false, "Sam"))), _ => "?");
        Assert.Equal("Sam", host.Seats[1].Owner.Name);
    }

    [Fact]
    public void Remote_seats_empty_when_their_pc_stops_claiming_them_and_take_the_pcs_name_when_unnamed()
    {
        var lobby = new Lobby();
        RoomSeating.Apply(lobby, 1, Claims((2, new RoomSeat(1, Drums, true, "")), (3, new RoomSeat(2, Drums, false, "Kim"))), pc => $"PC {pc}");
        Assert.Equal(("PC 2", "Kim"), (lobby.Seats[1].Owner.Name, lobby.Seats[2].Owner.Name));

        RoomSeating.Apply(lobby, 1, Claims((3, new RoomSeat(2, Drums, true, "Kim"))), pc => $"PC {pc}");
        Assert.True(lobby.Seats[1].Owner.IsOpen);
        Assert.True(lobby.Seats[2].Ready);
    }

    [Fact]
    public void Two_pcs_applying_the_rule_to_each_other_end_up_agreeing()
    {
        var a = new Lobby();
        var b = new Lobby();
        RoomSeat Mine(Lobby l) => new(l.AccountSeat, l.Seats[l.AccountSeat].Part, false, "");

        for (var round = 0; round < 3; round++)
        {
            RoomSeating.Apply(a, 1, Claims((2, Mine(b))), _ => "B");
            RoomSeating.Apply(b, 2, Claims((1, Mine(a))), _ => "A");
        }

        Assert.Equal((0, 1), (a.AccountSeat, b.AccountSeat));
        Assert.True(a.Seats[1].Owner.IsRemote && b.Seats[0].Owner.IsRemote);
    }
}
