using Riffover.Game;

namespace Riffover.Tests;

public class HeadToHeadTests
{
    [Fact]
    public void Highest_score_wins_and_leaving_ranks_last()
    {
        var ranked = HeadToHead.Rank(new[] { (Score: 90_000, Left: false), (Score: 120_000, Left: false), (Score: 200_000, Left: true) });
        Assert.Equal(new[] { (1, 1), (0, 2), (2, 3) }, ranked);
        Assert.Equal("SAM WINS!", HeadToHead.Verdict(new[] { ("ALEX", 90_000, false), ("SAM", 120_000, false), ("LEE", 200_000, true) }));
    }

    [Fact]
    public void Equal_scores_share_a_place_and_tie()
    {
        var ranked = HeadToHead.Rank(new[] { (Score: 100, Left: false), (Score: 100, Left: false), (Score: 50, Left: false) });
        Assert.Equal(new[] { 1, 1, 3 }, ranked.Select(r => r.Place));
        Assert.Equal("IT'S A TIE!", HeadToHead.Verdict(new[] { ("A", 100, false), ("B", 100, false) }));
        Assert.Equal("SHOW'S OVER", HeadToHead.Verdict(new[] { ("A", 100, true) }));
        Assert.Equal("2ND", HeadToHead.Place(2));
    }
}
