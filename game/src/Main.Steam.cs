using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Godot;
using Riffover.Online.Rooms;
using Riffover.Platform;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Started from Steam, the game uses what Steam has: friends see what the player is doing and can join their room, INVITE
/// FROM STEAM opens Steam's own list, the overlay pauses the song, and Steam does the updating. All of it is extra:
/// started any other way, or with any part of it missing, the game is the same without, and it never asks for Steam
/// or starts itself again through it. See docs/architecture.md, Started from Steam.
/// </summary>
public partial class Main
{
    /// <summary>Tries the calls under another App ID than Riffover's (480 is Valve's own sample): "--steam-app-id=480".</summary>
    private const string SteamAppArg = "--steam-app-id=";

    private SteamLaunch _steamLaunch;
    private SteamApi? _steam;
    private SteamPresence? _steamShown;

    /// <summary>Steam installed this copy and keeps it up to date.</summary>
    private bool SteamUpdates => _steamLaunch.Start == SteamStart.App;

    private void InitSteam()
    {
        if (ShotRequested || SmokeOn || SmokeCrash || DisplayServer.GetName() == "headless")
        {
            return;
        }

        _steamLaunch = SteamLaunch.Read(OS.GetEnvironment);
        var tried = AllCmdlineArgs().FirstOrDefault(a => a.StartsWith(SteamAppArg, StringComparison.Ordinal)) is { } arg
            && uint.TryParse(arg[SteamAppArg.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
        if (_steamLaunch.Start != SteamStart.Standalone)
        {
            GD.Print($"[steam] started from Steam as {(SteamUpdates ? $"app {_steamLaunch.AppId}" : "a game added by hand")}, overlay {(OverlayLoaded() ? "loaded" : "not loaded")}");
        }

        if (!SteamUpdates && tried == 0)
        {
            return; // a game added by hand has no App ID, and Steam's library doesn't start without one
        }

        if (tried != 0)
        {
            OS.SetEnvironment("SteamAppId", tried.ToString(CultureInfo.InvariantCulture)); // where the library looks for it
            OS.SetEnvironment("SteamGameId", tried.ToString(CultureInfo.InvariantCulture));
        }

        var folders = new List<string> { System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "" };
        if (!OS.HasFeature("template"))
        {
            folders.Add(ProjectSettings.GlobalizePath("res://steam")); // run from source, the executable is Godot's
        }

        _steam = SteamApi.TryStart(folders, out var why);
        GD.Print(_steam != null ? $"[steam] connected{(tried != 0 ? $" as app {tried}" : "")}" : $"[steam] going on without it: {why}");
        if (_steam != null)
        {
            _steam.Overlay += OnSteamOverlay;
            _steam.Join += OnSteamJoin;
        }
    }

    /// <summary>Steam puts its overlay into every program it starts, before the program runs.</summary>
    private static bool OverlayLoaded()
    {
        try
        {
            using var me = Process.GetCurrentProcess();
            return me.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.StartsWith("gameoverlayrenderer", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return false; // only for the log
        }
    }

    private void TickSteam()
    {
        if (_steam is not { } steam)
        {
            return;
        }

        steam.Tick();
        var doing = CurrentActivity(); // the same as friends on riffover.com are told, room code and all
        var now = SteamPresence.For(doing.Kind, doing.Room, _settings.ShowOnline);
        if (now != _steamShown)
        {
            _steamShown = now;
            steam.SetPresence(now);
        }
    }

    /// <summary>The overlay takes the controls, so it pauses a song like leaving the window does; not in a room, where it would stop everyone's.</summary>
    private void OnSteamOverlay(bool open)
    {
        if (open && _phase is Phase.Playing && !InRoom)
        {
            EnterPause(sendPause: true);
        }
    }

    /// <summary>A friend's room, joined like a riffover://room link: after the song, if one is playing.</summary>
    private void OnSteamJoin(string connect)
    {
        if (!SteamPresence.TryJoin(connect, out var link))
        {
            GD.Print("[steam] ignored an invite that isn't to a room");
            return;
        }

        GD.Print("[steam] joining a friend's room");
        _pendingLink = link;
        _linkFetch = null;
        _linkWaitToasted = false;
        BringWindowToFront();
    }

    /// <summary>The room's page: Steam's own list of friends to invite, while there's a place and an overlay to show it in.</summary>
    private MenuEntry? SteamInviteEntry(RoomClient room) =>
        _steam is not { OverlayEnabled: true } steam || RoomOnLan || room.Pcs.Count >= LoopbackRelay.MaxPcs ? null
            : new MenuEntry("steaminvite", new MenuItem("INVITE FROM STEAM", Hint: "Opens your Steam friends. Whoever you invite joins this room."),
                () => steam.OpenInvites(SteamPresence.LinkTo(room.Code)));
}
