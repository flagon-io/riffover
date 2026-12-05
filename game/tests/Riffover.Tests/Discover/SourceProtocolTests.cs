using System.Text.Json;
using Riffover.Discover;
using static Riffover.Tests.Discover.ProtocolFixtures;

namespace Riffover.Tests.Discover;

public class SourceProtocolTests
{
    [Fact]
    public void Reads_a_manifest()
    {
        var m = SourceProtocol.ParseManifest(Manifest());
        Assert.Equal("Example Charts", m.Name);
        Assert.True(m.Can("match"));
        Assert.Equal("https://charts.example.com/takedown", m.ContentPolicy);
    }

    [Theory]
    [InlineData("""{"name":"X","capabilities":["search"]}""")]
    [InlineData("""{"protocol":"other/2","name":"X","capabilities":["search"]}""")]
    [InlineData("""{"protocol":"riffover-source/1","name":"  ","capabilities":["search"]}""")]
    [InlineData("""{"protocol":"riffover-source/1","name":"X","capabilities":["browse"]}""")]
    [InlineData("""[1,2]""")]
    [InlineData("""not json""")]
    public void Rejects_manifests_that_arent_sources(string json) =>
        Assert.Throws<InvalidDataException>(() => SourceProtocol.ParseManifest(json));

    [Fact]
    public void Long_names_are_cut_and_unsafe_links_dropped()
    {
        var json = JsonSerializer.Serialize(new { protocol = "riffover-source/1", name = new string('N', 80) + "\u0007", capabilities = new[] { "search" }, homepage = "javascript:alert(1)" });
        var m = SourceProtocol.ParseManifest(json);
        Assert.Equal(SourceProtocol.MaxNameLength, m.Name.Length);
        Assert.Equal("", m.Homepage);
    }

    [Fact]
    public void Reads_songs_and_their_kind()
    {
        var page = SourceProtocol.ParsePage(Page(
            Song("full"),
            Song("chart-only", files: new[] { File("chart", "mid") }),
            Song("pkg", files: new[] { File("package", "zip", 50_000_000) })), allowLocalHttp: false);
        Assert.Equal(new[] { ResultKind.FullSong, ResultKind.ChartOnly, ResultKind.Package }, page.Items.Select(i => i.Kind));
        Assert.Equal(0, page.Skipped);
        var full = page.Items[0];
        Assert.Equal(40, full.Song.Parts!["guitar"]["expert"]);
        Assert.True(full.FreeToKeep);
        Assert.Equal(3_001_000, full.TotalSize);
    }

    [Fact]
    public void Skips_bad_songs_but_keeps_the_page()
    {
        var page = SourceProtocol.ParsePage(Page(
            Song("ok"),
            Song("bad id!"),
            Song("no-title", title: " "),
            Song("too-long", durationSec: 99_999),
            Song("huge-chart", files: new[] { File("chart", "mid", SourceProtocol.MaxChartBytes + 1) }),
            Song("huge-audio", files: new[] { File("chart", "mid"), File("song", "ogg", SourceProtocol.MaxAudioBytes + 1) }),
            Song("huge-package", files: new[] { File("package", "sng", SourceProtocol.MaxPackageBytes + 1) }),
            Song("http-file", files: new[] { File("chart", "mid", url: "http://cdn.example.com/notes.mid") }),
            Song("no-sha", files: new[] { File("chart", "mid", sha: "abc") }),
            Song("two-charts", files: new[] { File("chart", "mid"), File("chart", "chart") }),
            Song("no-chart", files: new[] { File("song", "ogg") }),
            new { id = 5, title = new[] { 1 } }), allowLocalHttp: false);
        Assert.Equal(new[] { "ok" }, page.Items.Select(i => i.Id));
        Assert.Equal(11, page.Skipped);
    }

    [Fact]
    public void Ignores_files_of_kinds_it_doesnt_use()
    {
        var page = SourceProtocol.ParsePage(Page(Song("x", files: new[] { File("chart", "mid"), File("video", "mp4"), File("song", "flac"), File("cover", "gif") })), false);
        Assert.Equal(new[] { "chart" }, page.Items[0].Files.Select(f => f.Role));
        Assert.Equal(ResultKind.ChartOnly, page.Items[0].Kind);
    }

    [Fact]
    public void Caps_a_page_at_25_and_dedupes_ids()
    {
        var items = Enumerable.Range(0, 40).Select(i => Song($"s{i % 30}")).ToArray();
        var page = SourceProtocol.ParsePage(Page(items), false);
        Assert.Equal(SourceProtocol.MaxResults, page.Items.Count);
        Assert.Equal(page.Items.Count, page.Items.Select(i => i.Id).Distinct().Count());
    }

    [Fact]
    public void Local_http_files_only_from_local_sources()
    {
        var json = Page(Song("x", files: new[] { File("chart", "mid", url: "http://localhost:3103/notes.mid") }));
        Assert.Empty(SourceProtocol.ParsePage(json, false).Items);
        Assert.Single(SourceProtocol.ParsePage(json, true).Items);
    }

    [Fact]
    public void Cleans_text_and_parts()
    {
        var page = SourceProtocol.ParsePage(Page(Song("x", title: "  Line\nbreak\u0000 ", parts: new { guitar = new { expert = 5, insane = 9 }, drums = new { expert_plus = 7, hard = -1 }, kazoo = new { easy = 1 } })), false);
        var s = page.Items[0].Song;
        Assert.Equal("Line break", s.Title);
        Assert.Equal(new[] { "guitar", "drums" }, s.Parts!.Keys);
        // Difficulty ids are open-ended: unknown ones are kept, for clients to show by name.
        Assert.Equal(new[] { "expert", "insane" }, s.Parts["guitar"].Keys);
        Assert.Equal(new[] { "expert_plus" }, s.Parts["drums"].Keys);
    }

    [Fact]
    public void Reads_browse_rows_and_suggestions()
    {
        var browse = JsonSerializer.Serialize(new
        {
            rows = new object[]
            {
                new { id = "new", title = "New this week", items = new[] { Song("a"), Song("b") } },
                new { id = "empty", title = "Nothing", items = Array.Empty<object>() },
                new { id = "bad id", title = "x", items = new[] { Song("c") } },
                new { id = "new", title = "Duplicate", items = new[] { Song("d") } },
            },
        });
        var rows = SourceProtocol.ParseBrowse(browse, false);
        Assert.Equal(new[] { "new" }, rows.Select(r => r.Id));
        Assert.Equal(2, rows[0].Items.Count);

        var suggestions = SourceProtocol.ParseSuggestions(JsonSerializer.Serialize(new { suggestions = Enumerable.Range(0, 20).Select(i => $"Band — Song {i}").Append("Band — Song 1") }));
        Assert.Equal(SourceProtocol.MaxSuggestions, suggestions.Count);
    }
}
