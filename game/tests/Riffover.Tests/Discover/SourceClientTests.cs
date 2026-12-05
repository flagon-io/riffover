using System.Net;
using System.Security.Cryptography;
using Riffover.Discover;
using static Riffover.Tests.Discover.ProtocolFixtures;

namespace Riffover.Tests.Discover;

/// <summary>A handler that answers from a function, so the client's rules run without a network.</summary>
internal sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
{
    public FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : this((r, _) => answer(r))
    {
    }

    public List<string> Requests { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        lock (Requests)
        {
            Requests.Add(request.RequestUri!.ToString());
        }

        return answer(request, token);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
}

public sealed class SourceClientTests
{
    private static readonly SourceConfig Src = new() { Url = "https://charts.example.com/api", Name = "Example" };

    [Fact]
    public async Task Fetches_and_parses_with_the_right_requests()
    {
        var handler = new FakeHandler(r => Task.FromResult(FakeHandler.Json(r.RequestUri!.AbsolutePath.EndsWith("/songs") ? Page(Song("a")) : Manifest())));
        using var client = new SourceClient("Riffover/test", handler);
        var m = await client.ManifestAsync(Src, CancellationToken.None);
        var page = await client.SearchAsync(Src, "ac/dc", "chart", CancellationToken.None);
        Assert.Equal("Example Charts", m.Name);
        Assert.Single(page.Items);
        Assert.Equal("https://charts.example.com/api/songs?q=ac%2Fdc&delivers=chart&limit=25", handler.Requests[1]);
    }

    [Fact]
    public async Task Refuses_answers_over_the_size_limit()
    {
        var huge = Manifest().Replace("\"Charts\"", $"\"{new string('x', SourceProtocol.MaxManifestBytes)}\"");
        using var client = new SourceClient("t", new FakeHandler(_ => Task.FromResult(FakeHandler.Json(huge))));
        var ex = await Assert.ThrowsAsync<SourceException>(() => client.ManifestAsync(Src, CancellationToken.None));
        Assert.Contains("too large", ex.Message);
    }

    [Fact]
    public async Task Error_statuses_are_source_errors()
    {
        using var client = new SourceClient("t", new FakeHandler(_ => Task.FromResult(FakeHandler.Json("{}", HttpStatusCode.ServiceUnavailable))));
        var ex = await Assert.ThrowsAsync<SourceException>(() => client.BrowseAsync(Src, CancellationToken.None));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.Status);
    }

    [Fact]
    public async Task Follows_https_redirects_but_never_to_http_or_local()
    {
        var handler = new FakeHandler(r =>
        {
            var path = r.RequestUri!.AbsolutePath;
            var res = path switch
            {
                "/api" => Redirect("https://other.example.com/moved"),
                "/moved" => FakeHandler.Json(Manifest()),
                "/api/browse" => Redirect("http://charts.example.com/plain"),
                "/api/suggest" => Redirect("https://127.0.0.1/inside"),
                _ => FakeHandler.Json("{}", HttpStatusCode.NotFound),
            };
            return Task.FromResult(res);
        });
        using var client = new SourceClient("t", handler);
        Assert.Equal("Example Charts", (await client.ManifestAsync(Src, CancellationToken.None)).Name);
        await Assert.ThrowsAsync<SourceException>(() => client.BrowseAsync(Src, CancellationToken.None));
        await Assert.ThrowsAsync<SourceException>(() => client.SuggestAsync(Src, "ab", CancellationToken.None));
        Assert.DoesNotContain(handler.Requests, u => u.StartsWith("http://") || u.Contains("127.0.0.1"));
    }

    [Fact]
    public void Gives_a_source_five_seconds_by_default()
    {
        using var client = new SourceClient("t", new FakeHandler(_ => Task.FromResult(FakeHandler.Json(Manifest()))));
        Assert.Equal(TimeSpan.FromSeconds(5), client.RequestTimeout);
    }

    [Fact]
    public async Task Gives_up_on_a_source_that_doesnt_answer_in_time()
    {
        // A short timeout keeps this quick and independent of how busy the machine is.
        using var client = new SourceClient("t", new FakeHandler(async (r, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return FakeHandler.Json(Manifest());
        })) { RequestTimeout = TimeSpan.FromMilliseconds(200) };
        var ex = await Assert.ThrowsAsync<SourceException>(() => client.ManifestAsync(Src, CancellationToken.None));
        Assert.Contains("didn't answer within 0.2 seconds", ex.Message);
    }

    [Fact]
    public async Task Downloads_are_checked_against_size_and_sha256()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("{\"version\":2}");
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        using var client = new SourceClient("t", new FakeHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) })));
        var dir = Directory.CreateTempSubdirectory("riffover-dl-").FullName;
        try
        {
            var dest = Path.Combine(dir, "chart.json");
            await client.DownloadAsync(false, "https://cdn.example.com/c", bytes.Length, sha, dest, null, CancellationToken.None);
            Assert.True(System.IO.File.Exists(dest));

            var wrong = Path.Combine(dir, "wrong.json");
            await Assert.ThrowsAsync<InvalidDataException>(() => client.DownloadAsync(false, "https://cdn.example.com/c", bytes.Length, Sha, wrong, null, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidDataException>(() => client.DownloadAsync(false, "https://cdn.example.com/c", bytes.Length - 1, sha, wrong, null, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidDataException>(() => client.DownloadAsync(false, "https://cdn.example.com/c", bytes.Length + 5, sha, wrong, null, CancellationToken.None));
            await Assert.ThrowsAsync<SourceException>(() => client.DownloadAsync(false, "http://cdn.example.com/c", bytes.Length, sha, wrong, null, CancellationToken.None));
            Assert.Equal(new[] { "chart.json" }, Directory.GetFiles(dir).Select(Path.GetFileName));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static HttpResponseMessage Redirect(string to) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(to) } };
}
