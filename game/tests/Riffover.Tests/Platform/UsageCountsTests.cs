using System.Net;
using Riffover.Platform;

namespace Riffover.Tests.Platform;

public sealed class UsageCountsTests
{
    [Theory]
    [InlineData("", "2026-12-30", "day,week,month")] // never counted
    [InlineData("garbage", "2026-12-30", "day,week,month")] // a hand-edited settings file
    [InlineData("2026-12-30", "2026-12-30", "")]
    [InlineData("2026-12-29", "2026-12-30", "day")]
    [InlineData("2026-12-27", "2026-12-28", "day,week")] // Sunday to Monday
    [InlineData("2026-12-31", "2027-01-01", "day,month")] // a new year in the middle of a week
    [InlineData("2026-11-30", "2026-12-01", "day,month")]
    [InlineData("2025-12-30", "2026-12-30", "day,week,month")] // the same month, a year on
    [InlineData("2030-01-01", "2026-12-30", "day,week,month")] // the clock was wrong once
    public void Says_what_today_is_the_first_of(string last, string today, string first) =>
        Assert.Equal(first, string.Join(",", UsageCounts.FirstOf(last, DateOnly.Parse(today))));

    [Theory]
    [InlineData(true, "", UsageCounts.DefaultUrl)]
    [InlineData(false, "", null)] // a build made by hand
    [InlineData(true, "0", null)]
    [InlineData(false, "http://localhost:8787/", "http://localhost:8787/")]
    public void Only_published_builds_send(bool published, string setting, string? url) => Assert.Equal(url, UsageCounts.UrlFor(published, setting));

    [Fact]
    public void Sends_these_four_things_and_nothing_else() =>
        Assert.Equal("""{"event":"played","build":46,"os":"windows","first":["day","week"]}""",
            UsageCounts.Body(UsageCounts.Played, 46, "windows", ["day", "week"]));

    [Theory]
    [InlineData(HttpStatusCode.NoContent, true)]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    public async Task Counts_only_what_arrived(HttpStatusCode status, bool counted)
    {
        using var http = new HttpClient(new Fake(() => new HttpResponseMessage(status)));
        Assert.Equal(counted, await UsageCounts.SendAsync(http, UsageCounts.DefaultUrl, "{}"));
    }

    [Fact]
    public async Task Offline_is_no_trouble()
    {
        using var http = new HttpClient(new Fake(() => throw new HttpRequestException("no network")));
        Assert.False(await UsageCounts.SendAsync(http, UsageCounts.DefaultUrl, "{}"));
        Assert.False(await UsageCounts.SendAsync(http, "not an address", "{}"));
    }

    private sealed class Fake(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(answer());
    }
}
