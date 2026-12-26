using System;
using System.Linq;
using Riffover.Game;
using Riffover.Online;
using Xunit;

namespace Riffover.Tests;

/// <summary>The same answers as web/tests/weekly.test.ts: change one and the game and the site disagree.</summary>
public class WeeklySongTests
{
    private static readonly string[] Ids = { "a", "b", "c", "d", "e" };
    private static readonly DateTime Monday = new(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void The_week_starts_on_Monday()
    {
        Assert.Equal(Monday, WeeklySong.WeekStart(Monday));
        Assert.Equal(Monday, WeeklySong.WeekStart(Monday.AddDays(7).AddSeconds(-1)));
        Assert.Equal(Monday.AddDays(-7), WeeklySong.WeekStart(Monday.AddSeconds(-1)));
    }

    [Fact]
    public void It_is_the_song_the_site_picks()
    {
        Assert.Equal(new[] { "b", "e", "d", "b" }, Enumerable.Range(0, 4).Select(n => WeeklySong.Pick(Monday.AddDays(n * 7), Ids)));
        Assert.Equal("b", WeeklySong.Pick(Monday.AddDays(6.9), Ids.Reverse()));
    }

    [Fact]
    public void A_tiny_catalog_still_works()
    {
        Assert.Null(WeeklySong.Pick(Monday, Array.Empty<string>()));
        Assert.Equal("only", WeeklySong.Pick(Monday, new[] { "only" }));
    }

    [Fact]
    public void It_says_how_long_is_left()
    {
        Assert.Equal("7 DAYS LEFT", WeeklySong.Left(Monday));
        Assert.Equal("LAST DAY", WeeklySong.Left(Monday.AddDays(6.5)));
    }

    [Fact]
    public void The_leader_is_read_only_for_the_song_asked_about()
    {
        const string json = """{"song":{"ref":"official:x"},"items":[{"rank":1,"score":183765,"chart":{"instrument":"guitar","difficulty":"expert"},"player":{"username":"sam","display_name":"Sam"}}]}""";
        Assert.Equal(("Sam", 183765, "guitar", "expert"), WeeklyLeader.Parse(json, "official:x"));
        Assert.Null(WeeklyLeader.Parse(json, "official:y"));
        Assert.Null(WeeklyLeader.Parse("""{"song":{"ref":"official:x"},"items":[]}""", "official:x"));
        Assert.Null(WeeklyLeader.Parse("<html>", "official:x"));
    }
}
