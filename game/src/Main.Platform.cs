using System;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Platform;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// What this OS can do (<see cref="Capabilities"/>), as the menus show it. Where the game can't follow the music app (an
/// OS it doesn't ship for; Windows, macOS and Linux all can), everything that needs it is a disabled row with a COMING
/// SOON badge and a line saying so: CREATE (AUTO CHART, RECORD over what's playing, GET CHART for it), AUTO CHART AGAIN, RECORD and EDIT
/// on songs without their own audio, MUSIC APP, START DELAY and SONG AUDIO in Settings, and playing a song that has no
/// audio of its own. Everything else works the same: PLAY and EXPLORE with songs that have their own audio, RECORD,
/// EDIT, versions, YOUR CHARTS and PUBLISH on those songs, local multiplayer, drum kits and the account.
/// </summary>
public partial class Main
{
    /// <summary>
    /// Debug runs only (never an exported build): --pretend-os=macos or --pretend-os=linux makes the game behave like it
    /// does there, Windows parts left out, so its menus can be seen and shot on Windows.
    /// </summary>
    private static void InitPlatform()
    {
        if (OS.HasFeature("template"))
        {
            return;
        }

        var arg = AllCmdlineArgs().FirstOrDefault(a => a.StartsWith("--pretend-os=", StringComparison.Ordinal));
        if (arg != null && Capabilities.Parse(arg["--pretend-os=".Length..]) is { } os)
        {
            Capabilities.Pretend(os);
            GD.Print($"[platform] pretending to be {Capabilities.OsName}");
        }
    }

    /// <summary>The game can follow (and cue, and play along with) the music app on this OS.</summary>
    private static bool HasMusicApp => Capabilities.MusicApp;

    /// <summary>A song plays here: from its own audio, or along with the music app where the game can follow one.</summary>
    private bool CanPlayHere(SongEntry song) => HasMusicApp || SongHasOwnAudio(song);

    /// <summary>A row for something that needs the music app, on an OS where that's still coming.</summary>
    private static MenuEntry SoonEntry(string id, string label, string? hint = null, string value = "") =>
        new(id, new MenuItem(label, value, hint ?? Capabilities.MusicAppSoon, Enabled: false, Badge: Capabilities.Soon));

    /// <summary>What playing a song without its own audio says where the music app can't be followed yet.</summary>
    private void ToastNeedsMusicApp(SongEntry song)
    {
        _crowd.MenuBack();
        Toast($"“{Short(song.Title)}” plays along with your music app",
            $"That's coming to {Capabilities.OsName}. Songs with their own audio play right here: free songs from EXPLORE, and charts that came with their music.");
    }
}
