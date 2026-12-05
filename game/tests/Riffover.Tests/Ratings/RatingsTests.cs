using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Riffover.Discover;
using Riffover.Online;
using RatingMath = Riffover.Online.Ratings;
using Riffover.Tests.Online;
using static Riffover.Tests.Discover.ProtocolFixtures;

namespace Riffover.Tests.Ratings;

/// <summary>Chart ratings: the ranking, the label, reading them from sources, and voting against the API.</summary>
public class RatingsTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void No_votes_rank_zero_and_have_no_label()
    {
        Assert.Equal(0, RatingMath.Rank(0, 0));
        Assert.Equal("", RatingMath.Label(0, 0));
    }

    [Fact]
    public void Many_votes_outrank_a_few_perfect_ones()
    {
        // Two votes, both up, are less sure than two hundred at 95%.
        Assert.True(RatingMath.Rank(190, 10) > RatingMath.Rank(2, 0));
        Assert.True(RatingMath.Rank(2, 0) > RatingMath.Rank(1, 1));
        Assert.True(RatingMath.Rank(50, 50) < RatingMath.Rank(80, 20));
        Assert.InRange(RatingMath.Rank(1_000_000, 0), 0.99, 1.0);
    }

    [Fact]
    public void Label_is_the_share_and_the_count()
    {
        Assert.Equal("94% ▲ · 210", RatingMath.Label(197, 13));
        Assert.Equal("0% ▲ · 1", RatingMath.Label(0, 1));
        Assert.Equal("100% ▲ · 1,200", RatingMath.Label(1200, 0));
    }

    [Theory]
    [InlineData("official:free-song", true)]
    [InlineData("community:4f8b1f4e-3c2a-4a7e-9b1d-0d6a8f1e2c3b", true)]
    [InlineData("imported", false)]
    [InlineData("learned", false)]
    [InlineData("", false)]
    public void Only_riffovers_own_listings_take_votes(string source, bool rateable) =>
        Assert.Equal(rateable, RatingMath.Rateable(source));

    private static string WithRating(object song, object? rating)
    {
        var node = JsonSerializer.SerializeToNode(song)!.AsObject();
        node["rating"] = rating == null ? null : JsonSerializer.SerializeToNode(rating);
        return Page(node);
    }

    [Fact]
    public void Sources_ratings_are_read_and_bad_ones_dropped()
    {
        Assert.Equal(12, SourceProtocol.ParsePage(WithRating(Song("a"), new { up = 12, down = 3 }), false).Items[0].Song.Rating!.Up);
        Assert.Null(SourceProtocol.ParsePage(WithRating(Song("b"), new { up = -4, down = 3 }), false).Items[0].Song.Rating);
        Assert.Null(SourceProtocol.ParsePage(WithRating(Song("c"), new { up = 0, down = 0 }), false).Items[0].Song.Rating);
        Assert.Null(SourceProtocol.ParsePage(WithRating(Song("d"), null), false).Items[0].Song.Rating);
    }

    private static AccountClient Account(FakeHttp http, bool signedIn = true)
    {
        var store = new MemoryTokenStore();
        if (signedIn)
        {
            store.Save(new AccountTokens { AccessToken = "rva_1", RefreshToken = "rvr_1", AccessExpiresAt = Now.AddHours(1), Username = "sample-player" });
        }

        return new AccountClient(new HttpClient(http), "https://api.example.com", store, now: () => Now);
    }

    [Fact]
    public async Task Voting_puts_the_vote_and_reads_the_counts()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{"id":"official:free-song","up":5,"down":1,"vote":"up"}"""));
        var (outcome, state) = await RatingMath.SetAsync(Account(http), "official:free-song", Vote.Up, CancellationToken.None);
        Assert.Equal(RateOutcome.Ok, outcome);
        Assert.Equal(new RatingState(5, 1, Vote.Up), state);
        var seen = Assert.Single(http.Requests);
        Assert.Equal(HttpMethod.Put, seen.Method);
        Assert.Equal("/explore/official%3Afree-song/rating", seen.Path);
        Assert.Equal("rva_1", seen.Bearer);
        Assert.Equal("""{"vote":"up"}""", Encoding.UTF8.GetString(seen.Body));
    }

    [Fact]
    public async Task Taking_a_vote_back_deletes_it()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{"id":"official:free-song","up":4,"down":1,"vote":null}"""));
        var (outcome, state) = await RatingMath.SetAsync(Account(http), "official:free-song", Vote.None, CancellationToken.None);
        Assert.Equal(RateOutcome.Ok, outcome);
        Assert.Equal(Vote.None, state!.Mine);
        Assert.Equal(HttpMethod.Delete, http.Requests[0].Method);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, RateOutcome.NeedsRun)]
    [InlineData(HttpStatusCode.NotFound, RateOutcome.Failed)]
    [InlineData(HttpStatusCode.UnprocessableEntity, RateOutcome.Failed)]
    [InlineData(HttpStatusCode.TooManyRequests, RateOutcome.Offline)]
    [InlineData(HttpStatusCode.BadGateway, RateOutcome.Offline)]
    public async Task Refusals_say_why(HttpStatusCode code, RateOutcome expected)
    {
        var http = new FakeHttp(_ => FakeHttp.Error(code, "finish_a_run"));
        Assert.Equal(expected, (await RatingMath.SetAsync(Account(http), "official:free-song", Vote.Down, CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task Signed_out_never_calls_riffover()
    {
        var http = new FakeHttp(_ => throw new InvalidOperationException("no request expected"));
        Assert.Equal(RateOutcome.SignedOut, (await RatingMath.SetAsync(Account(http, signedIn: false), "official:free-song", Vote.Up, CancellationToken.None)).Outcome);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Unreachable_is_offline_so_the_vote_waits()
    {
        var http = new FakeHttp(_ => throw new HttpRequestException("down"));
        Assert.Equal(RateOutcome.Offline, (await RatingMath.SetAsync(Account(http), "official:free-song", Vote.Up, CancellationToken.None)).Outcome);
        Assert.Null(await RatingMath.GetAsync(Account(http), "official:free-song", CancellationToken.None));
    }

    [Fact]
    public async Task Reading_gets_the_counts_and_the_players_vote()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """{"id":"community:x","up":7,"down":2,"vote":"down"}"""));
        Assert.Equal(new RatingState(7, 2, Vote.Down), await RatingMath.GetAsync(Account(http), "community:x", CancellationToken.None));
        Assert.Equal(HttpMethod.Get, http.Requests[0].Method);
    }
}
