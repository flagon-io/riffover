using System.IO.Compression;
using System.Net;
using System.Text;
using Riffover.Online;

namespace Riffover.Tests.Online;

/// <summary>Background uploads: files move by the server's answer, network trouble backs off, a revoked session stops it calmly.</summary>
public sealed class ReplayUploaderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "riffover-tests", "replays-" + Guid.NewGuid().ToString("N"));
    private DateTime _now = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static MemoryTokenStore SignedInStore()
    {
        var store = new MemoryTokenStore();
        store.Save(new AccountTokens
        {
            AccessToken = "rva_1",
            RefreshToken = "rvr_1",
            AccessExpiresAt = new DateTime(2026, 12, 5, 13, 0, 0, DateTimeKind.Utc),
            Username = "sample-player",
            DisplayName = "Sample Player",
        });
        return store;
    }

    private (ReplayQueue Queue, ReplayUploader Uploader, AccountClient Account, FakeHttp Http) Make(Func<FakeHttp.Seen, HttpResponseMessage> answer, ITokenStore? store = null)
    {
        var http = new FakeHttp(answer);
        var account = new AccountClient(new HttpClient(http), "https://api.example.com", store ?? SignedInStore(), now: () => _now);
        var queue = new ReplayQueue(_root);
        return (queue, new ReplayUploader(queue, account, () => _now), account, http);
    }

    /// <summary>Saved with increasing file times, so "oldest first" is the order they were saved in.</summary>
    private static string Save(ReplayQueue queue, string title, int order)
    {
        var path = queue.Save(new Replay { Title = title, Artist = "Fixtures", Game = "test" });
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, order, DateTimeKind.Utc));
        return path;
    }

    private static string Unzip(byte[] body)
    {
        using var gz = new GZipStream(new MemoryStream(body), CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [Fact]
    public void Save_is_atomic_and_leaves_no_part_file()
    {
        var (queue, _, _, _) = Make(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var path = Save(queue, "a", 1);
        Assert.True(File.Exists(path));
        Assert.Empty(Directory.GetFiles(queue.PendingDir, "*.part"));
        Assert.Equal("a", Replay.Parse(File.ReadAllText(path)).Title);
    }

    [Fact]
    public async Task Files_move_by_status_and_a_server_error_backs_off()
    {
        var (queue, uploader, _, http) = Make(req =>
        {
            var title = Replay.Parse(Unzip(req.Body)).Title;
            return title switch
            {
                "ok" => FakeHttp.Json(HttpStatusCode.Created, """{"score":1234,"rank":7,"personal_best":true}"""),
                "dup" => FakeHttp.Json(HttpStatusCode.OK, """{"score":1000,"rank":null}"""),
                "bad" => FakeHttp.Json(HttpStatusCode.UnprocessableEntity, """{"message":"Invalid replay","error":"invalid_replay","errors":["chart: empty"]}"""),
                _ => FakeHttp.Error(HttpStatusCode.InternalServerError, "server_error"),
            };
        });
        var ok = Save(queue, "ok", 1);
        var dup = Save(queue, "dup", 2);
        var bad = Save(queue, "bad", 3);
        var down = Save(queue, "down", 4);

        Assert.True(uploader.Due);
        await uploader.TickAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(queue.UploadedDir, Path.GetFileName(ok))));
        Assert.True(File.Exists(Path.Combine(queue.UploadedDir, Path.GetFileName(dup))));
        Assert.True(File.Exists(Path.Combine(queue.RejectedDir, Path.GetFileName(bad))));
        Assert.Contains("invalid_replay", File.ReadAllText(Path.Combine(queue.RejectedDir, Path.GetFileNameWithoutExtension(bad) + ".reason.txt")));
        Assert.Equal(new[] { down }, queue.Pending());
        Assert.True(uploader.Offline);
        Assert.Equal(_now.AddSeconds(30), uploader.NextTry);
        Assert.False(uploader.Due);
        Assert.Equal("SCORES: RIFFOVER HAD A PROBLEM · 1 WAITING", uploader.Status); // a 500 isn't the player's connection

        // Every request: gzip JSON with the bearer token.
        Assert.All(http.Requests, r =>
        {
            Assert.Equal("/replays", r.Path);
            Assert.Equal("rva_1", r.Bearer);
            Assert.Contains("gzip", r.ContentEncoding);
        });
    }

    [Fact]
    public async Task Network_errors_back_off_doubling_to_ten_minutes()
    {
        var (queue, uploader, _, _) = Make(_ => throw new HttpRequestException("no network"));
        Save(queue, "x", 1);

        var waits = new List<double>();
        for (var i = 0; i < 8; i++)
        {
            await uploader.TickAsync(CancellationToken.None);
            waits.Add((uploader.NextTry - _now).TotalSeconds);
            _now = uploader.NextTry;
        }

        Assert.Equal(new double[] { 30, 60, 120, 240, 480, 600, 600, 600 }, waits);
        Assert.Single(queue.Pending());
        Assert.Equal("SCORES: OFFLINE · 1 WAITING", uploader.Status);

        // Wake (a new replay, or signing in) tries straight away.
        uploader.Wake();
        Assert.True(uploader.Due);
    }

    [Fact]
    public async Task Coming_back_online_uploads_and_resets_the_backoff()
    {
        var online = false;
        var (queue, uploader, _, _) = Make(_ => online ? FakeHttp.Json(HttpStatusCode.Created, """{"score":1}""") : throw new HttpRequestException("no network"));
        Save(queue, "x", 1);

        await uploader.TickAsync(CancellationToken.None);
        Assert.True(uploader.Offline);
        online = true;
        _now = uploader.NextTry;
        await uploader.TickAsync(CancellationToken.None);

        Assert.Empty(queue.Pending());
        Assert.False(uploader.Offline);
        Assert.Equal("SCORES: UP TO DATE", uploader.Status);
    }

    [Fact]
    public async Task A_revoked_session_signs_out_and_keeps_the_replay()
    {
        var store = SignedInStore();
        var (queue, uploader, account, http) = Make(req => req.Path switch
        {
            "/replays" => FakeHttp.Error(HttpStatusCode.Unauthorized, "invalid_token"),
            _ => FakeHttp.Error(HttpStatusCode.BadRequest, "invalid_grant"),
        }, store);
        Save(queue, "x", 1);

        await uploader.TickAsync(CancellationToken.None);

        Assert.Equal(new[] { "/replays", "/devices/tokens" }, http.Requests.Select(r => r.Path));
        Assert.False(account.SignedIn);
        Assert.Null(store.Load());
        Assert.Single(queue.Pending());
        Assert.True(uploader.SignedOutRemotely);
        Assert.Equal("SIGNED OUT FROM RIFFOVER.COM · 1 WAITING", uploader.Status);
        Assert.False(uploader.Due);
    }

    [Fact]
    public void Signed_out_replays_wait_on_this_pc()
    {
        var (queue, uploader, _, http) = Make(_ => new HttpResponseMessage(HttpStatusCode.OK), new MemoryTokenStore());
        Save(queue, "x", 1);
        Assert.False(uploader.Due);
        Assert.Equal("NOT SIGNED IN · 1 SAVED ON THIS PC", uploader.Status);
        Assert.Empty(http.Requests);
    }
}
