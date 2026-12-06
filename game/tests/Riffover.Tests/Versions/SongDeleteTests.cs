using Riffover.Game;
using Xunit;

namespace Riffover.Tests.Versions;

/// <summary>Deleting a song in one go, or one version of it: what goes, what stays, and what the confirmation says.</summary>
public sealed class SongDeleteTests
{
    private const long TwoMb = 2_480_000;

    [Fact]
    public void A_charted_song_goes_with_every_version_and_scores_stay()
    {
        var plan = SongDelete.Plan(new SongDeleteFacts("Midnight Static", SongOrigin.Charted, 4, TwoMb));

        Assert.True(plan.Allowed);
        Assert.Equal(SongParts.ChartFolder | SongParts.Versions, plan.Removes);
        Assert.True(plan.Keeps.HasFlag(SongParts.Scores));
        Assert.True(plan.Keeps.HasFlag(SongParts.ListEntries));
        Assert.Equal("DELETE “MIDNIGHT STATIC”?", plan.Title);
        Assert.Contains("All 4 versions of its chart go from this PC (2.4 MB)", plan.Body);
        Assert.Contains("Your scores stay", plan.Body);
        Assert.Equal(SongDelete.CantUndo, plan.Note);
        Assert.Equal("DELETE", plan.Action);
    }

    [Fact]
    public void A_song_with_one_chart_says_its_chart()
    {
        var plan = SongDelete.Plan(new SongDeleteFacts("Solo", SongOrigin.Charted, 1, 9_000));

        Assert.Equal(SongParts.ChartFolder, plan.Removes);
        Assert.StartsWith("Its chart goes from this PC (9 KB).", plan.Body);
    }

    [Fact]
    public void A_free_song_takes_its_music_too()
    {
        var plan = SongDelete.Plan(new SongDeleteFacts("Free One", SongOrigin.FreeSong, 2, TwoMb));

        Assert.Equal(SongParts.ChartFolder | SongParts.Music | SongParts.Versions, plan.Removes);
        Assert.Contains("Its music and all 2 versions of its chart go", plan.Body);
        Assert.Contains("download it again any time from EXPLORE", plan.Body);
    }

    [Fact]
    public void A_source_package_goes_and_explore_forgets_it_was_installed()
    {
        var plan = SongDelete.Plan(new SongDeleteFacts("Got It", SongOrigin.FromSource, 0, TwoMb, "Sample Source", Package: true));

        Assert.Equal(SongParts.Package | SongParts.InstallRecord, plan.Removes);
        Assert.Contains("It goes from this PC", plan.Body);
        Assert.Contains("get it again any time from Sample Source", plan.Body);
    }

    [Fact]
    public void A_source_chart_in_riffovers_folder_goes_with_its_record()
    {
        var plan = SongDelete.Plan(new SongDeleteFacts("Chart Only", SongOrigin.FromSource, 1, 9_000, ""));

        Assert.Equal(SongParts.ChartFolder | SongParts.InstallRecord, plan.Removes);
        Assert.Contains("from its source", plan.Body);
    }

    [Fact]
    public void Songs_in_your_own_songs_folder_are_never_deleted()
    {
        var plan = SongDelete.Plan(new SongDeleteFacts("Mine", SongOrigin.SongsFolder, 0, TwoMb), "FORGET");

        Assert.False(plan.Allowed);
        Assert.Equal(SongParts.None, plan.Removes);
        Assert.True(plan.Keeps.HasFlag(SongParts.PlayerFiles));
        Assert.Contains("never deletes your own files", plan.Body);
    }

    [Fact]
    public void Forget_uses_its_own_word()
    {
        var plan = SongDelete.Plan(new SongDeleteFacts("Midnight Static", SongOrigin.Charted, 1, 1), "FORGET");

        Assert.Equal("FORGET “MIDNIGHT STATIC”?", plan.Title);
        Assert.Equal("FORGET", plan.Action);
    }

    [Fact]
    public void A_published_song_says_the_listing_stays_up()
    {
        var plan = SongDelete.Plan(new SongDeleteFacts("Out There", SongOrigin.Charted, 3, TwoMb, PublishedVersion: 2));

        Assert.True(plan.Keeps.HasFlag(SongParts.ExploreListing));
        Assert.False(plan.Removes.HasFlag(SongParts.ExploreListing));
        Assert.Contains("Version 2 is on Explore and stays there", plan.Note);
        Assert.Contains("TAKE IT DOWN", plan.Note);
    }

    [Fact]
    public void A_version_waiting_for_review_says_so()
    {
        var plan = SongDelete.Plan(new SongDeleteFacts("Out There", SongOrigin.Charted, 3, TwoMb, PublishedVersion: 3, PublishPending: true));

        Assert.Contains("Version 3 is waiting for review on Explore", plan.Note);
    }

    [Fact]
    public void Deleting_a_version_not_in_use_takes_it_and_its_scores()
    {
        var song = new SongDeleteFacts("Midnight Static", SongOrigin.Charted, 4, TwoMb);
        var plan = SongDelete.Version(new[] { 4, 3, 2, 1 }, 2, inUse: 4, bytes: 262_000, song);

        Assert.Equal(SongParts.Versions, plan.Removes);
        Assert.Equal("DELETE VERSION 2?", plan.Title);
        Assert.Equal("Version 2 and its scores go (256 KB). Your best on the song stays.", plan.Body);
    }

    [Fact]
    public void Deleting_the_version_in_use_switches_play_to_the_newest_other()
    {
        var song = new SongDeleteFacts("Midnight Static", SongOrigin.Charted, 3, TwoMb);
        var plan = SongDelete.Version(new[] { 5, 3, 1 }, 5, inUse: 5, bytes: 1_000, song);

        Assert.StartsWith("PLAY switches to version 3, then version 5", plan.Body);
        Assert.Equal(3, SongDelete.NextInUse(new[] { 5, 3, 1 }, 5));
    }

    [Fact]
    public void Deleting_the_only_version_deletes_the_song()
    {
        var song = new SongDeleteFacts("Midnight Static", SongOrigin.Charted, 1, TwoMb);
        var plan = SongDelete.Version(new[] { 1 }, 1, inUse: 1, bytes: 9_000, song);

        Assert.Null(SongDelete.NextInUse(new[] { 1 }, 1));
        Assert.Equal(SongParts.ChartFolder, plan.Removes);
        Assert.StartsWith("It's the only version, so the song goes too.", plan.Body);
        Assert.Equal("DELETE “MIDNIGHT STATIC”?", plan.Title);
    }

    [Fact]
    public void Deleting_the_published_version_warns_the_listing_stays()
    {
        var song = new SongDeleteFacts("Out There", SongOrigin.Charted, 3, TwoMb, PublishedVersion: 2);

        Assert.Contains("stays there", SongDelete.Version(new[] { 3, 2, 1 }, 2, 3, 1_000, song).Note);
        Assert.Equal(SongDelete.CantUndo, SongDelete.Version(new[] { 3, 2, 1 }, 1, 3, 1_000, song).Note);
    }
}
