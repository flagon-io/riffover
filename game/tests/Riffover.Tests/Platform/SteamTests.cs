using System.Text;
using Riffover.Platform;

namespace Riffover.Tests.Platform;

public sealed class SteamTests
{
    private const uint Own = 1234560;

    [Theory]
    [InlineData(null, null, SteamStart.Standalone)]
    [InlineData("", "", SteamStart.Standalone)]
    [InlineData("junk", "-1", SteamStart.Standalone)]
    [InlineData(null, "15416496942489796608", SteamStart.Shortcut)] // as in Steam's own log for a game added by hand
    [InlineData("0", "15416496942489796608", SteamStart.Shortcut)]
    [InlineData("1234560", "15416496942489796608", SteamStart.Shortcut)] // the shortcut is what was started
    [InlineData("1234560", "1234560", SteamStart.App)]
    [InlineData("1234560", null, SteamStart.App)]
    [InlineData("404790", "404790", SteamStart.Standalone)] // started by another program on Steam, and inherited
    public void Reads_how_it_was_started(string? app, string? game, SteamStart start) =>
        Assert.Equal(start, SteamLaunch.Read(n => n == "SteamAppId" ? app : n == "SteamGameId" ? game : null, Own).Start);

    [Fact]
    public void No_copy_is_Steams_before_there_is_an_app_id() =>
        Assert.Equal(SteamStart.Standalone, SteamLaunch.Read(_ => "0", own: 0).Start);

    [Theory]
    [InlineData("menu", null, true, "In the menus", "")]
    [InlineData("playing", null, true, "Playing a song", "")]
    [InlineData("room", "K7Q2MX", true, "In a room", "riffover://room/K7Q2MX")]
    [InlineData("room", null, true, "In a room", "")] // CODE ONLY, full, or on this network
    [InlineData("room", "K7Q2MX", false, "", "")] // SHOW FRIENDS I'M ONLINE is off
    public void Shows_friends_what_they_may_see(string activity, string? code, bool shown, string status, string connect) =>
        Assert.Equal(new SteamPresence(status, connect), SteamPresence.For(activity, code, shown));

    [Fact]
    public void An_invite_opens_the_room_running_or_not()
    {
        var connect = SteamPresence.LinkTo("K7Q2MX");
        Assert.True(SteamPresence.TryJoin(connect, out var link));
        Assert.Equal("K7Q2MX", link.Id);
        Assert.Equal(link, DeepLink.FindIn(["Riffover.exe", connect])); // Steam starts the game with it
    }

    [Theory]
    [InlineData("")]
    [InlineData("+connect 1.2.3.4")]
    [InlineData("riffover://song/muldjord-armygeddon")]
    [InlineData("riffover://add-source?url=https%3A%2F%2Fcharts.example.com")]
    public void A_friend_can_only_send_a_room(string connect) => Assert.False(SteamPresence.TryJoin(connect, out _));

    [Fact]
    public void Reads_Steams_callbacks()
    {
        var data = new byte[8 + 256];
        Encoding.UTF8.GetBytes("riffover://room/K7Q2MX").CopyTo(data, 8);
        Assert.Equal("riffover://room/K7Q2MX", SteamApi.JoinIn(data));
        Assert.Null(SteamApi.JoinIn(new byte[8]));
        Assert.True(SteamApi.OverlayIn([1, 1, 0, 0]));
        Assert.False(SteamApi.OverlayIn([0, 1, 0, 0]));
        Assert.Null(SteamApi.OverlayIn([]));
    }

    [Fact]
    public void Goes_on_without_the_library_or_with_a_broken_one()
    {
        var folder = Directory.CreateTempSubdirectory("riffover-steam");
        try
        {
            Assert.Null(SteamApi.TryStart([folder.FullName], out var missing));
            Assert.Contains(SteamApi.LibraryName, missing);
            File.WriteAllText(Path.Combine(folder.FullName, SteamApi.LibraryName), "not a library");
            Assert.Null(SteamApi.TryStart([folder.FullName], out var broken));
            Assert.NotEmpty(broken);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
