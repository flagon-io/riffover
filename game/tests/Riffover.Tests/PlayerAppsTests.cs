using Riffover.Bridge;

namespace Riffover.Tests;

/// <summary>
/// App ids here are made up, in the shapes Windows reports them. Real names come from Windows at
/// runtime (<see cref="PlayerApps.NameLookup"/>); without a lookup the id is cleaned up.
/// </summary>
[Collection(nameof(PlayerAppsTests))]
public class PlayerAppsTests
{
    public PlayerAppsTests()
    {
        PlayerApps.NameLookup = null;
        PlayerApps.ClearCache();
    }

    [Theory]
    [InlineData("tuneplayer.exe", "Tuneplayer")]
    [InlineData("WavePlayer.exe", "WavePlayer")]
    [InlineData("Contoso.TunesWin_abc123xyz!App", "TunesWin")]
    [InlineData("Contoso.Tunes_abc123!Tunes", "Tunes")]
    [InlineData(@"C:\Program Files\Foo\coolplayer.exe", "Coolplayer")]
    [InlineData("", "")]
    public void DisplayName_cleans_up_app_ids_without_a_lookup(string appId, string expected) =>
        Assert.Equal(expected, PlayerApps.DisplayName(appId));

    [Fact]
    public void DisplayName_prefers_the_name_windows_gives()
    {
        PlayerApps.NameLookup = id => id == "Contoso.Tunes_abc123!App" ? "Contoso Tunes" : null;
        Assert.Equal("Contoso Tunes", PlayerApps.DisplayName("Contoso.Tunes_abc123!App"));
        Assert.Equal("Waveplayer", PlayerApps.DisplayName("waveplayer.exe"));
    }

    [Fact]
    public void A_failing_lookup_falls_back_to_the_id()
    {
        PlayerApps.NameLookup = _ => throw new InvalidOperationException("boom");
        Assert.Equal("Waveplayer", PlayerApps.DisplayName("waveplayer.exe"));
    }

    [Theory]
    [InlineData("chrome.exe", true)]
    [InlineData("MSEdge", true)]
    [InlineData("308046B0AF4A39CB", true)]
    [InlineData("tuneplayer.exe", false)]
    public void IsBrowser(string appId, bool expected) => Assert.Equal(expected, PlayerApps.IsBrowser(appId));

    [Fact]
    public void ProcessNames_for_a_desktop_exe() =>
        Assert.Equal(new[] { "tuneplayer", "Tuneplayer" }, PlayerApps.ProcessNames("tuneplayer.exe"));

    [Fact]
    public void Key_comes_from_the_id_not_the_display_name()
    {
        PlayerApps.NameLookup = _ => "Some Localized Name";
        Assert.Equal("tunes", PlayerApps.Key("Contoso.Tunes_abc123!App"));
        Assert.Equal("tuneplayer", PlayerApps.Key("TunePlayer.exe"));
    }
}
