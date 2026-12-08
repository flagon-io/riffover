using System.Collections.Generic;
using System.Linq;
using Riffover.Game;

namespace Riffover.Online.Rooms;

/// <summary>A player who has one of the room's places: their PC, and that PC's own seat number (its player 1 is 0).</summary>
public readonly record struct RosterPlace(int Pc, int Seat);

/// <summary>
/// Who plays in the room: the host's word on which players have its <see cref="Lobby.MaxSeats"/> places
/// (docs/online-multiplayer.md, "Who plays"). A room can hold more PCs than places, so every PC claims seats for its
/// own players and the host grants them, first come first served, and a player keeps their place until their PC stops
/// claiming it. Everyone else in the room watches. <see cref="Seen"/> is, for each PC, the newest of its <c>seat</c>
/// messages the host had read: a PC only takes "not granted" as a no once the host has seen the claim. No Godot.
/// </summary>
public sealed record RoomRoster(IReadOnlyList<RosterPlace> Players, IReadOnlyDictionary<int, long> Seen)
{
    public static readonly RoomRoster Empty = new(new List<RosterPlace>(), new Dictionary<int, long>());

    public bool Has(int pc, int seat) => Players.Contains(new RosterPlace(pc, seat));

    /// <summary>Whether a PC has at least one player in a place. A PC in the room with none is watching.</summary>
    public bool Plays(int pc) => Players.Any(p => p.Pc == pc);

    /// <summary>Places nobody has.</summary>
    public int Open => Lobby.MaxSeats - Players.Count;

    /// <summary>The newest of a PC's <c>seat</c> messages the host had read, or -1.</summary>
    public long SeenOf(int pc) => Seen.TryGetValue(pc, out var seq) ? seq : -1;

    /// <summary>
    /// The host's next roster. Players who have a place and are still claimed keep it, in their order; then claims
    /// without one get places in the order the host first heard them (<paramref name="claimOrder"/>) while any are open.
    /// </summary>
    /// <param name="claimed">Every seat each PC in the room claims now.</param>
    /// <param name="claimOrder">Every claim, oldest first (claims no longer made are skipped).</param>
    public static RoomRoster Grant(RoomRoster previous, IReadOnlySet<RosterPlace> claimed, IEnumerable<RosterPlace> claimOrder,
        IReadOnlyDictionary<int, long> seen, int places = Lobby.MaxSeats)
    {
        var players = previous.Players.Where(claimed.Contains).Take(places).ToList();
        foreach (var claim in claimOrder)
        {
            if (players.Count >= places)
            {
                break;
            }

            if (claimed.Contains(claim) && !players.Contains(claim))
            {
                players.Add(claim);
            }
        }

        return new RoomRoster(players, new Dictionary<int, long>(seen));
    }

    /// <summary>Same players in the same order, and the host had seen the same claims.</summary>
    public bool SameAs(RoomRoster other) =>
        Players.SequenceEqual(other.Players) && Seen.Count == other.Seen.Count && Seen.All(kv => other.SeenOf(kv.Key) == kv.Value);
}
