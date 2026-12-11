using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Riffover.Audio;
using Riffover.Bridge;

namespace Riffover.Tests.Bridge;

/// <summary>Following a Linux music app (MPRIS) without D-Bus: app ids, snapshots, which player, its audio stream, and restarting a song.</summary>
public class MprisTests
{
    [Theory]
    [InlineData("org.mpris.MediaPlayer2.spotify", "spotify")]
    [InlineData("org.mpris.MediaPlayer2.firefox.instance_1_23", "firefox")]
    [InlineData("org.mpris.MediaPlayer2.chromium.instance12345", "chromium")]
    [InlineData("org.mpris.MediaPlayer2.vlc", "vlc")]
    [InlineData("org.mpris.MediaPlayer2.mpv", "mpv")]
    [InlineData("org.mpris.MediaPlayer2.", null)]
    [InlineData("org.freedesktop.Notifications", null)]
    [InlineData(":1.42", null)]
    public void App_ids_come_from_bus_names_without_a_browsers_instance(string bus, string? expected) =>
        Assert.Equal(expected, Mpris.AppIdOf(bus));

    [Fact]
    public void A_players_properties_become_a_snapshot_in_seconds()
    {
        var at = DateTimeOffset.UtcNow;
        var s = Mpris.ToSnapshot("spotify", new MprisState("Playing", "Metal Madness", new[] { "Sectoid", "", "Guest" }, "Album", 241_500_000, 30_250_000, true, true, "/track/1"), at);
        Assert.Equal("Metal Madness", s.Title);
        Assert.Equal("Sectoid, Guest", s.Artist);
        Assert.Equal(PlaybackState.Playing, s.State);
        Assert.Equal(241.5, s.DurationSec, 6);
        Assert.Equal(30.25, s.PositionSec, 6);
        Assert.Equal(at, s.PositionUpdatedAt);
        Assert.True(s.CanSeek);

        var noControl = Mpris.ToSnapshot("x", new MprisState("Paused", "T", Array.Empty<string>(), "", 0, -5, true, false, ""), at);
        Assert.False(noControl.CanSeek); // a player that can't be controlled can't be sought either
        Assert.Equal(0, noControl.PositionSec);
        Assert.Equal(PlaybackState.Paused, noControl.State);
        Assert.Equal(PlaybackState.Unknown, Mpris.StateOf("Buffering"));
    }

    [Fact]
    public void The_player_that_started_playing_last_is_followed_unless_one_is_locked_or_pinned()
    {
        var now = DateTimeOffset.UtcNow;
        var players = new List<(string, bool)> { ("vlc", true), ("spotify", true), ("firefox", false) };
        var started = new Dictionary<string, DateTimeOffset> { ["vlc"] = now.AddMinutes(-5), ["spotify"] = now.AddSeconds(-10), ["firefox"] = now };
        Assert.Equal("spotify", Mpris.Choose(players, started, null, null, out var missing));
        Assert.Null(missing);
        Assert.Equal("vlc", Mpris.Choose(players, started, null, "VLC", out _));
        Assert.Equal("firefox", Mpris.Choose(players, started, "firefox", "vlc", out _)); // the lock beats the pin

        Assert.Null(Mpris.Choose(players, started, null, "rhythmbox", out missing)); // a pin that isn't open is none, not another app
        Assert.Equal("rhythmbox", missing);

        // Nobody playing: the one that played last.
        var paused = new List<(string, bool)> { ("vlc", false), ("firefox", false) };
        Assert.Equal("firefox", Mpris.Choose(paused, started, null, null, out _));
        Assert.Null(Mpris.Choose(new List<(string, bool)>(), started, null, null, out _));
    }

    [Fact]
    public void The_players_audio_is_its_process_or_a_child_then_its_name()
    {
        var inputs = new List<PulseRecorder.SinkInput>
        {
            new(10, 500, "Notifications", "gnome-shell", "", false),
            new(11, 901, "Firefox", "firefox", "", true),
            new(12, 902, "Firefox", "firefox", "", false),
            new(13, 0, "Spotify", "spotify", "com.spotify.Client", false),
        };
        Assert.Equal(12u, PulseRecorder.Pick(inputs, new HashSet<int> { 900, 901, 902 }, "firefox", "Firefox")!.Index); // the playing one of its two
        Assert.Equal(13u, PulseRecorder.Pick(inputs, new HashSet<int> { 4242 }, "spotify", "Spotify")!.Index); // a sandboxed player: by name
        Assert.Null(PulseRecorder.Pick(inputs, new HashSet<int>(), "rhythmbox", "Rhythmbox"));
        Assert.Null(PulseRecorder.Pick(inputs, new HashSet<int>(), "mp", "")); // too short to match on
    }

    [Fact]
    public async Task Restarting_seeks_when_it_lands_else_goes_back_a_track_and_recovers()
    {
        MediaSnapshot Track(string title, double pos, bool canSeek = true) =>
            new("app", title, "Artist", "", PlaybackState.Playing, pos, 200, DateTimeOffset.UtcNow, canSeek);

        // A seek that lands.
        var current = Track("Song", 90);
        Assert.True(await MediaRestart.RunAsync(() => current, p => { current = Track("Song", p); return Task.FromResult(true); },
            () => Task.FromResult(false), () => Task.FromResult(false)));

        // No seeking; Previous goes back a track, Next returns to the song's top.
        current = Track("Song", 90, canSeek: false);
        var steps = new List<string>();
        Assert.True(await MediaRestart.RunAsync(() => current, _ => Task.FromResult(false),
            () => { steps.Add("previous"); current = Track("Other", 0, false); return Task.FromResult(true); },
            () => { steps.Add("next"); current = Track("Song", 0, false); return Task.FromResult(true); }));
        Assert.Equal(new[] { "previous", "next" }, steps);
    }
}
