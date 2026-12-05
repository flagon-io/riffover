using System.IO;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Platform;

namespace Riffover.Tests.Catalog;

public class SourceSongTests
{
    private const string Uuid = "3f1c2a4e-9b8d-4c7e-a1f2-0d9e8c7b6a51";
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private static readonly DeepLink Link = new(DeepLinkKind.Community, Uuid);

    private static string File(string role, string format, long size = 1000, string url = "https://bucket.example.com/x?sig=1") =>
        $$"""{ "role": "{{role}}", "format": "{{format}}", "url": "{{url}}", "size": {{size}}, "sha256": "{{Sha}}" }""";

    private static string Entry(string files, string id = Uuid, double duration = 201.5) => $$"""
        {
          "id": "{{id}}", "title": "Feelings", "artist": "Sectoid", "durationSec": {{duration}},
          "charter": "tester", "chartOrigin": "authored",
          "license": { "id": "CC-BY-SA-4.0", "name": "CC BY-SA 4.0", "url": "https://creativecommons.org/licenses/by-sa/4.0/", "credit": "\"Feelings\" by Sectoid." },
          "recording": "https://www.riffover.com/marketplace/{{id}}",
          "files": [{{files}}]
        }
        """;

    private static readonly string Package = string.Join(",", File("chart", "mid"), File("song", "ogg", 5_000_000), File("cover", "png"), File("license", "txt"));

    [Fact]
    public void Maps_a_source_song_to_an_installable_catalog_song()
    {
        var song = SourceSong.Parse(Entry(Package), Link);
        Assert.Equal("community-" + Uuid, song.Id);
        Assert.Equal("Feelings", song.Title);
        Assert.Equal("CC BY-SA 4.0", song.License.Name);
        Assert.Equal("\"Feelings\" by Sectoid.", song.Credit);
        Assert.Equal("tester", song.ChartAuthor);
        Assert.Equal("chart.mid", CatalogSong.LocalName(song.Files["chart"]));
        Assert.Equal("song.ogg", CatalogSong.LocalName(song.Files["song"]));
        Assert.Equal("https://bucket.example.com/x?sig=1", song.Files["song"].Url);
        Assert.True(CatalogIndex.IsValid(song));
        Assert.True(song.License.FreeToKeep);
        Assert.Equal("Creative Commons: free to download and keep", song.License.KeepBadge);
    }

    [Fact]
    public void Riffover_json_charts_are_stored_as_chart_json()
    {
        var song = SourceSong.Parse(Entry(string.Join(",", File("chart", "riffover"), File("song", "ogg"))), Link);
        Assert.Equal("chart.json", CatalogSong.LocalName(song.Files["chart"]));
    }

    [Fact]
    public void Skips_files_this_build_cant_use()
    {
        var song = SourceSong.Parse(Entry(string.Join(",", File("chart", "mid"), File("song", "ogg"), File("drums", "ogg"), File("chart2", "sng"))), Link);
        Assert.Equal(new[] { "chart", "song" }, song.Files.Keys);
    }

