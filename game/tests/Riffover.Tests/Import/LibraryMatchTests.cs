using Riffover.Charts;

namespace Riffover.Tests.Import;

public class LibraryMatchTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static SongEntry Entry(string artist, string title, double duration, ChartOrigin origin, bool imported, DateTime at, string path) =>
        new(TrackKeys.Make(artist, title, duration), title, artist, 120, duration, new int[4], at, path, false,
            new Provenance { Origin = origin, ImportedFrom = imported ? "C:/songs/" + path : null },
            new Dictionary<Instrument, int[]>());

    private static SongEntry Learned(double duration, DateTime at, string title = "Song") => Entry("Band", title, duration, ChartOrigin.Generated, false, at, "learned-" + title);

    private static SongEntry Imported(double duration, DateTime at, string title = "Song", string path = "imported") => Entry("Band", title, duration, ChartOrigin.Authored, true, at, path);

    [Fact]
    public void An_imported_chart_with_an_unknown_length_matches_on_artist_and_title()
    {
        var songs = new[] { Imported(0, Day) };
        Assert.NotNull(SongLibrary.Find(songs, "BAND", "song", 201));
    }

    [Fact]
    public void An_imported_chart_matches_with_a_looser_length_but_learned_charts_do_not()
    {
        Assert.NotNull(SongLibrary.Find(new[] { Imported(200, Day) }, "Band", "Song", 207));
        Assert.Null(SongLibrary.Find(new[] { Imported(200, Day) }, "Band", "Song", 200 + SongLibrary.ImportedToleranceSec + 1));
        Assert.Null(SongLibrary.Find(new[] { Learned(200, Day) }, "Band", "Song", 207));
        Assert.Null(SongLibrary.Find(new[] { Imported(200, Day) }, "Other Band", "Song", 200));
    }

    [Fact]
    public void A_close_match_wins_over_a_loose_imported_one()
    {
        var close = Learned(206, Day);
        var loose = Imported(200, Day.AddDays(1));
        Assert.Same(close, SongLibrary.Find(new[] { loose, close }, "Band", "Song", 207));
    }

    [Fact]
    public void An_imported_chart_replaces_an_older_learned_one_on_the_setlist()
    {
        var learned = Learned(200, Day);
        var imported = Imported(203, Day.AddDays(1));
        var other = Learned(100, Day, "Other");

        var shown = SongLibrary.Dedupe(new[] { learned, imported, other });

        Assert.Equal(new[] { imported, other }, shown);
    }

    [Fact]
    public void Learning_again_after_importing_puts_the_learned_chart_back_in_front()
    {
        var imported = Imported(203, Day);
        var relearned = Learned(200, Day.AddDays(1));
        Assert.Equal(new[] { relearned }, SongLibrary.Dedupe(new[] { imported, relearned }));
    }

    [Fact]
    public void A_downloaded_hand_made_chart_always_wins_and_duplicate_imports_collapse()
    {
        var downloaded = Entry("Band", "Song", 200, ChartOrigin.Authored, false, Day, "catalog");
        var imported = Imported(200, Day.AddDays(1));
        Assert.Equal(new[] { downloaded }, SongLibrary.Dedupe(new[] { downloaded, imported }));

        var older = Imported(0, Day, path: "a");
        var newer = Imported(200, Day.AddDays(1), path: "b");
        Assert.Equal(new[] { newer }, SongLibrary.Dedupe(new[] { older, newer }));
    }

    [Fact]
    public void Different_songs_and_far_apart_lengths_are_both_kept()
    {
        var learned = Learned(200, Day);
        var differentEdit = Imported(260, Day.AddDays(1));
        Assert.Equal(2, SongLibrary.Dedupe(new[] { learned, differentEdit }).Count);
    }
}
