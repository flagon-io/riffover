using System;
using System.Threading;
using Riffover.Platform;

namespace Riffover.Tests.Platform;

public class DeepLinkTests
{
    private const string Uuid = "3f1c2a4e-9b8d-4c7e-a1f2-0d9e8c7b6a51";

    [Theory]
    [InlineData("riffover://song/muldjord-armygeddon", DeepLinkKind.Song, "muldjord-armygeddon")]
    [InlineData("riffover://song/muldjord-armygeddon/", DeepLinkKind.Song, "muldjord-armygeddon")]
    [InlineData("RIFFOVER://Song/a1", DeepLinkKind.Song, "a1")]
    [InlineData("  riffover://song/x  ", DeepLinkKind.Song, "x")]
    [InlineData("riffover://community/" + Uuid, DeepLinkKind.Community, Uuid)]
    [InlineData("riffover://community/3F1C2A4E-9B8D-4C7E-A1F2-0D9E8C7B6A51", DeepLinkKind.Community, Uuid)]
    [InlineData("riffover://room/K7Q-2MX", DeepLinkKind.Room, "K7Q2MX")]
    [InlineData("riffover://room/k7q2mx/", DeepLinkKind.Room, "K7Q2MX")]
    public void Parses_valid_links(string text, DeepLinkKind kind, string id)
    {
        Assert.True(DeepLink.TryParse(text, out var link));
        Assert.Equal(kind, link.Kind);
        Assert.Equal(id, link.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("riffover://")]
    [InlineData("riffover://song")]
    [InlineData("riffover://song/")]
    [InlineData("riffover:song/x")]
    [InlineData("riffover:/song/x")]
    [InlineData("https://song/x")]
    [InlineData("xriffover://song/x")]
    [InlineData("riffover://album/x")]
    [InlineData("riffover://song/Upper")]
    [InlineData("riffover://song/-leading")]
    [InlineData("riffover://song/a_b")]
    [InlineData("riffover://song/../evil")]
    [InlineData("riffover://song/a/b")]
    [InlineData("riffover://song/a//")]
    [InlineData("riffover://song/a?x=1")]
    [InlineData("riffover://song/a#frag")]
    [InlineData("riffover://song/a%2Fb")]
    [InlineData("riffover://song/a b")]
    [InlineData("riffover://song/a\tb")]
    [InlineData("riffover://song/caf\u00e9")]
    [InlineData("riffover://user@song/a")]
    [InlineData("riffover://song:80/a")]
    [InlineData("riffover://song/community-" + Uuid)]
    [InlineData("riffover://community/not-a-uuid")]
    [InlineData("riffover://community/" + Uuid + "0")]
    [InlineData("riffover://community/3f1c2a4e9b8d4c7ea1f20d9e8c7b6a51")]
    [InlineData("riffover://community/{3f1c2a4e-9b8d-4c7e-a1f2-0d9e8c7b6a51}")]
    [InlineData("riffover://room/K7Q-2M")]
    [InlineData("riffover://room/K7Q-2MXX")]
    [InlineData("riffover://room/K7QO2M")]
    [InlineData("riffover://room/K7-Q2MX")]
    [InlineData("riffover://room/")]
    [InlineData("--path")]
    public void Rejects_anything_else(string? text) =>
        Assert.False(DeepLink.TryParse(text, out _));

    [Fact]
    public void Rejects_overlong_links() =>
        Assert.False(DeepLink.TryParse("riffover://song/" + new string('a', 200), out _));

    [Fact]
    public void Round_trips_and_names_community_songs()
    {
        Assert.True(DeepLink.TryParse("riffover://community/" + Uuid, out var link));
        Assert.Equal("riffover://community/" + Uuid, link.ToString());
        Assert.Equal("community-" + Uuid, link.CatalogId);
        Assert.True(DeepLink.TryParse("riffover://song/abc", out var song));
        Assert.Equal("abc", song.CatalogId);
    }

    [Fact]
    public void Finds_the_link_among_engine_arguments()
    {
        var link = DeepLink.FindIn(new[] { "--path", "C:/game", "--verbose", "riffover://song/abc" });
        Assert.Equal(new DeepLink(DeepLinkKind.Song, "abc"), link);
        Assert.Null(DeepLink.FindIn(new[] { "--path", "C:/game", "res://main.tscn" }));
    }

    [Theory]
    [InlineData("--uri=\"riffover://room/K7Q2MX\"")] // as Godot writes it on macOS, quotes included
    [InlineData("--uri=riffover://room/K7Q2MX")]
    public void Finds_the_link_macos_passes_as_a_uri_argument(string arg)
    {
        Assert.Equal(new DeepLink(DeepLinkKind.Room, "K7Q2MX"), DeepLink.FindIn(new[] { "--path", "/Applications/Riffover.app", arg }));
        Assert.Null(DeepLink.FindIn(new[] { "--uri=\"https://example.com/room/K7Q2MX\"" }));
    }

    [Fact]
    public void Url_protocol_command_quotes_the_exe_and_the_link()
    {
        const string exe = @"C:\Users\Some One\AppData\Local\Programs\Riffover\Riffover.exe";
        Assert.Equal("\"" + exe + "\" \"%1\"", UrlProtocol.CommandFor(exe));
        Assert.True(UrlProtocol.IsCurrent("\"" + exe.ToUpperInvariant() + "\" \"%1\"", exe));
        Assert.False(UrlProtocol.IsCurrent("\"C:\\Other\\Riffover.exe\" \"%1\"", exe));
        Assert.False(UrlProtocol.IsCurrent(null, exe));
    }

    [Fact]
    public void Second_copy_hands_its_link_to_the_first()
    {
        var pipe = $"riffover-test-{Guid.NewGuid():N}";
        Assert.False(SingleInstance.TrySend(new DeepLink(DeepLinkKind.Song, "abc"), pipe, 300)); // nobody listening

        using var first = SingleInstance.Listen(pipe);
        Assert.NotNull(first);
        var sent = new DeepLink(DeepLinkKind.Community, Uuid);
        var ok = false;
        for (var i = 0; i < 20 && !ok; i++)
        {
            ok = SingleInstance.TrySend(sent, pipe);
        }

        Assert.True(ok);
        DeepLink? got = null;
        for (var i = 0; i < 100 && got == null; i++)
        {
            if (!first!.TryTake(out got!))
            {
                got = null;
                Thread.Sleep(20);
            }
        }

        Assert.Equal(sent, got);

        // And again: the server keeps listening after each link.
        var again = false;
        for (var i = 0; i < 20 && !again; i++)
        {
            again = SingleInstance.TrySend(new DeepLink(DeepLinkKind.Song, "second"), pipe);
        }

        Assert.True(again);
    }
}
