using Riffover.Platform;

namespace Riffover.Tests.Platform;

/// <summary>Crash reports keep paths useful but take the home folder and the username out.</summary>
public class CrashScrubTests
{
    [Theory]
    [InlineData(@"Could not open C:\Users\jane\Music\Riffover\song.ini", @"Could not open ~\Music\Riffover\song.ini")]
    [InlineData(@"at D:/Users/Jane Doe/AppData/Roaming/Riffover/settings.json", @"at ~/AppData/Roaming/Riffover/settings.json")]
    [InlineData("missing /home/jane/.local/share/Riffover/charts/a.json", "missing ~/.local/share/Riffover/charts/a.json")]
    [InlineData("missing /Users/jane/Library/Application Support/Riffover", "missing ~/Library/Application Support/Riffover")]
    [InlineData(@"home is C:\Users\jane", @"home is ~")]
    public void Takes_the_home_folder_out_of_paths(string text, string scrubbed)
    {
        Assert.Equal(scrubbed, new CrashScrub().Scrub(text));
    }

    [Theory]
    [InlineData("Index was outside the bounds of the array.")]
    [InlineData(@"res://src/Main.cs, C:\Program Files\Riffover\Riffover.exe")]
    [InlineData("/usr/lib/libc.so.6")]
    public void Leaves_other_text_alone(string text)
    {
        Assert.Equal(text, new CrashScrub().Scrub(text));
    }

    [Fact]
    public void Blanks_the_username_as_a_whole_word_in_any_case()
    {
        var scrub = new CrashScrub();
        scrub.SetPersonal(new[] { "rockstar", "Rock Star", "ab", "" });
        Assert.Equal("signed in as [redacted] ([redacted])", scrub.Scrub("signed in as RockStar (Rock Star)"));
        Assert.Equal("rockstars stay", scrub.Scrub("rockstars stay")); // part of a longer word
        Assert.Equal("ab stays: too short to be sure", scrub.Scrub("ab stays: too short to be sure"));
    }

    [Fact]
    public void Null_and_empty_pass_through()
    {
        var scrub = new CrashScrub();
        Assert.Null(scrub.Scrub(null));
        Assert.Equal("", scrub.Scrub(""));
    }
}
