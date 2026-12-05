using Riffover.Bridge;
using Riffover.Charts;

namespace Riffover.Tests;

public class TrackKeysTests
{
    [Theory]
    [InlineData("  Guns N’ Roses ", "Sweet Child O’ Mine", 355.6, "guns n' roses|sweet child o' mine|356")]
    [InlineData("AC/DC", "Back In  Black – Live", 0, "ac/dc|back in black - live|0")]
    [InlineData("Ｑｕｅｅｎ", "Bohemian Rhapsody", 354.5, "queen|bohemian rhapsody|355")]
    [InlineData("A|B", "x", 1, "a/b|x|1")]
    public void Make_normalizes_case_unicode_quotes_dashes_and_spacing(string artist, string title, double seconds, string expected) =>
        Assert.Equal(expected, TrackKeys.Make(artist, title, seconds));

    [Theory]
    [InlineData("Come Together - Remastered 2009")]
    [InlineData("Come Together - Remastered")]
    [InlineData("Come Together - 2009 Remaster")]
    [InlineData("Come Together - 2009 Remastered Version")]
    [InlineData("Come Together - Digital Remaster")]
    [InlineData("Come Together (Remastered)")]
    [InlineData("Come Together (2009 Remaster)")]
    [InlineData("Come Together [Remastered 2009]")]
    [InlineData("Come Together (Re-Mastered)")]
    [InlineData("COME TOGETHER – REMASTERED 2009")]
    public void Titles_lose_remaster_tags(string title) =>
        Assert.Equal("come together", TrackKeys.NormalizeTitle(title));

    [Theory]
    [InlineData("Layla - Live", "layla - live")]
    [InlineData("Layla (Acoustic)", "layla (acoustic)")]
    [InlineData("Layla - Demo", "layla - demo")]
    [InlineData("Layla - Radio Edit", "layla - radio edit")]
    [InlineData("Layla (Single Version)", "layla (single version)")]
    [InlineData("Layla - Live - Remastered 2011", "layla - live")]
    [InlineData("Layla (2011 Remaster) - Live", "layla - live")]
    [InlineData("Remastered", "remastered")] // a song actually called that
    [InlineData("Remaster Me - Live", "remaster me - live")]
    public void Live_acoustic_demo_edit_and_version_tags_are_kept(string title, string expected) =>
        Assert.Equal(expected, TrackKeys.NormalizeTitle(title));

    [Theory]
    [InlineData("Song (ft. Someone)")]
    [InlineData("Song (Ft Someone)")]
    [InlineData("Song (featuring Someone)")]
    [InlineData("Song (Feat. Someone)")]
    [InlineData("Song [feat. Someone]")]
    [InlineData("Song [Featuring  Someone ]")]
    public void Featured_credits_are_written_one_way_in_titles(string title) =>
        Assert.Equal("song (feat. someone)", TrackKeys.NormalizeTitle(title));

    [Theory]
    [InlineData("Artist ft. Someone")]
    [InlineData("Artist Featuring Someone")]
    [InlineData("Artist feat Someone")]
    public void Featured_credits_are_written_one_way_in_artists(string artist) =>
        Assert.Equal("artist feat. someone", TrackKeys.NormalizeArtist(artist));

    [Theory]
    [InlineData("Feather", "feather")]
    [InlineData("Left Behind", "left behind")]
    [InlineData("Defeat", "defeat")]
    [InlineData("Craft", "craft")]
    public void Feat_only_matches_whole_words(string title, string expected) =>
        Assert.Equal(expected, TrackKeys.NormalizeTitle(title));

    [Fact]
    public void Same_recording_from_two_apps_gets_the_same_key()
    {
        var fromOneApp = TrackKeys.Make("The Beatles", "Come Together - Remastered 2009", 259.9);
        var fromAnother = TrackKeys.Make("The Beatles", "Come Together (2009 Remaster)", 260.1);
        Assert.Equal(fromOneApp, fromAnother);
    }

    [Fact]
    public void Normalization_is_idempotent()
    {
        var once = TrackKeys.NormalizeTitle("Song - 2011 Remaster [ft. X]");
        Assert.Equal(once, TrackKeys.NormalizeTitle(once));
    }

    [Fact]
    public void Snapshot_key_ignores_the_app()
    {
        var a = new MediaSnapshot("tuneplayer.exe", "Song", "Band", "", PlaybackState.Playing, 0, 200.2, DateTimeOffset.UtcNow, true);
        var b = a with { AppId = "Contoso.TunesWin_abc123xyz!App" };
        Assert.Equal(a.TrackKey, b.TrackKey);
    }
}
