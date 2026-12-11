using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Game;

namespace Riffover.Online.Rooms;

/// <summary>
/// Where other PCs' players sit on this PC. Every PC numbers its own seats as it always does (its player 1 is seat 0),
/// and a player elsewhere is known by their PC and that PC's seat number. Each PC puts remote players in its own open
/// seats, after its own players, so nobody's seat ever moves and two PCs can't both want one: every PC sees its own
/// players on the left. No Godot: unit tested.
/// </summary>
public static class RoomSeating
{
    /// <summary>The peer id a remote seat carries in the lobby: "pc:seat".</summary>
    public static string PeerId(int pc, int seat) => $"{pc}:{seat}";

    public static bool TryParse(string peerId, out int pc, out int seat)
    {
        pc = seat = 0;
        var parts = peerId.Split(':');
        return parts.Length == 2 && int.TryParse(parts[0], out pc) && int.TryParse(parts[1], out seat);
    }

    /// <summary>
    /// Brings the lobby in line with what the other PCs claim: a remote player keeps the lobby seat they have, a new one
    /// takes the lowest open seat (none left: they aren't shown), one whose PC no longer claims them goes, and each takes
    /// their claimed part and ready. Returns lobby seat → (PC, that PC's seat) for every remote seat.
    /// </summary>
    /// <param name="plays">Whether a PC's seat has one of the room's places (<see cref="RoomRoster"/>): only those are seated. Null: every claim.</param>
    public static Dictionary<int, (int Pc, int Seat)> Apply(Lobby lobby, int me, IReadOnlyDictionary<int, IReadOnlyList<RoomSeat>> claims, Func<int, string> nameOf,
        Func<int, int, bool>? plays = null)
    {
        var wanted = claims.Where(c => c.Key != me).SelectMany(c => c.Value.Select(s => (Pc: c.Key, Claim: s)))
            .Where(x => plays == null || plays(x.Pc, x.Claim.Seat))
            .ToDictionary(x => PeerId(x.Pc, x.Claim.Seat), x => x);

        foreach (var s in lobby.Seats.Where(s => s.Owner.IsRemote).ToList())
        {
            if (!wanted.ContainsKey(s.Owner.PeerId))
            {
                lobby.Release(s.Index);
            }
        }

        var map = new Dictionary<int, (int, int)>();
        foreach (var (peer, (pc, claim)) in wanted.OrderBy(w => w.Value.Pc).ThenBy(w => w.Value.Claim.Seat))
        {
            var name = claim.Name.Length > 0 ? claim.Name : nameOf(pc);
            var seat = lobby.Seats.FirstOrDefault(s => s.Owner.IsRemote && s.Owner.PeerId == peer);
            if (seat == null)
            {
                var open = lobby.Seats.FirstOrDefault(s => s.Owner.IsOpen);
                if (open == null || !lobby.SeatRemote(open.Index, peer, name))
                {
                    continue; // four players already: not shown here
                }

                seat = open;
            }
            else if (seat.Owner.Name != name)
            {
                lobby.Release(seat.Index);
                lobby.SeatRemote(seat.Index, peer, name);
            }

            seat.Part = claim.Part;
            seat.Ready = claim.Ready;
            map[seat.Index] = (pc, claim.Seat);
        }

        return map;
    }

    /// <summary>
    /// The vocal line each remote seat picked on its PC (<see cref="RoomSeat.Line"/>), by lobby seat: with harmonies,
    /// singers on different PCs sing different lines of the same song, and every PC shows who sings which.
    /// </summary>
    public static Dictionary<int, int> Lines(IReadOnlyDictionary<int, (int Pc, int Seat)> map, IReadOnlyDictionary<int, IReadOnlyList<RoomSeat>> claims)
    {
        var lines = new Dictionary<int, int>();
        foreach (var (seat, (pc, theirs)) in map)
        {
            if (claims.TryGetValue(pc, out var seats) && seats.FirstOrDefault(s => s.Seat == theirs) is { } claim)
            {
                lines[seat] = claim.Line;
            }
        }

        return lines;
    }
}
