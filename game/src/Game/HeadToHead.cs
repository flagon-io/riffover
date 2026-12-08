using System.Collections.Generic;
using System.Linq;

namespace Riffover.Game;

/// <summary>
/// A room's head to head (docs/online-multiplayer.md): players ranked by score, a place for each and a verdict naming the
/// winner. A player who left the song ranks below everyone who finished. Equal scores share a place. No Godot: unit tested.
/// </summary>
public static class HeadToHead
{
    /// <summary>Indexes into <paramref name="scores"/>, best first, each with its place (1 is first; ties share).</summary>
    public static IReadOnlyList<(int Index, int Place)> Rank(IReadOnlyList<(int Score, bool Left)> scores)
    {
        var order = scores.Select((s, i) => (s, i)).OrderBy(x => x.s.Left).ThenByDescending(x => x.s.Score).ThenBy(x => x.i).ToList();
        var ranked = new List<(int, int)>();
        for (var k = 0; k < order.Count; k++)
        {
            var place = k > 0 && order[k].s == order[k - 1].s ? ranked[k - 1].Item2 : k + 1;
            ranked.Add((order[k].i, place));
        }

        return ranked;
    }

    public static string Place(int place) => place switch
    {
        1 => "1ST",
        2 => "2ND",
        3 => "3RD",
        _ => $"{place}TH",
    };

    /// <summary>"SAM WINS!", "IT'S A TIE!" or, when everyone left, "SHOW'S OVER".</summary>
    public static string Verdict(IReadOnlyList<(string Name, int Score, bool Left)> players)
    {
        if (players.Count == 0 || players.All(p => p.Left))
        {
            return "SHOW'S OVER";
        }

        var ranked = Rank(players.Select(p => (p.Score, p.Left)).ToList());
        var top = ranked.Where(r => r.Place == 1).ToList();
        return top.Count > 1 ? "IT'S A TIE!" : $"{players[top[0].Index].Name} WINS!";
    }
}
