using System.Collections.Generic;
using System.IO;
using System.Linq;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class BoardDesignsTests
{
    [Fact]
    public void Only_open_ones_come_round()
    {
        var seen = new List<string>();
        for (var id = "stage"; !seen.Contains(id); id = BoardDesigns.Step(id, 1, rank: 1))
        {
            seen.Add(id);
        }

        Assert.Equal(new[] { "stage", "fretboard", "carbon", "checkers" }, seen);
        Assert.Equal("checkers", BoardDesigns.Step("stage", -1, 1));
        Assert.Equal("neon", BoardDesigns.NextAfter(1)!.Id);
        Assert.Null(BoardDesigns.NextAfter(Tour.Ranks.Length - 1));
    }

    [Fact]
    public void Every_rank_that_opens_one_exists_and_ids_are_their_own()
    {
        Assert.All(BoardDesigns.All, d => Assert.InRange(d.Rank, 0, Tour.Ranks.Length - 1));
        Assert.Equal(BoardDesigns.All.Count, BoardDesigns.All.Select(d => d.Id).Distinct().Count());
    }

    [Fact]
    public void A_design_nobody_knows_is_the_standard_one()
    {
        Assert.Equal("stage", PlayerLook.Seats(new() { new PlayerLook { Board = "???" } }, 1)[0].Board);
        Assert.Equal(0, BoardDesigns.IndexOf("???"));
    }
}
