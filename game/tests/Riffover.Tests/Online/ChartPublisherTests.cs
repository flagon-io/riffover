using System.Net;
using System.Text;
using System.Text.Json;
using Riffover.Charts;
using Riffover.Explore;
using Riffover.Online;
using static Riffover.Tests.Explore.ProtocolFixtures;

namespace Riffover.Tests.Online;

/// <summary>
/// PUBLISH: what goes up (the chart and song.ini of one version, never audio, never an AUTO CHART), how answers are
/// read (published, refused, unreachable, an old token's scope), which version is published and which is newer, and
/// UPDATE AVAILABLE for charts got from Explore.
/// </summary>
public sealed class ChartPublisherTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "riffover-publish-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _now = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    public ChartPublisherTests()
    {
        Directory.CreateDirectory(_dir);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private ChartVersion Keep(string notes, string how)
    {
        System.IO.File.WriteAllText(Path.Combine(_dir, "notes.mid"), notes);
        System.IO.File.WriteAllText(Path.Combine(_dir, "song.ini"), "[song]\nname = Sample Song\nriffover_origin = authored\n");
        return ChartVersions.SaveCurrent(_dir, how)!;
    }

    private MemoryTokenStore SignedIn()
    {
        var store = new MemoryTokenStore();
        store.Save(new AccountTokens { AccessToken = "rva_1", RefreshToken = "rvr_1", AccessExpiresAt = _now.AddHours(1), Username = "sample-player", DisplayName = "Sample Player" });
        return store;
    }

    private (ChartPublisher Publisher, FakeHttp Http) Make(Func<FakeHttp.Seen, HttpResponseMessage> answer)
    {
        var http = new FakeHttp(answer);
        var account = new AccountClient(new HttpClient(http), "https://api.example.com", SignedIn(), now: () => _now);
        return (new ChartPublisher(account), http);
    }

    private const string Answer = """{"id":"6f1c0000-0000-4000-8000-000000000001","track_key":"band|song|200","title":"Song","artist":"Band","status":"pending","reject_reason":null,"version":2,"version_sha256":"ab","how":"take","revision":1,"published_at":"2026-12-05T12:00:00Z","updated_at":"2026-12-05T12:00:00Z","url":"https://www.example.com/explore/6f1c","changed":true,"previous_version":null}""";

    [Fact]
    public void Only_versions_people_made_can_be_published()
    {
        Assert.True(PublishRequest.Publishable(VersionHow.Take));
        Assert.True(PublishRequest.Publishable(VersionHow.Edit));
        Assert.False(PublishRequest.Publishable(VersionHow.HandMade)); // a chart that came with a download: someone else's
        Assert.False(PublishRequest.Publishable(VersionHow.AutoChart));
        var auto = Keep("auto notes", VersionHow.AutoChart);
        Assert.Null(PublishRequest.From(auto, "band|song|200", "Song", "Band", 200, out var why));
        Assert.Contains("AUTO CHART", why);
        Assert.Contains("someone else", PublishRequest.WhyNot(Keep("downloaded", VersionHow.HandMade)));
    }

    [Fact]
    public void An_edit_of_a_chart_someone_else_shared_isnt_the_players_to_publish()
    {
        System.IO.File.WriteAllText(Path.Combine(_dir, "notes.mid"), "edited catalog chart");
        System.IO.File.WriteAllText(Path.Combine(_dir, "song.ini"), "[song]\nname = Song\nriffover_origin = authored\nriffover_listing = muldjord-armygeddon\n");
        var edit = ChartVersions.SaveCurrent(_dir, VersionHow.Edit)!;
        Assert.Contains("someone else shared", PublishRequest.WhyNot(edit));
        Assert.Equal("", PublishRequest.WhyNot(Keep("my own take", VersionHow.Take)));
    }

    [Fact]
    public void A_request_carries_the_versions_chart_and_song_ini_and_nothing_else()
    {
        var take = Keep("take notes", VersionHow.Take);
        System.IO.File.WriteAllText(Path.Combine(_dir, "song.ogg"), "audio never goes up");
        var req = PublishRequest.From(take, "band|song|200", "Song", "Band", 200.25, out _)!;
        using var doc = JsonDocument.Parse(req.ToJson());
        var r = doc.RootElement;
        Assert.Equal("band|song|200", r.GetProperty("track_key").GetString());
        Assert.Equal(take.Number, r.GetProperty("version").GetInt32());
        Assert.Equal(take.Sha256, r.GetProperty("version_sha256").GetString());
        Assert.Equal("take", r.GetProperty("how").GetString());
        Assert.True(r.GetProperty("rights_confirmed").GetBoolean());
        Assert.Equal("mid", r.GetProperty("chart").GetProperty("format").GetString());
        Assert.Equal("take notes", Encoding.UTF8.GetString(Convert.FromBase64String(r.GetProperty("chart").GetProperty("data").GetString()!)));
        Assert.Contains("riffover_origin", Encoding.UTF8.GetString(Convert.FromBase64String(r.GetProperty("ini").GetProperty("data").GetString()!)));
        Assert.Equal(new[] { "artist", "chart", "duration_sec", "how", "ini", "rights_confirmed", "title", "track_key", "version", "version_sha256" },
            r.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Publishing_reads_the_listing_back()
    {
        var (publisher, http) = Make(_ => FakeHttp.Json(HttpStatusCode.Created, Answer));
        var req = PublishRequest.From(Keep("take", VersionHow.Take), "band|song|200", "Song", "Band", 200, out _)!;
        var r = await publisher.PublishAsync(req, CancellationToken.None);
        Assert.Equal(PublishOutcome.Ok, r.Outcome);
        Assert.True(r.Created);
        Assert.True(r.Changed);
        Assert.True(r.Chart!.Pending);
        Assert.Equal("band|song|200", r.Chart.TrackKey);
        Assert.Equal(HttpMethod.Post, http.Requests[0].Method);
        Assert.Equal("/me/charts", http.Requests[0].Path);
        Assert.Equal("rva_1", http.Requests[0].Bearer);
    }

    [Fact]
    public async Task Refusals_say_why_and_trouble_is_unreachable()
    {
        var req = PublishRequest.From(Keep("take", VersionHow.Take), "band|song|200", "Song", "Band", 200, out _)!;
        var (refusing, _) = Make(_ => FakeHttp.Json(HttpStatusCode.UnprocessableEntity, """{"message":"AUTO CHART versions stay private."}"""));
        var refused = await refusing.PublishAsync(req, CancellationToken.None);
        Assert.Equal(PublishOutcome.Refused, refused.Outcome);
        Assert.Equal("AUTO CHART versions stay private.", refused.Message);

        var (broken, _) = Make(_ => FakeHttp.Json(HttpStatusCode.BadGateway, "{}"));
        Assert.Equal(PublishOutcome.Unreachable, (await broken.PublishAsync(req, CancellationToken.None)).Outcome);

        var (offline, _) = Make(_ => throw new HttpRequestException("no route to host"));
        Assert.Equal(PublishOutcome.Unreachable, (await offline.PublishAsync(req, CancellationToken.None)).Outcome);
        Assert.Null(await offline.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_token_from_before_charts_write_refreshes_once_and_tries_again()
    {
        var calls = 0;
        var (publisher, http) = Make(seen =>
        {
            if (seen.Path == "/devices/tokens")
            {
                return FakeHttp.Tokens("rva_2", "rvr_2");
            }

            return ++calls == 1 ? FakeHttp.Error(HttpStatusCode.Forbidden, "needs charts:write") : FakeHttp.Json(HttpStatusCode.OK, $$"""{"charts":[{{Answer}}]}""");
        });
        var list = await publisher.ListAsync(CancellationToken.None);
        Assert.Single(list!);
        Assert.Equal("rva_2", http.Requests.Last().Bearer);
    }

    [Fact]
    public void Versions_newer_than_the_published_one_are_found_and_auto_charts_never_count()
    {
        var v1 = Keep("one", VersionHow.Take);
        var v2 = Keep("two", VersionHow.AutoChart);
        var published = new PublishedChart { Id = "x", TrackKey = "k", Version = v1.Number, VersionSha256 = v1.Sha256, Status = "approved" };
        var versions = ChartVersions.List(_dir);
        Assert.Equal(v1.Number, PublishState.PublishedNumber(published, versions));
        Assert.Null(PublishState.NewerThanPublished(published, versions)); // version 2 is an AUTO CHART
        var v3 = Keep("three", VersionHow.Edit);
        Assert.Equal(v3.Number, PublishState.NewerThanPublished(published, ChartVersions.List(_dir))!.Number);
        Assert.Null(PublishState.NewerThanPublished(null, versions));
        Assert.NotEqual(v2.Number, v3.Number);
    }

    [Fact]
    public void The_published_list_belongs_to_the_account_that_published()
    {
        var path = Path.Combine(_dir, "published.json");
        var store = new PublishedStore(path);
        store.Put("sample-player", new PublishedChart { Id = "a", TrackKey = "k", Version = 3 });
        Assert.Equal(3, new PublishedStore(path).For("sample-player", "k")!.Version);
        Assert.Null(new PublishedStore(path).For("someone-else", "k"));
        store.Remove("a");
        Assert.Null(new PublishedStore(path).For("sample-player", "k"));
    }

    [Fact]
    public void An_installed_chart_has_an_update_when_its_listing_has_a_different_chart()
    {
        const string old = "1111111111111111111111111111111111111111111111111111111111111111";
        const string next = "2222222222222222222222222222222222222222222222222222222222222222";
        SourceResult Result(string sha, int? version)
        {
            var json = JsonSerializer.Serialize(new { items = new[] { new { id = "abc", title = "Song", artist = "Band", durationSec = 200, version, license = new { id = "chart-only" }, files = new[] { File("chart", "mid", sha: sha) } } }, next = (string?)null });
            return SourceProtocol.ParsePage(json, false).Items[0];
        }

        var rec = new InstallRecord { InstallId = "s1-abc", ResultId = "abc", ChartSha256 = old, Version = 3 };
        Assert.False(ExploreInstaller.HasUpdate(rec, Result(old, 3)));
        Assert.True(ExploreInstaller.HasUpdate(rec, Result(next, 5)));
        Assert.Equal("V3 → V5", ExploreInstaller.VersionStep(rec, Result(next, 5)));
        Assert.Equal(5, Result(next, 5).Song.Version);
        Assert.Null(Result(next, -1).Song.Version);
        // Installed before the chart's sha256 was kept: can't tell, so never says so.
        Assert.False(ExploreInstaller.HasUpdate(new InstallRecord { ResultId = "abc" }, Result(next, 5)));
    }
}