    [Theory]
    [InlineData("http://bucket.example.com/x")]
    [InlineData("http://localhost:3101/x")]
    [InlineData("ftp://bucket.example.com/x")]
    [InlineData("https://user:pw@bucket.example.com/x")]
    [InlineData("/uploads/local?token=x")]
    public void Refuses_insecure_urls(string url) =>
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(string.Join(",", File("chart", "mid"), File("song", "ogg", url: url))), Link));

    [Fact]
    public void Allows_plain_http_to_this_pc_only_when_testing()
    {
        var entry = Entry(string.Join(",", File("chart", "mid", url: "http://localhost:3101/c"), File("song", "ogg", url: "http://127.0.0.1:3101/s")));
        Assert.NotNull(SourceSong.Parse(entry, Link, allowLoopbackHttp: true));
        var remote = Entry(string.Join(",", File("chart", "mid", url: "http://example.com/c"), File("song", "ogg")));
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(remote, Link, allowLoopbackHttp: true));
    }

    [Theory]
    [InlineData("a0000000-0000-4000-8000-000000000000")] // another song
    [InlineData("../evil")]
    public void Refuses_details_for_another_song(string id) =>
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(Package, id), Link));

    [Fact]
    public void Refuses_incomplete_or_oversized_songs()
    {
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(File("chart", "mid")), Link)); // chart only
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(File("song", "ogg")), Link)); // no chart
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(Package, duration: 0), Link));
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(string.Join(",", File("chart", "mid", 3 * 1024 * 1024), File("song", "ogg"))), Link));
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(string.Join(",", File("chart", "mid"), File("song", "ogg", 0))), Link));
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(string.Join(",", File("chart", "mid"), File("chart", "mid"), File("song", "ogg"))), Link));
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(Package).Replace(Sha, "nothex"), Link));
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse("not json", Link));
        Assert.Throws<InvalidDataException>(() => SourceSong.Parse(Entry(Package), new DeepLink(DeepLinkKind.Song, "abc")));
    }

    [Fact]
    public void Installed_manifests_never_keep_signed_urls()
    {
        var song = SourceSong.Parse(Entry(Package), Link);
        var dir = Directory.CreateTempSubdirectory("riffover-test-").FullName;
        try
        {
            SongInstall.WriteManifest(dir, song);
            Assert.DoesNotContain("sig=1", System.IO.File.ReadAllText(SongInstall.ManifestPath(dir)));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Same_files_compares_paths_sizes_and_hashes()
    {
        var a = SourceSong.Parse(Entry(Package), Link);
        var b = SourceSong.Parse(Entry(Package.Replace("sig=1", "sig=2")), Link);
        Assert.True(SourceSong.SameFiles(a, b));
        var c = SourceSong.Parse(Entry(string.Join(",", File("chart", "mid"), File("song", "ogg", 5_000_001), File("cover", "png"), File("license", "txt"))), Link);
        Assert.False(SourceSong.SameFiles(a, c));
    }

    [Theory]
    [InlineData("cc-by-sa-3.0", true)]
    [InlineData("CC-BY-4.0", true)]
    [InlineData("cc0-1.0", true)]
    [InlineData("CC0-1.0", true)]
    [InlineData("public-domain", true)]
    [InlineData("mit", false)]
    [InlineData("proprietary", false)]
    [InlineData("", false)]
    [InlineData("chart-only", false)]
    public void Free_to_keep_comes_from_the_license_id_only(string id, bool keep) =>
        Assert.Equal(keep, new CatalogLicense { Id = id, Name = "Creative Commons (claimed)" }.FreeToKeep);

    [Fact]
    public void Catalog_files_never_carry_their_own_urls()
    {
        var json = """
            { "version": 1, "base": "https://content.riffover.com", "songs": [{
              "id": "a", "title": "A", "artist": "B", "durationSec": 10,
              "files": {
                "song":  { "path": "songs/a/song.ogg",  "size": 1, "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "url": "https://evil.example.com/x" },
                "chart": { "path": "songs/a/chart.mid", "size": 1, "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" }
              } }] }
            """;
        var index = CatalogIndex.Parse(json);
        Assert.Equal("https://content.riffover.com/songs/a/song.ogg", index.UrlOf(index.Songs[0].Files["song"]));
    }

    [Fact]
    public void Reads_riffover_json_charts_under_the_listing_name()
    {
        var path = Path.Combine(Path.GetTempPath(), $"riffover-chart-{System.Guid.NewGuid():N}.json");
        System.IO.File.WriteAllText(path, """{ "version": 2, "title": "Other", "artist": "Other", "parts": { "guitar": { "expert": [{ "t": 1.2, "lane": 2, "len": 0 }] } } }""");
        try
        {
            var chart = AuthoredChart.Read(path, "Feelings", "Sectoid", 201.5);
            Assert.Equal("Feelings", chart.Title);
            Assert.Equal(201.5, chart.DurationSec);
            Assert.Single(chart.NotesFor(Instrument.Guitar, Difficulty.Expert));
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }
}
