using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Game;

/// <summary>A design for the highway's board, drawn by board.gdshader (its index in <see cref="BoardDesigns.All"/> is the shader's number).</summary>
/// <param name="Rank">The tour rank that opens it (<see cref="Tour.Ranks"/>); 0 is open from the start.</param>
public sealed record BoardDesign(string Id, string Label, string Hint, int Rank = 0);

/// <summary>
/// HIGHWAY DESIGN: what's under the notes. A few are open from the start and tours open the rest; nothing is sold. They only
/// change the board's surface, and all are dark, so notes read the same on every one.
/// </summary>
public static class BoardDesigns
{
    /// <summary>In the shader's order: add new ones at the end.</summary>
    public static readonly IReadOnlyList<BoardDesign> All = new[]
    {
        new BoardDesign("stage", "STAGE", "Plain black, the standard one."),
        new BoardDesign("fretboard", "FRETBOARD", "Rosewood, with pearl dots between the bars."),
        new BoardDesign("carbon", "CARBON", "Woven carbon fiber under a gloss."),
        new BoardDesign("checkers", "CHECKERS", "Two-tone checks that move with the beat.", 1),
        new BoardDesign("neon", "NEON GRID", "A grid of light, purple to blue.", 2),
        new BoardDesign("sunset", "SUNSET", "Dusk in the distance, embers at your hands.", 3),
        new BoardDesign("galaxy", "GALAXY", "Stars and slow clouds.", 4),
        new BoardDesign("flames", "FLAMES", "Fire up both sides.", 6),
        new BoardDesign("gold", "GOLD", "For legends.", 7),
    };

    public static BoardDesign Of(string id) => All.FirstOrDefault(d => d.Id == id) ?? All[0];

    public static int IndexOf(string id) => Math.Max(0, All.ToList().FindIndex(d => d.Id == id));

    /// <summary>The next design that's open at this tour rank.</summary>
    public static string Step(string id, int dir, int rank)
    {
        var open = All.Where(d => d.Rank <= rank || d.Id == id).ToList();
        var at = open.FindIndex(d => d.Id == Of(id).Id);
        return open[(at + Math.Sign(dir) + open.Count) % open.Count].Id;
    }

    /// <summary>The next one a tour opens, or null when they're all open.</summary>
    public static BoardDesign? NextAfter(int rank) => All.Where(d => d.Rank > rank).MinBy(d => d.Rank);

    /// <summary>What reaching this rank opens, or null.</summary>
    public static BoardDesign? OpenedAt(int rank) => rank == 0 ? null : All.FirstOrDefault(d => d.Rank == rank);
}
