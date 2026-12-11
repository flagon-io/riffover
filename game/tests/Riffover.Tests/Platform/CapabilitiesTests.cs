using Riffover.Online;
using Riffover.Platform;

namespace Riffover.Tests.Platform;

/// <summary>What each OS can do, the coming-soon copy, and the cross-platform sign-in file and link handler.</summary>
public class CapabilitiesTests
{
    [Fact]
    public void Windows_has_every_feature_and_macos_and_linux_the_music_app()
    {
        Assert.Equal(new OsFeatures(true, true, true, true), Capabilities.For(OsKind.Windows));
        Assert.Equal(new OsFeatures(MusicApp: true, SystemAudio: true, XboxOneGuitars: false, GuitarExtras: false), Capabilities.For(OsKind.Linux));
        Assert.Equal(new OsFeatures(MusicApp: true, SystemAudio: true, XboxOneGuitars: false, GuitarExtras: false), Capabilities.For(OsKind.MacOS));
        Assert.Equal(default, Capabilities.For(OsKind.Other));
    }

    [Fact]
    public void A_feature_needs_both_the_os_and_the_build()
    {
        var all = new OsFeatures(true, true, true, true);
        Assert.Equal(all, Capabilities.Effective(OsKind.Windows, all));
        Assert.Equal(default, Capabilities.Effective(OsKind.Windows, default));
        Assert.Equal(new OsFeatures(true, true, false, false), Capabilities.Effective(OsKind.MacOS, all)); // a Windows build pretending to be macOS
        Assert.Equal(default, Capabilities.Effective(OsKind.Other, all));
        Assert.Equal(new OsFeatures(true, true, false, false), Capabilities.Effective(OsKind.Linux, all)); // the guitars' extras are Windows-only
    }

    [Fact]
    public void Tests_build_without_the_windows_parts_but_with_the_macos_and_linux_ones()
    {
        // The test project targets plain net11.0, like a macOS or Linux build of the game.
        Assert.Equal(new OsFeatures(MusicApp: true, SystemAudio: true, XboxOneGuitars: false, GuitarExtras: false), Capabilities.Built);
        Assert.False(Capabilities.XboxOneGuitars);
    }

    [Theory]
    [InlineData("macos", OsKind.MacOS)]
    [InlineData("Mac", OsKind.MacOS)]
    [InlineData(" linux ", OsKind.Linux)]
    [InlineData("windows", OsKind.Windows)]
    [InlineData("amiga", null)]
    [InlineData(null, null)]
    public void Pretend_os_names_parse(string? name, OsKind? expected) => Assert.Equal(expected, Capabilities.Parse(name));

    [Fact]
    public void Coming_soon_copy_names_the_os()
    {
        Assert.Equal("COMING SOON ON MACOS", Capabilities.SoonBadge(OsKind.MacOS));
        Assert.Equal("COMING SOON ON LINUX", Capabilities.SoonBadge(OsKind.Linux));
        Assert.True(Capabilities.IsSoonBadge(Capabilities.SoonBadge(OsKind.Linux)));
        Assert.False(Capabilities.IsSoonBadge("COMING SOON"));
        Assert.Equal(
            "Learning songs from your music app is Windows-only for now; it's coming to macOS. RECORD and EDIT work on songs with their own audio.",
            Capabilities.MusicAppSoonHint(OsKind.MacOS));
    }

    [Fact]
    public void Owner_only_token_file_round_trips_and_clears()
    {
        var dir = Path.Combine(Path.GetTempPath(), "riffover-token-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new OwnerOnlyFileTokenStore(Path.Combine(dir, "account.json"));
            Assert.True(store.Persistent);
            Assert.Null(store.Load());
            var tokens = new AccountTokens { AccessToken = "a", RefreshToken = "r1", Username = "sample-player", AccessExpiresAt = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc) };
            store.Save(tokens);
            store.Save(tokens with { RefreshToken = "r2" }); // rotates in place
            Assert.Equal("r2", store.Load()!.RefreshToken);
            Assert.False(File.Exists(store.FilePath + ".part"));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(store.FilePath));
                File.SetUnixFileMode(store.FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
                Assert.NotNull(store.Load()); // and loading tightens it again
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(store.FilePath));
            }

            store.Clear();
            Assert.Null(store.Load());
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }

    [Fact]
    public void Desktop_entry_quotes_the_path()
    {
        Assert.Equal("\"/home/sam/Games/Riffover/Riffover.x86_64\"", UrlProtocol.QuoteExec("/home/sam/Games/Riffover/Riffover.x86_64"));
        Assert.Equal(@"""/opt/my \\$game\\""x\\`y\\\\z 100%%""", UrlProtocol.QuoteExec("/opt/my $game\"x`y\\z 100%"));
        var entry = UrlProtocol.DesktopEntryFor("/opt/Riffover/Riffover.x86_64");
        Assert.Contains("Exec=\"/opt/Riffover/Riffover.x86_64\" %u\n", entry);
        Assert.Contains("MimeType=x-scheme-handler/riffover;\n", entry);
        Assert.Contains("NoDisplay=true\n", entry);
    }
}
