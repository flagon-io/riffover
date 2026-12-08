using Riffover.Online;

namespace Riffover.Tests.Online;

public sealed class SongServerHostTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void Finds_this_computers_build_in_the_release_manifest()
    {
        var json = $$$"""
            {"build":9,"songServer":{
              "windows-x64":{"name":"riffover-song-server-windows-x64.exe","url":"https://github.com/flagon-io/riffover/releases/download/dev/riffover-song-server-windows-x64.exe","sha256":"{{{Sha.ToUpperInvariant()}}}","size":115000000},
              "linux-x64":{"name":"x","url":"https://evil.example.com/server","sha256":"{{{Sha}}}","size":1},
              "darwin-arm64":{"name":"x","url":"https://github.com/flagon-io/riffover/releases/download/dev/x","sha256":"","size":1}
            }}
            """;
        var a = SongServerHost.ParseManifest(json, "windows-x64")!;
        Assert.Equal("riffover-song-server-windows-x64.exe", a.Name);
        Assert.Equal(Sha, a.Sha256);
        Assert.Equal(115000000, a.Size);
        // Only from Riffover's releases, and never without a checksum.
        Assert.Null(SongServerHost.ParseManifest(json, "linux-x64"));
        Assert.Null(SongServerHost.ParseManifest(json, "darwin-arm64"));
        Assert.Null(SongServerHost.ParseManifest(json, "linux-arm64"));
        Assert.Null(SongServerHost.ParseManifest("""{"build":7}""", "windows-x64"));
    }

    [Fact]
    public void Platform_keys_match_the_builds_ci_makes()
    {
        Assert.Contains(SongServerHost.PlatformKey, new[] { "windows-x64", "windows-arm64", "linux-x64", "linux-arm64", "darwin-x64", "darwin-arm64" });
    }

    [Fact]
    public void Reads_what_the_server_says()
    {
        Assert.True(SongServerHost.TryParseLine("""{"listening":{"port":51234,"songs":86}}""", out var l));
        Assert.Equal(new ServerLine(Port: 51234, Songs: 86), l);
        Assert.True(SongServerHost.TryParseLine("""{"songs":87}""", out var s));
        Assert.Equal(87, s.Songs);
        Assert.True(SongServerHost.TryParseLine("""{"share":{"state":"sharing","code":"K7Q2MXW4","url":"https://rooms.riffover.com/shares/K7Q2MXW4","name":"Sam's songs"}}""", out var share));
        Assert.Equal(new ServerLine(State: "sharing", Code: "K7Q2MXW4", Url: "https://rooms.riffover.com/shares/K7Q2MXW4", Name: "Sam's songs"), share);
        Assert.True(SongServerHost.TryParseLine("""{"share":{"state":"offline","message":"Lost the connection.","retryInSec":4}}""", out var off));
        Assert.Equal("offline", off.State);
        Assert.False(SongServerHost.TryParseLine("Scanning 2 folders…", out _));
        Assert.False(SongServerHost.TryParseLine("{broken", out _));
        Assert.False(SongServerHost.TryParseLine("""{"other":1}""", out _));
    }

    /// <summary>
    /// The real thing, when a build is at hand (RIFFOVER_SONG_SERVER=path to riffover-song-server, from
    /// packages/source: npm run build): started with a songs folder, it reports its port and songs. Without a
    /// relay to reach it can't share, and that's fine here.
    /// </summary>
    [Fact]
    public async Task Runs_a_real_build_when_one_is_given()
    {
        if (Environment.GetEnvironmentVariable("RIFFOVER_SONG_SERVER") is not { Length: > 0 } exe)
        {
            return;
        }

        var dir = Directory.CreateTempSubdirectory("riffover-song-server-").FullName;
        var songs = Directory.CreateDirectory(Path.Combine(dir, "Songs")).FullName;
        try
        {
            using var host = new SongServerHost(Path.Combine(dir, "server"), "Riffover/test") { Override = exe };
            host.Start(new[] { songs }, null);
            var until = DateTime.UtcNow.AddSeconds(20);
            while (host.Songs < 0 && DateTime.UtcNow < until)
            {
                await Task.Delay(50);
            }

            Assert.Equal(0, host.Songs);
            Assert.True(host.Running);

            // With a relay to reach (RIFFOVER_SHARE_RELAY=ws://…/shares, one that takes the token "good-token"), it shares.
            if (Environment.GetEnvironmentVariable("RIFFOVER_SHARE_RELAY") is { Length: > 0 } relay)
            {
                host.SendToken("good-token");
                until = DateTime.UtcNow.AddSeconds(20);
                while (host.State != ShareState.Sharing && DateTime.UtcNow < until)
                {
                    await Task.Delay(50);
                }

                Assert.Equal(ShareState.Sharing, host.State);
                Assert.Equal(8, host.Code.Length);
                using var http = new HttpClient();
                var manifest = await http.GetStringAsync(host.Url);
                Assert.Contains("riffover-source/1", manifest);
            }

            host.Stop();
            Assert.False(host.Running);
            Assert.Equal(ShareState.Off, host.State);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
