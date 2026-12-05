using System.IO;
using System.Text;
using Riffover.Catalog;

namespace Riffover.Tests.Catalog;

public class CatalogIndexTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static string Song(string id, string files = "", string extra = "") => $$"""
        {{{extra}}
          "id": "{{id}}", "title": "Feelings", "artist": "Sectoid", "durationSec": 288.003,
          "license": { "id": "mit", "name": "MIT", "url": "https://opensource.org/license/mit" },
          "credit": "\"Feelings\" by Sectoid, MIT License.",
          "source": "Frets on Fire song pack by Sectoid",
          "files": {
            "song":   { "path": "songs/{{id}}/song.ogg",   "size": 6183445, "sha256": "{{Sha}}" },
            "guitar": { "path": "songs/{{id}}/guitar.ogg", "size": 5418663, "sha256": "{{Sha}}" },
            "chart":  { "path": "songs/{{id}}/chart.mid",  "size": 8620,    "sha256": "{{Sha}}" }{{files}}
          }
        }
        """;

    private static string Catalog(params string[] songs) =>
        $$"""{ "version": 1, "updated": "2026-12-05T06:50:00Z", "base": "https://content.riffover.com/", "songs": [{{string.Join(",", songs)}}] }""";

    [Fact]
    public void Parses_songs_files_and_urls()
    {
        var index = CatalogIndex.Parse(Catalog(Song("sectoid-feelings")));
        var song = Assert.Single(index.Songs);
        Assert.Equal("Feelings", song.Title);
        Assert.Equal(288.003, song.DurationSec);
        Assert.Equal("MIT", song.License.Name);
        Assert.Equal(6183445 + 5418663 + 8620, song.TotalSize);
        Assert.Equal("song.ogg", CatalogSong.LocalName(song.Files[CatalogSong.SongFile]));
        Assert.Equal("https://content.riffover.com/songs/sectoid-feelings/chart.mid", index.UrlOf(song.Files[CatalogSong.ChartFile]));
        Assert.Equal("Frets on Fire pack", song.ChartAuthor);
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("Upper")]
    [InlineData("")]
    public void Drops_songs_with_unsafe_ids(string id) =>
        Assert.Empty(CatalogIndex.Parse(Catalog(Song(id))).Songs);

    [Theory]
    [InlineData(""", "x": { "path": "songs/a/../../x.txt", "size": 1, "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" }""")]
    [InlineData(""", "x": { "path": "songs/a/installed.json", "size": 1, "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" }""")]
    [InlineData(""", "x": { "path": "songs/a/song.ogg", "size": 1, "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" }""")]
    [InlineData(""", "x": { "path": "songs/a/x.txt", "size": 1, "sha256": "short" }""")]
    [InlineData(""", "x": { "path": "songs/a/x.txt", "size": 0, "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" }""")]
    public void Drops_songs_with_bad_files(string extra) =>
        Assert.Empty(CatalogIndex.Parse(Catalog(Song("a", extra))).Songs);

    [Fact]
    public void Keeps_the_first_of_duplicate_ids_and_other_valid_songs()
    {
        var index = CatalogIndex.Parse(Catalog(Song("a"), Song("a"), Song("b"), Song("../c")));
        Assert.Equal(new[] { "a", "b" }, index.Songs.Select(s => s.Id));
    }

    [Theory]
    [InlineData("""{ "version": 2, "base": "https://x.example", "songs": [] }""")]
    [InlineData("""{ "version": 1, "base": "http://x.example", "songs": [] }""")]
    [InlineData("""not json""")]
    [InlineData("""null""")]
    public void Rejects_catalogs_it_cannot_read(string json) =>
        Assert.Throws<InvalidDataException>(() => CatalogIndex.Parse(json));

    [Fact]
    public void Reads_where_a_generated_chart_came_from()
    {
        var index = CatalogIndex.Parse(Catalog(
            Song("gen", extra: """ "chart": { "origin": "generated", "generator": "riffover-learn-cs", "version": "1.4.0", "future": [1, 2] }, """),
            Song("plain")));
        var gen = index.Songs[0];
        Assert.True(gen.ChartIsGenerated);
        Assert.Equal("riffover-learn-cs", gen.Chart!.Generator);
        Assert.Equal("1.4.0", gen.Chart.Version);
        Assert.Equal("Riffover charter", gen.ChartAuthor);
        Assert.False(index.Songs[1].ChartIsGenerated);
        Assert.Null(index.Songs[1].Chart);
        Assert.Equal("Frets on Fire pack", index.Songs[1].ChartAuthor);
    }

    [Theory]
    [InlineData(""" "chart": "generated", """, true)]
    [InlineData(""" "chart": 3, """, false)]
    [InlineData(""" "chart": ["generated"], """, false)]
    [InlineData(""" "chart": null, """, false)]
    [InlineData(""" "chart": {}, """, false)]
    public void An_unexpected_chart_field_never_drops_the_song(string extra, bool generated)
    {
        var song = Assert.Single(CatalogIndex.Parse(Catalog(Song("a", extra: extra))).Songs);
        Assert.Equal(generated, song.ChartIsGenerated);
    }

    [Fact]
    public void The_chart_origin_survives_the_install_manifest()
    {
        var song = CatalogIndex.Parse(Catalog(Song("gen", extra: """ "chart": { "origin": "generated", "generator": "riffover-learn-cs", "version": "1.4.0" }, """))).Songs[0];
        var back = System.Text.Json.JsonSerializer.Deserialize<CatalogSong>(System.Text.Json.JsonSerializer.Serialize(song))!;
        Assert.True(back.ChartIsGenerated);
        Assert.Equal("1.4.0", back.Chart!.Version);
    }

    [Fact]
    public void FileCheck_matches_size_and_hash_only()
    {
        var path = Path.Combine(Path.GetTempPath(), $"riffover-test-{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("abc"));
        try
        {
            const string abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
            Assert.True(FileCheck.Matches(path, 3, abc));
            Assert.True(FileCheck.Matches(path, 3, abc.ToUpperInvariant()));
            Assert.False(FileCheck.Matches(path, 4, abc));
            Assert.False(FileCheck.Matches(path, 3, Sha));
            Assert.False(FileCheck.Matches(path + ".missing", 3, abc));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Install_manifest_round_trips_only_when_every_file_is_there()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"riffover-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var song = CatalogIndex.Parse(Catalog(Song("sectoid-feelings"))).Songs[0];
            SongInstall.WriteManifest(dir, song);
            Assert.Null(SongInstall.ReadManifest(dir)); // files missing: not a complete install

            foreach (var f in song.Files.Values)
            {
                File.WriteAllText(Path.Combine(dir, CatalogSong.LocalName(f)), "x");
            }

            var read = SongInstall.ReadManifest(dir);
            Assert.NotNull(read);
            Assert.Equal(song.Id, read!.Id);
            Assert.Equal(song.Credit, read.Credit);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
