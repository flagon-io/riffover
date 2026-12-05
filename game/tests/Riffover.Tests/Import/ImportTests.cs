using System.IO;
using System.Text;
using Riffover.Charts;
using Riffover.Charts.Import;

namespace Riffover.Tests.Import;

public sealed class ImportTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("riffover-import-");

    private string Songs => Path.Combine(_root.FullName, "songs");
    private string Cache => Path.Combine(_root.FullName, "imported");

    public void Dispose() => _root.Delete(recursive: true);

    private string Folder(string relative, params (string Name, byte[] Data)[] files)
    {
        var dir = Path.Combine(Songs, relative);
        Directory.CreateDirectory(dir);
        foreach (var (name, data) in files)
        {
            File.WriteAllBytes(Path.Combine(dir, name), data);
        }

        return dir;
    }

    private static (string, byte[]) Ini(string text) => ("song.ini", Encoding.UTF8.GetBytes(text));

    private static (string, byte[]) DotChartFile(string text = Fixtures.DotChartText) => ("notes.chart", Encoding.UTF8.GetBytes(text));

    // --- Conversion --------------------------------------------------------

    [Fact]
    public void Song_ini_wins_over_the_chart_and_its_delay_shifts_every_note_and_beat()
    {
        var chart = ChartImporter.Convert(SongIni.Parse("[song]\nname = Real Title\nartist = Real Artist\nalbum = LP\ncharter = Someone\nsong_length = 200500\ndelay = 250"),
            null, Encoding.UTF8.GetBytes(Fixtures.DotChartText), "Folder - Name", "src", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal("Real Title", chart.Title);
        Assert.Equal("Real Artist", chart.Artist);
        Assert.Equal(200.5, chart.DurationSec);
        Assert.Equal(new[] { 0.25, 1.25, 2.25, 3.25, 4.25, 5.25, 6.25 }, chart.Parts["guitar"]["expert"].Select(n => n.T));
        Assert.Equal(0.25, chart.OffsetSec);
        Assert.Equal("250", chart.Meta!["delay"]);
        Assert.Equal(0.25, chart.Beats[0]);
        Assert.Equal("LP", chart.Provenance!.Source.Album);
        Assert.Equal("Someone", chart.Provenance.Author);
        Assert.Equal("src", chart.Provenance.ImportedFrom);
        Assert.Equal(ChartOrigin.Authored, chart.Provenance.Origin);
        Assert.Null(chart.Provenance.Generator);
    }

    [Fact]
    public void A_negative_delay_drops_notes_before_the_song_starts()
    {
        var chart = ChartImporter.Convert(SongIni.Parse("[song]\nname=t\nartist=a\ndelay=-500"), null, Encoding.UTF8.GetBytes(Fixtures.DotChartText), "x", "src", DateTime.UtcNow);
        Assert.Equal(new[] { 0.5, 1.5, 2.5, 3.5, 4.5, 5.5 }, chart.Parts["guitar"]["expert"].Select(n => n.T));
        Assert.Equal(0.0, chart.Beats[0]); // the beat at 0.5 s is now at 0
    }

    [Fact]
    public void Without_song_ini_the_chart_offset_and_metadata_are_used_and_length_stays_unknown()
    {
        var text = Fixtures.DotChartText.Replace("Offset = 0", "Offset = 0.5");
        var chart = ChartImporter.Convert(null, null, Encoding.UTF8.GetBytes(text), "Ignored - Folder", "src", DateTime.UtcNow);

        Assert.Equal("Feelings", chart.Title);
        Assert.Equal("Sectoid", chart.Artist);
        Assert.Equal("Chart Person", chart.Provenance!.Author);
        Assert.Equal(0, chart.DurationSec); // never the last note: songs run on past it
        Assert.Equal(0.5, chart.Parts["guitar"]["expert"][0].T);
    }

    [Fact]
    public void Song_ini_delay_replaces_the_chart_offset()
    {
        var text = Fixtures.DotChartText.Replace("Offset = 0", "Offset = 0.5");
        var chart = ChartImporter.Convert(SongIni.Parse("[song]\ndelay = 100"), null, Encoding.UTF8.GetBytes(text), "x", "src", DateTime.UtcNow);
        Assert.Equal(0.1, chart.Parts["guitar"]["expert"][0].T, 4);
    }

    [Fact]
    public void Falls_back_to_the_folder_name_for_title_and_artist()
    {
        var midi = MidiChartWithOneNote();
        var chart = ChartImporter.Convert(null, midi, null, "Sectoid - Feelings", "src", DateTime.UtcNow);
        Assert.Equal(("Sectoid", "Feelings"), (chart.Artist, chart.Title));
        Assert.Equal(("", "Just A Title"), ChartImporter.SplitFolderName("Just A Title"));
    }

    [Fact]
    public void Prefers_notes_mid_and_falls_back_to_notes_chart_when_the_midi_has_nothing_playable()
    {
        var ini = SongIni.Parse("[song]\nname=t\nartist=a");
        var fromMid = ChartImporter.Convert(ini, MidiChartWithOneNote(), Encoding.UTF8.GetBytes(Fixtures.DotChartText), "x", "src", DateTime.UtcNow);
        Assert.Single(fromMid.Parts["guitar"]["expert"]);

        var vocalsOnly = Fixtures.Midi(480, new[] { (0L, 500_000) }, ("PART VOCALS", new (long, long, int)[] { (0, 100, 60) }));
        var fromChart = ChartImporter.Convert(ini, vocalsOnly, Encoding.UTF8.GetBytes(Fixtures.DotChartText), "x", "src", DateTime.UtcNow);
        Assert.Equal(7, fromChart.Parts["guitar"]["expert"].Count);

        // A junk notes.chart next to a good notes.mid doesn't spoil it.
        var junk = ChartImporter.Convert(ini, MidiChartWithOneNote(), Encoding.UTF8.GetBytes("not a chart"), "x", "src", DateTime.UtcNow);
        Assert.Single(junk.Parts["guitar"]["expert"]);
    }

    private static byte[] MidiChartWithOneNote() =>
        Fixtures.Midi(480, new[] { (0L, 500_000) }, ("PART GUITAR", new (long, long, int)[] { (480, 500, 96) }));

    // --- Scanning ----------------------------------------------------------

    [Fact]
    public void Scans_folders_and_packages_recursively_and_skips_broken_songs_without_crashing()
    {
        Folder("Sectoid - Feelings", Ini("[song]\nname = Feelings\nartist = Sectoid\nsong_length = 12000"), DotChartFile(), ("song.ogg", new byte[] { 9, 9, 9 }), ("album.png", new byte[] { 1 }));
        Folder("Pack/Disc 1/Other - Song", ("NOTES.MID", Fixtures.EquivalentMidi()), Ini("[Song]\nName = Song\nArtist = Other"));
        Folder("Broken chart", Ini("[song]\nname = b\nartist = b"), DotChartFile("garbage"));
        Folder("Empty midi", ("notes.mid", Array.Empty<byte>()));
        Folder("Only an ini", Ini("[song]\nname = nothing to play"));
        Folder("Audio only", ("song.ogg", new byte[] { 1, 2 }));
        var package = SngPackage.Write(new[] { new KeyValuePair<string, string>("name", "Packed"), new("artist", "Band") },
            new[] { ("notes.chart", Encoding.UTF8.GetBytes(Fixtures.DotChartText)) }, new byte[16]);
        File.WriteAllBytes(Path.Combine(Folder("Packages"), "packed.sng"), package);
        File.WriteAllBytes(Path.Combine(Folder("Packages"), "broken.sng"), new byte[] { 1, 2, 3 });

        var result = ImportScanner.Scan(new[] { Songs }, Cache);

        Assert.Equal(3, result.Found);
        Assert.Equal(3, result.Skipped);
        Assert.Equal(6, result.Converted);
        Assert.Equal(3, result.Problems.Count);
        Assert.Empty(result.MissingRoots);
        var songs = ImportScanner.LoadIndex(Cache).Sources.Values.Where(r => r.Song != null).Select(r => r.Song!).ToList();
        Assert.Equal(new[] { "Feelings", "Packed", "Song" }, songs.Select(c => c.Title).OrderBy(t => t));
        Assert.All(songs, s => Assert.True(s.Parts["guitar"][3] > 0));
        // Nothing but the index: charts and audio are read where they are, never copied.
        Assert.Equal(new[] { ImportScanner.IndexFile }, Directory.GetFiles(Cache).Select(Path.GetFileName));
    }

    [Fact]
    public void Scanning_never_changes_a_songs_folder_so_what_riffover_doesnt_play_is_kept()
    {
        // Vocals and lyrics, venue and lighting, 6-fret parts, pro guitar: Riffover doesn't play
        // them, and doesn't need to keep a copy, because it never writes to a songs folder.
        var mid = Fixtures.Midi(480, new[] { (0L, 500_000) },
            ("PART GUITAR", new (long, long, int)[] { (0, 60, 96), (480, 540, 97) }),
            ("PART VOCALS", new (long, long, int)[] { (0, 400, 60), (0, 400, 105) }),
            ("PART GUITAR GHL", new (long, long, int)[] { (0, 60, 94) }),
            ("PART REAL_GUITAR", new (long, long, int)[] { (0, 60, 96) }),
            ("VENUE", new (long, long, int)[] { (0, 10, 40) }));
        var dir = Folder("Band - Everything", ("notes.mid", mid), Ini("[song]\nname = Everything\nartist = Band\nlyrics = 1"),
            ("notes.chart.bak", new byte[] { 7 }), ("song.ogg", new byte[] { 1, 2, 3 }));
        var before = Directory.GetFiles(dir).ToDictionary(f => Path.GetFileName(f)!, f => (File.ReadAllBytes(f), File.GetLastWriteTimeUtc(f)));

        ImportScanner.Scan(new[] { Songs }, Cache);
        ImportScanner.Scan(new[] { Songs }, Cache);

        var after = Directory.GetFiles(dir).ToDictionary(f => Path.GetFileName(f)!, f => (File.ReadAllBytes(f), File.GetLastWriteTimeUtc(f)));
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));
        foreach (var (name, (bytes, time)) in before)
        {
            Assert.Equal(bytes, after[name!].Item1);
            Assert.Equal(time, after[name!].Item2);
        }

        Assert.Contains(ImportScanner.LoadIndex(Cache).Sources.Values, r => r.Song?.Title == "Everything");
    }

    [Fact]
    public void A_rescan_only_converts_what_changed()
    {
        var dir = Folder("A - B", Ini("[song]\nname = B\nartist = A"), DotChartFile());
        Folder("C - D", Ini("[song]\nname = D\nartist = C"), DotChartFile());
        var first = ImportScanner.Scan(new[] { Songs }, Cache);
        Assert.Equal((2, 2), (first.Found, first.Converted));

        var again = ImportScanner.Scan(new[] { Songs }, Cache);
        Assert.Equal((2, 0, 0), (again.Found, again.Converted, again.Removed));
        Assert.False(again.Changed);

        var importedAt = ImportScanner.LoadIndex(Cache).Sources[dir].ImportedAt;
        File.WriteAllText(Path.Combine(dir, "song.ini"), "[song]\nname = B (edited)\nartist = A");
        File.SetLastWriteTimeUtc(Path.Combine(dir, "song.ini"), DateTime.UtcNow.AddMinutes(1));
        var changed = ImportScanner.Scan(new[] { Songs }, Cache);
        Assert.Equal((2, 1), (changed.Found, changed.Converted));
        Assert.Equal("B (edited)", ImportScanner.LoadIndex(Cache).Sources[dir].Song!.Title);
        Assert.True(ImportScanner.LoadIndex(Cache).Sources[dir].ImportedAt >= importedAt);

        Directory.Delete(dir, recursive: true);
        var removed = ImportScanner.Scan(new[] { Songs }, Cache);
        Assert.Equal((1, 1), (removed.Found, removed.Removed));
        Assert.False(ImportScanner.LoadIndex(Cache).Sources.ContainsKey(dir));
    }

    [Fact]
    public void A_missing_songs_folder_keeps_its_charts_and_removing_the_folder_drops_them()
    {
        Folder("A - B", Ini("[song]\nname = B\nartist = A"), DotChartFile());
        ImportScanner.Scan(new[] { Songs }, Cache);

        var moved = Songs + "-unplugged";
        Directory.Move(Songs, moved);
        var unplugged = ImportScanner.Scan(new[] { Songs }, Cache);
        Assert.Equal(1, unplugged.Found);
        Assert.Single(unplugged.MissingRoots);

        var cleared = ImportScanner.Scan(Array.Empty<string>(), Cache);
        Assert.Equal((0, 1), (cleared.Found, cleared.Removed));
        Assert.Empty(ImportScanner.LoadIndex(Cache).Sources);
    }

    [Fact]
    public void A_broken_song_is_not_retried_until_it_changes_and_a_corrupt_index_is_rebuilt()
    {
        var dir = Folder("Broken", Ini("[song]\nname = b\nartist = b"), DotChartFile("garbage"));
        Assert.Equal(1, ImportScanner.Scan(new[] { Songs }, Cache).Skipped);
        var again = ImportScanner.Scan(new[] { Songs }, Cache);
        Assert.Equal((1, 0), (again.Skipped, again.Converted));

        File.WriteAllText(Path.Combine(dir, "notes.chart"), Fixtures.DotChartText);
        File.SetLastWriteTimeUtc(Path.Combine(dir, "notes.chart"), DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(1, ImportScanner.Scan(new[] { Songs }, Cache).Found);

        File.WriteAllText(Path.Combine(Cache, ImportScanner.IndexFile), "{ not json");
        var rebuilt = ImportScanner.Scan(new[] { Songs }, Cache);
        Assert.Equal((1, 1), (rebuilt.Found, rebuilt.Converted));
    }
}
