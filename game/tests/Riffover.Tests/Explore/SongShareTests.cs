using System.Net;
using Riffover.Explore;

namespace Riffover.Tests.Explore;

public sealed class SongShareTests
{
    [Theory]
    [InlineData("3DCH-MPMW")]
    [InlineData("3dch-mpmw")]
    [InlineData(" 3DCH MPMW ")]
    [InlineData("3DCHMPMW")]
    [InlineData("https://rooms.riffover.com/shares/3DCHMPMW")]
    [InlineData("https://rooms.riffover.com/shares/3dch-mpmw/")]
    public void Codes_are_read_however_they_are_typed_or_pasted(string text)
    {
        Assert.True(SongShare.TryCode(text, out var code));
        Assert.Equal("3DCHMPMW", code);
        Assert.Equal("3DCH-MPMW", SongShare.Display(code));
        Assert.Equal("https://rooms.riffover.com/shares/3DCHMPMW", SongShare.UrlOf(code, SongShare.DefaultRelay));
    }

    [Theory]
    [InlineData("")]
    [InlineData("3DCH-MPM")] // too short
    [InlineData("3DCH-MPMWX")] // too long
    [InlineData("0DCH-MPMW")] // 0 isn't in the alphabet (nor O, 1, I, L)
    [InlineData("ODCH-MPMW")]
    [InlineData("https://charts.example.com")]
    public void Anything_else_is_not_a_code(string text) => Assert.False(SongShare.TryCode(text, out _));

    [Fact]
    public void A_share_address_gives_its_code()
    {
        Assert.True(SongShare.IsShareUrl("https://rooms.riffover.com/shares/K7Q2MXW4", out var code, SongShare.DefaultRelay));
        Assert.Equal("K7Q2MXW4", code);
        Assert.False(SongShare.IsShareUrl("https://charts.example.com/K7Q2MXW4", out _, SongShare.DefaultRelay));
    }

    [Fact]
    public void Reads_the_relays_status()
    {
        var s = SongShare.ParseStatus("""{"code":"K7Q2MXW4","online":false,"name":"Sam's songs","songs":86,"last_seen_at":"2026-12-07T10:00:00.000Z"}""")!;
        Assert.Equal(new ShareStatus("K7Q2MXW4", false, "Sam's songs", 86, new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc)), s);
        Assert.False(s.NeverSeen);
        Assert.True(SongShare.ParseStatus("""{"code":"ABCDEFGH","online":false,"name":null,"songs":0,"last_seen_at":null}""")!.NeverSeen);
        Assert.Null(SongShare.ParseStatus("""{"message":"There's no share with that code."}"""));
        Assert.Null(SongShare.ParseStatus("not json"));
    }

    [Fact]
    public void Reads_who_you_follow_that_shares()
    {
        var people = SongShare.ParseFollowing("""
            {"items":[
              {"username":"sam","display_name":"Sam","avatar_url":null,"friend":true,"since":"2026-12-01T00:00:00Z","url":"https://riffover.com/u/sam",
               "share":{"name":"Sam's songs","url":"https://rooms.riffover.com/shares/K7Q2MXW4","code":"K7Q2MXW4","display_code":"K7Q2-MXW4"}},
              {"username":"broken","share":{"code":"nope"}},
              {"username":"nameless","display_name":"","friend":false,"share":{"url":"javascript:alert(1)","code":"ABCDEFGH"}}
            ]}
            """);
        Assert.Equal(2, people.Count);
        Assert.Equal(new FollowedShare("sam", "Sam", true, "Sam's songs", "https://rooms.riffover.com/shares/K7Q2MXW4", "K7Q2MXW4"), people[0]);
        // A bad address is replaced by the relay's own; a missing name gets one.
        Assert.Equal("https://rooms.riffover.com/shares/ABCDEFGH", people[1].Url);
        Assert.Equal("nameless's songs", people[1].Name);
        Assert.Empty(SongShare.ParseFollowing("{}"));
    }

    [Fact]
    public void Says_when_a_share_was_last_seen()
    {
        var now = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal("NEVER ONLINE", SongShare.Seen(null, now));
        Assert.Equal("SEEN JUST NOW", SongShare.Seen(now.AddSeconds(-20), now));
        Assert.Equal("SEEN 5 MIN AGO", SongShare.Seen(now.AddMinutes(-5), now));
        Assert.Equal("SEEN 3 H AGO", SongShare.Seen(now.AddHours(-3), now));
        Assert.Equal("SEEN YESTERDAY", SongShare.Seen(now.AddHours(-30), now));
        Assert.Equal("SEEN 4 DAYS AGO", SongShare.Seen(now.AddDays(-4), now));
        Assert.StartsWith("SEEN ", SongShare.Seen(now.AddDays(-40), now));
    }

    [Fact]
    public async Task An_offline_share_says_so_with_when_it_was_last_seen()
    {
        var body = """{"message":"Sam's songs are offline right now.","code":"share_offline","name":"Sam's songs","last_seen_at":"2026-12-07T10:00:00.000Z"}""";
        using var client = new SourceClient("t", new FakeHandler(_ => Task.FromResult(FakeHandler.Json(body, HttpStatusCode.ServiceUnavailable))));
        var src = new SourceConfig { Url = "https://rooms.riffover.com/shares/K7Q2MXW4" };
        var ex = await Assert.ThrowsAsync<SourceException>(() => client.ManifestAsync(src, CancellationToken.None));
        Assert.True(ex.Offline);
        Assert.Equal("Sam's songs", ex.ShareName);
        Assert.Equal(new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc), ex.LastSeen);
        Assert.StartsWith("it's offline right now (seen ", ex.Message);
    }

    [Fact]
    public async Task The_hub_shows_an_offline_share_as_offline_not_broken()
    {
        var body = """{"message":"These songs are offline right now.","code":"share_offline","name":null,"last_seen_at":null}""";
        using var client = new SourceClient("t", new FakeHandler(_ => Task.FromResult(FakeHandler.Json(body, HttpStatusCode.ServiceUnavailable))));
        var dir = Directory.CreateTempSubdirectory("riffover-share-hub-").FullName;
        try
        {
            using var hub = new ExploreHub(client, dir);
            var src = new SourceConfig { Url = "https://rooms.riffover.com/shares/ABCDEFGH", Name = "Sam's songs" };
            hub.SetSources(new[] { src });
            hub.RefreshBrowse(force: true);
            var until = DateTime.UtcNow.AddSeconds(5);
            while (hub.StatusOf(src.Url)?.Health != SourceHealth.Unreachable && DateTime.UtcNow < until)
            {
                await Task.Delay(20);
            }

            var status = hub.StatusOf(src.Url)!;
            Assert.True(status.Offline);
            Assert.Null(status.LastSeen);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
