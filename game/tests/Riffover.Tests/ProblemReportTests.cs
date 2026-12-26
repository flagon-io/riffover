using System.Net;
using System.Text;
using System.Text.Json;
using Riffover.Platform;

namespace Riffover.Tests;

/// <summary>REPORT A PROBLEM: what's sent, where, and what the player hears back.</summary>
public class ProblemReportTests
{
    private const string Dsn = "https://abc123@o1.ingest.example.com/42";

    private static ProblemReport Report(string note = "It broke", params ReportFile[] files) =>
        new("TIMING OR SOUND", note, "riffover-game@0.1.0-dev.27", "dev", new Dictionary<string, string> { ["controllers"] = "1" }, files);

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public HttpRequestMessage? Got;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Got = request;
            return Task.FromResult(answer(request));
        }
    }

    [Fact]
    public void The_dsn_gives_the_address_and_the_key()
    {
        var to = ProblemReport.Endpoint(Dsn)!.Value;
        Assert.Equal("https://o1.ingest.example.com/api/42/envelope/", to.Url.ToString());
        Assert.Equal("abc123", to.Key);
        Assert.Null(ProblemReport.Endpoint(""));
        Assert.Null(ProblemReport.Endpoint("https://example.com/42"));
    }

    [Fact]
    public void The_envelope_is_the_feedback_then_each_file_with_its_length()
    {
        var bytes = Report("Notes are late, très late", new ReportFile("log.txt", "línea\nsecond line")).Envelope(Guid.NewGuid(), DateTimeOffset.UtcNow);
        var at = 0;
        JsonElement Header()
        {
            var end = Array.IndexOf(bytes, (byte)'\n', at);
            var json = JsonDocument.Parse(bytes.AsMemory(at, end - at)).RootElement;
            at = end + 1;
            return json;
        }

        byte[] Body(JsonElement header)
        {
            var n = header.GetProperty("length").GetInt32();
            var body = bytes[at..(at + n)];
            Assert.Equal((byte)'\n', bytes[at + n]); // the length is in bytes, not characters
            at += n + 1;
            return body;
        }

        var id = Header().GetProperty("event_id").GetString();
        var item = Header();
        Assert.Equal("feedback", item.GetProperty("type").GetString());
        var e = JsonDocument.Parse(Body(item)).RootElement;
        Assert.Equal(id, e.GetProperty("event_id").GetString());
        Assert.Equal("[TIMING OR SOUND] Notes are late, très late", e.GetProperty("contexts").GetProperty("feedback").GetProperty("message").GetString());
        Assert.Equal("never", e.GetProperty("sdk").GetProperty("settings").GetProperty("infer_ip").GetString());
        var file = Header();
        Assert.Equal("log.txt", file.GetProperty("filename").GetString());
        Assert.Equal("línea\nsecond line", Encoding.UTF8.GetString(Body(file)));
        Assert.Equal(bytes.Length, at);
    }

    [Fact]
    public void An_empty_note_still_says_what_its_about() => Assert.StartsWith("[TIMING OR SOUND] The player sent this without a note", Report("  ").Message);

    [Fact]
    public void A_long_log_keeps_its_end_from_a_whole_line()
    {
        var log = string.Join('\n', Enumerable.Range(0, 100).Select(i => $"line {i}"));
        var tail = ProblemReport.Tail(log, 50);
        Assert.StartsWith("(start cut)\nline ", tail);
        Assert.EndsWith("line 99", tail);
        Assert.Equal("short", ProblemReport.Tail("short", 50));
    }

    [Fact]
    public void Songs_folders_are_hidden_whichever_way_the_slashes_go()
    {
        var folders = new[] { @"D:\Music\My Songs\", @"C:\" };
        Assert.Equal(@"reading <songs folder>\Pack\Song and <songs folder>/x, C:\Windows",
            ProblemReport.HideFolders(@"reading D:\Music\My Songs\Pack\Song and d:/music/my songs/x, C:\Windows", folders));
    }

    [Fact]
    public async Task Sent_says_nothing_and_goes_with_the_key()
    {
        var server = new Server(_ => new HttpResponseMessage(HttpStatusCode.OK));
        Assert.Null(await Report().SendAsync(new HttpClient(server), Dsn));
        Assert.Contains("sentry_key=abc123", server.Got!.Headers.GetValues("X-Sentry-Auth").Single());
    }

    [Fact]
    public async Task Not_sent_says_why()
    {
        Assert.Contains("few minutes", await Report().SendAsync(new HttpClient(new Server(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests))), Dsn));
        Assert.Contains("500", await Report().SendAsync(new HttpClient(new Server(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError))), Dsn));
        Assert.Contains("online", await Report().SendAsync(new HttpClient(new Server(_ => throw new HttpRequestException("no network"))), Dsn));
        Assert.Contains("online", await Report().SendAsync(new HttpClient(new Server(_ => throw new TaskCanceledException())), Dsn));
        Assert.NotNull(await Report().SendAsync(new HttpClient(new Server(_ => new HttpResponseMessage(HttpStatusCode.OK))), "nonsense"));
    }
}
