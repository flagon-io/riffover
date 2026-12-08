using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Game;

namespace Riffover.Online.Rooms;

/// <summary>
/// The room's four seats across its PCs. Every PC announces the seats its players hold (<c>seat</c>), and every
/// PC applies the same rule to what it hears, so they agree without anyone deciding: when two PCs claim one
/// seat, the PC that joined first (the lower id) keeps it, and the other moves its player to the lowest seat
/// nobody claims, then announces again. No Godot: unit tested.
/// </summary>
public static class RoomSeating
{
    /// <summary>
    /// Brings the lobby in line with what the other PCs claim: this PC's players move off seats a lower-id PC claims,
    /// remote seats fill and empty, and each remote seat takes its claimed part and ready. Returns whether one of this
    /// PC's players moved (announce the seats again).
    /// </summary>
    public static bool Apply(Lobby lobby, int me, IReadOnlyDictionary<int, IReadOnlyList<RoomSeat>> claims, Func<int, string> nameOf)
    {
        var owner = new int[Lobby.MaxSeats]; // the remote PC that keeps each seat, 0 for none
        var claim = new RoomSeat?[Lobby.MaxSeats];
        foreach (var (pc, seats) in claims.OrderBy(c => c.Key))
        {
            if (pc == me)
            {
                continue;
            }

            foreach (var s in seats)
            {
                if (owner[s.Seat] == 0)
                {
                    owner[s.Seat] = pc;
                    claim[s.Seat] = s;
                }
            }
        }

        var moved = false;
        for (var seat = 0; seat < Lobby.MaxSeats; seat++)
        {
            if (owner[seat] != 0 && owner[seat] < me && lobby.Seats[seat].Owner.IsLocal)
            {
                var free = Enumerable.Range(0, Lobby.MaxSeats).FirstOrDefault(i => owner[i] == 0 && !lobby.Seats[i].Owner.IsLocal, -1);
                if (free >= 0 && !lobby.Seats[free].Owner.IsOpen)
                {
                    lobby.Release(free); // a remote seat nobody claims any more
                }

                if (free >= 0 && lobby.Move(seat, free))
                {
                    moved = true;
                }
            }
        }

        for (var seat = 0; seat < Lobby.MaxSeats; seat++)
        {
            var s = lobby.Seats[seat];
            if (s.Owner.IsLocal)
            {
                continue; // ours (a higher-id PC claiming it moves itself)
            }

            if (owner[seat] == 0)
            {
                if (s.Owner.IsRemote)
                {
                    lobby.Release(seat);
                }

                continue;
            }

            var peer = owner[seat].ToString();
            var name = claim[seat]!.Name.Length > 0 ? claim[seat]!.Name : nameOf(owner[seat]);
            if (!s.Owner.IsRemote || s.Owner.PeerId != peer || s.Owner.Name != name)
            {
                lobby.Release(seat);
                lobby.SeatRemote(seat, peer, name);
            }

            s.Part = claim[seat]!.Part;
            s.Ready = claim[seat]!.Ready;
        }

        return moved;
    }
}
