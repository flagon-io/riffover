using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>Other PCs' players on this PC: after this PC's own, in its open seats, never moving anyone.</summary>
public class RoomSeatingTests
{
    private static readonly Part Drums = new(Instrument.Drums, Difficulty.Hard);

    private static Dictionary<int, IReadOnlyList<RoomSeat>> Claims(params (int Pc, RoomSeat Seat)[] claims) =>
        claims.GroupBy(c => c.Pc).ToDictionary(g => g.Key, g => (IReadOnlyList<RoomSeat>)g.Select(c => c.Seat).ToList());

    [Fact]
    public void Remote_players_sit_after_this_pcs_own_and_nobody_moves()
    {
        var lobby = new Lobby();
        var map = RoomSeating.Apply(lobby, 2, Claims((1, new RoomSeat(0, Drums, true, "Chase"))), _ => "?");

        Assert.Equal(0, lobby.AccountSeat);
        Assert.True(lobby.Seats[0].Owner.IsLocal);
        Assert.Equal(("1:0", "Chase", Instrument.Drums, true), (lobby.Seats[1].Owner.PeerId, lobby.Seats[1].Owner.Name, lobby.Seats[1].Part.Instrument, lobby.Seats[1].Ready));
        Assert.Equal((1, 0), map[1]);
    }

    [Fact]
    public void A_remote_player_keeps_their_seat_and_leaves_when_no_longer_claimed()
    {
        var lobby = new Lobby();
        RoomSeating.Apply(lobby, 1, Claims((2, new RoomSeat(0, Drums, false, "")), (3, new RoomSeat(0, Drums, false, "Kim"))), pc => $"PC {pc}");
        Assert.Equal(("PC 2", "Kim"), (lobby.Seats[1].Owner.Name, lobby.Seats[2].Owner.Name));

        var map = RoomSeating.Apply(lobby, 1, Claims((3, new RoomSeat(0, Drums, true, "Kim"))), pc => $"PC {pc}");
        Assert.True(lobby.Seats[1].Owner.IsOpen);
        Assert.True(lobby.Seats[2].Ready);
        Assert.Equal((3, 0), map.Single().Value);
    }

    [Fact]
    public void Past_four_players_a_remote_one_isnt_shown()
    {
        var lobby = new Lobby();
        var map = RoomSeating.Apply(lobby, 1, Claims(
            (2, new RoomSeat(0, Drums, false, "A")), (2, new RoomSeat(1, Drums, false, "B")),
            (3, new RoomSeat(0, Drums, false, "C")), (3, new RoomSeat(1, Drums, false, "D"))), _ => "?");

        Assert.Equal(3, map.Count);
        Assert.Equal(4, lobby.Count);
    }

    [Fact]
    public void Each_remote_singer_brings_the_vocal_line_their_pc_picked()
    {
        var vocals = new Part(Instrument.Vocals, Difficulty.Expert);
        var lobby = new Lobby();
        var claims = Claims((2, new RoomSeat(0, vocals, true, "Kim", Line: 2)), (3, new RoomSeat(0, vocals, false, "Sam", Line: 1)), (3, new RoomSeat(1, Drums, false, "Lee")));
        var map = RoomSeating.Apply(lobby, 1, claims, _ => "?");

        var lines = RoomSeating.Lines(map, claims);
        Assert.Equal(new Dictionary<int, int> { [1] = 2, [2] = 1, [3] = 0 }, lines);
    }
}
