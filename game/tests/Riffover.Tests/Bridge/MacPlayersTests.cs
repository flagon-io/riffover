using Riffover.Audio;
using Riffover.Bridge;

namespace Riffover.Tests.Bridge;

/// <summary>Reading the macOS monitor's lines, and the words the game uses for what went wrong.</summary>
public class MacPlayersTests
{
    [Fact]
    public void A_monitor_line_gives_the_players_and_their_states()
    {
        var tick = MacPlayers.Parse("""
            {"players":[{"id":"com.example.player","name":"Player","pid":412},{"id":"com.example.other","name":"Other","pid":99}],
             "states":{"com.example.player":{"state":"playing","pos":12.5,"dur":215.3,"title":"Song","artist":"Band","album":"Record"},
                       "com.example.other":{"error":"Error: Not authorized to send Apple events to Other. (-1743)"}}}
            """.ReplaceLineEndings(""));

        Assert.NotNull(tick);
        Assert.Equal(new[] { new MacPlayer("com.example.player", "Player", 412), new MacPlayer("com.example.other", "Other", 99) }, tick!.Players);
        var s = tick.States["COM.EXAMPLE.PLAYER"]; // bundle ids match ignoring case
        Assert.Equal(PlaybackState.Playing, MacPlayers.StateOf(s.State));
        Assert.Equal(("Song", "Band", "Record", 12.5, 215.3), (s.Title, s.Artist, s.Album, s.Position, s.Duration));
        Assert.Contains("-1743", tick.States["com.example.other"].Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("osascript: warning")]
    [InlineData("{\"players\":[")]
    public void Anything_else_on_the_output_is_skipped(string line) => Assert.Null(MacPlayers.Parse(line));

    [Fact]
    public void A_player_without_a_name_is_named_by_its_id_and_one_without_an_id_is_dropped()
    {
        var tick = MacPlayers.Parse("{\"players\":[{\"id\":\"com.example.player\"},{\"name\":\"No id\"}],\"states\":{}}")!;
        Assert.Equal(new[] { new MacPlayer("com.example.player", "com.example.player", 0) }, tick.Players);
    }

    [Theory]
    [InlineData(215.3, 215.3)]
    [InlineData(215300, 215.3)] // some players give milliseconds
    [InlineData(36_000, 36_000)] // ten hours in seconds is still seconds
    [InlineData(-1, 0)]
    public void Lengths_in_milliseconds_become_seconds(double given, double seconds) => Assert.Equal(seconds, MacPlayers.Seconds(given), 6);

    [Theory]
    [InlineData("playing", PlaybackState.Playing)]
    [InlineData("fast forwarding", PlaybackState.Playing)]
    [InlineData("Paused", PlaybackState.Paused)]
    [InlineData("stopped", PlaybackState.Stopped)]
    [InlineData("", PlaybackState.Unknown)]
    public void States_map(string state, PlaybackState expected) => Assert.Equal(expected, MacPlayers.StateOf(state));

    [Fact]
    public void A_snapshot_carries_the_track_in_seconds()
    {
        var at = DateTimeOffset.UtcNow;
        var snap = MacPlayers.ToSnapshot("com.example.player", new MacPlayerState("paused", 30, 200_000, "Song", "Band", "Record"), at);
        Assert.Equal(("com.example.player", "Song", "Band", PlaybackState.Paused, 30.0, 200.0, at, true),
            (snap.AppId, snap.Title, snap.Artist, snap.State, snap.PositionSec, snap.DurationSec, snap.PositionUpdatedAt, snap.CanSeek));
    }

    [Fact]
    public void Errors_say_what_to_do()
    {
        Assert.Contains("Privacy & Security → Automation", MacPlayers.ErrorText("Player", "Error: Not authorized to send Apple events to Player. (-1743)"));
        Assert.Equal("Player isn't open.", MacPlayers.ErrorText("Player", "not running (-600)"));
        Assert.Contains("Screen & System Audio Recording", MacAudioRecorder.ErrorText("The user declined TCCs for application, window, display capture (-3801)"));
        Assert.Contains("macOS 13", MacAudioRecorder.ErrorText("needs macOS 13 or later"));
        Assert.Equal("Couldn't listen to the music app: no display", MacAudioRecorder.ErrorText("no display"));
    }

    [Fact]
    public void The_scripts_are_in_the_assembly()
    {
        foreach (var name in new[] { "mac-monitor.js", "mac-command.js" })
        {
            using var stream = typeof(MacMediaBridge).Assembly.GetManifestResourceStream(name);
            Assert.NotNull(stream);
            Assert.Contains("function run(argv)", new StreamReader(stream!).ReadToEnd());
        }
    }

    [Fact]
    public void The_monitor_says_which_player_it_is_asking()
    {
        Assert.Equal("com.example.player", MacPlayers.AskingOf("{\"asking\":\"com.example.player\"}"));
        Assert.Null(MacPlayers.AskingOf("{\"players\":[],\"states\":{}}"));
        Assert.Null(MacPlayers.AskingOf("{\"asking\":"));
        Assert.Null(MacPlayers.AskingOf("{\"asking\":\"\"}"));
    }
}
