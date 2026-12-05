using System.Net;
using System.Text.Json;
using Riffover.Discover;
using static Riffover.Tests.Discover.ProtocolFixtures;

namespace Riffover.Tests.Discover;

public sealed class DiscoverHubTests : IDisposable
{
    private readonly string _cache = Directory.CreateTempSubdirectory("riffover-hub-").FullName;

    public void Dispose() => Directory.Delete(_cache, true);

    private static readonly SourceConfig Official = SourceList.Official();
    private static readonly SourceConfig Other = new() { Url = "https://other.example.com", Name = "Other" };

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(done());
    }

    private static string Browse(params object[] items) => JsonSerializer.Serialize(new { rows = new[] { new { id = "new", title = "New", items } } });

    [Fact]
    public async Task One_broken_source_never_breaks_the_others_and_the_last_rows_are_kept()
    {
        var officialUp = true;
        FakeHandler handler = new(r =>
        {
            var u = r.RequestUri!;
            if (u.Host == "api.riffover.com" && !officialUp)
            {
                return Task.FromResult(FakeHandler.Json("{}", HttpStatusCode.BadGateway));
            }

            return Task.FromResult(FakeHandler.Json(u.AbsolutePath.EndsWith("/browse")
                ? Browse(Song(u.Host == "api.riffover.com" ? "r1" : "o1", u.Host == "api.riffover.com" ? "Riff Song" : "Other Song"))
                : Manifest(u.Host == "api.riffover.com" ? "Riffover" : "Other")));
        });
        using (var hub = new DiscoverHub(new SourceClient("t", handler), _cache))
        {
            hub.SetSources(new[] { Official, Other });
            hub.RefreshBrowse(force: true);
            await Until(() => !hub.Loading);
            Assert.Equal(2, hub.Rows().Single().Items.Count);
            Assert.False(hub.OfficialUnreachable);
        }

        // Next session, Riffover is down: its saved row still shows, marked, and the other source works.
        officialUp = false;
        using var hub2 = new DiscoverHub(new SourceClient("t", handler), _cache);
        hub2.SetSources(new[] { Official, Other });
        Assert.Equal(2, hub2.Rows().Single().Items.Count); // from the saved copies, before any network
        hub2.RefreshBrowse(force: true);
        await Until(() => !hub2.Loading);
        Assert.True(hub2.OfficialUnreachable);
        Assert.True(hub2.StatusOf(Official.Url)!.ShowingSaved);
        Assert.Equal(SourceHealth.Ok, hub2.StatusOf(Other.Url)!.Health);
        Assert.Equal(2, hub2.Rows().Single().Items.Count);
    }

    [Fact]
    public async Task Searches_merge_across_sources_and_skip_failures()
    {
        FakeHandler handler = new(r => Task.FromResult(r.RequestUri!.Host == "other.example.com"
            ? FakeHandler.Json("{}", HttpStatusCode.InternalServerError)
            : FakeHandler.Json(Page(Song("1", "Found It")))));
        using var hub = new DiscoverHub(new SourceClient("t", handler), _cache);
        hub.SetSources(new[] { Official, Other });
        hub.Search("found");
        await Until(() => hub.SearchResults("found") is { Pending: false });
        Assert.Equal("Found It", hub.SearchResults("found")!.Value.Items.Single().First.Result.Title);
    }

    [Fact]
    public async Task Matches_drop_results_more_than_two_seconds_off()
    {
        FakeHandler handler = new(r => Task.FromResult(FakeHandler.Json(r.RequestUri!.AbsolutePath.EndsWith("/match")
            ? Page(Song("near", durationSec: 201.5), Song("far", durationSec: 210))
            : r.RequestUri!.AbsolutePath.EndsWith("/browse") ? Browse(Song("x")) : Manifest())));
        using var hub = new DiscoverHub(new SourceClient("t", handler), _cache);
        hub.SetSources(new[] { Official });
        hub.RefreshBrowse(force: true);
        await Until(() => !hub.Loading);
        var offers = await hub.MatchAsync("Band", "Song", 200, "", CancellationToken.None);
        Assert.Equal(new[] { "near" }, offers.Select(o => o.Result.Id));
    }

    [Fact]
    public void Disabled_sources_are_off_and_not_asked()
    {
        var handler = new FakeHandler(_ => Task.FromResult(FakeHandler.Json(Manifest())));
        using var hub = new DiscoverHub(new SourceClient("t", handler), _cache);
        hub.SetSources(new[] { new SourceConfig { Url = Official.Url, Official = true, Enabled = false } });
        hub.RefreshBrowse(force: true);
        hub.Search("x");
        Assert.Equal(SourceHealth.Off, hub.Statuses.Single().Health);
        Assert.Empty(handler.Requests);
    }
}
