using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Game;
using Riffover.Online.Rooms;
using Riffover.Online.Rooms.Lan;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Rooms on this network (docs/online-multiplayer.md, "Rooms on this network"): this PC's game runs the room itself
/// (<see cref="LanRoomHost"/>, the relay's rules from <see cref="LoopbackRelay"/>), and PCs on the same network find it
/// on PLAY ONLINE (<see cref="LanFinder"/>, answered by <see cref="LanBeacon"/>) and join without a code. No internet,
/// no account and none of Riffover's servers: the way to play together when they're out of reach. Everything else about
/// the room (seats, who plays, the song, starting together) is the same <see cref="RoomClient"/> as online.
/// </summary>
public partial class Main
{
    private LanRoomHost? _lanHost;
    private LanBeacon? _lanBeacon;
    private LanFinder? _lanFinder;

    /// <summary>What the beacon answers with: read on its own thread, so it's swapped whole.</summary>
    private volatile LanRoomInfo? _lanInfo;

    /// <summary>The room this PC is in is on this network (hosted here, or found here), not on Riffover's relay.</summary>
    private bool _roomOnLan;

    private bool RoomOnLan => _room != null && _roomOnLan;

    /// <summary>When this PC opened its room on this network (Now), to say why nobody's come if they haven't.</summary>
    private double _lanOpenedAt;

    /// <summary>How long the host waits alone before the room's page says why the others might not see it.</summary>
    private const double LanAloneHintAfter = 20;

    /// <summary>
    /// Hosting on this network with nobody else in: what to check, since a host can't tell whether a firewall keeps the
    /// others out (Windows asks the first time; declined, the room is invisible). Null otherwise.
    /// </summary>
    private string? LanHostAloneHint(RoomClient room)
    {
        if (_lanHost == null || !room.IsHost || room.Pcs.Count > 1)
        {
            return null;
        }

        if (_lanBeacon?.Error is { } error)
        {
            return $"Other PCs can't find this room by themselves: {error}";
        }

        if (Now - _lanOpenedAt < LanAloneHintAfter)
        {
            return null;
        }

        var firewall = OS.GetName() == "Windows"
            ? "Riffover is allowed through the firewall (Windows Security, Firewall & network protection, Allow an app through firewall: tick Private for Riffover)"
            : "no firewall blocks Riffover (it uses UDP port 47820 and TCP port 47821)";
        return $"Nobody yet? PCs on this network see JOIN {(room.NameOf(room.You) is { Length: > 0 } me ? Short(me).ToUpperInvariant() : "A PLAYER")}'S ROOM on their PLAY ONLINE page. If they don't, check they're on the same network (guest Wi-Fi keeps PCs apart) and that {firewall}.";
    }

    /// <summary>The host PC's address of the room on this network this PC joined (kept for REJOIN); null when hosting or online.</summary>
    private Uri? _lanJoined;

    /// <summary>OPEN A ROOM ON THIS NETWORK: this PC hosts, and PCs on the network see it on their PLAY ONLINE page.</summary>
    private void OpenLanRoom()
    {
        LeaveRoom(quiet: true);
        var host = new LanRoomHost(new LoopbackRelay());
        if (!host.Listening)
        {
            GD.PrintErr($"[lan] couldn't host: {host.Error}");
            host.Dispose();
            Toast("Couldn't open a room on this network", host.Error ?? "Another program may be using the network port.");
            return;
        }

        _lanHost = host;
        _lanBeacon = new LanBeacon(() => _lanInfo);
        if (_lanBeacon.Error is { } beaconError)
        {
            GD.PrintErr($"[lan] other PCs can't find the room by themselves: {beaconError}");
        }

        _roomOnLan = true;
        _lanOpenedAt = Now;
        _roomStatus = "Opening a room on this network…";
        StartRoom(host.ConnectLocal(), null, null);
        GD.Print($"[lan] hosting on port {host.Port}");
    }

    /// <summary>A room another PC on this network hosts: join it straight away (it answered with its code).</summary>
    private void JoinLanRoom(LanRoomFound found)
    {
        LeaveRoom(quiet: true);
        _roomOnLan = true;
        _roomStatus = $"Joining {found.Name}'s room…";
        _lanJoined = found.Url;
        StartRoom(new WebSocketRoomTransport(found.Url), null, found.Code);
        GD.Print($"[lan] joining {found.Code} at {found.Url}");
    }

    /// <summary>Back into a room on this network after the game closed (REJOIN), at the address it was joined at.</summary>
    private void RejoinLanRoom(Uri url, string code, string token)
    {
        LeaveRoom(quiet: true);
        _roomOnLan = true;
        _roomStatus = "Rejoining the room on this network…";
        _lanJoined = url;
        StartRoom(new WebSocketRoomTransport(url), null, code, token);
        GD.Print($"[lan] rejoining {code} at {url}");
    }

    /// <summary>A room client on any line: the relay's (Connect), or this network's.</summary>
    private void StartRoom(IRoomTransport transport, string? token, string? code, string? rejoin = null)
    {
        var name = _account.SignedIn && _account.DisplayName.Length > 0 ? _account.DisplayName : "";
        _room = new RoomClient(transport, () => Now * 1000, name, token, GameVersion, code, rejoin);
        _roomSeatsSent = "";
        _feed = _room;
    }

    /// <summary>Out of a room: a room hosted here closes (a moment later, so its goodbye reaches the others first).</summary>
    private void StopLan()
    {
        _roomOnLan = false;
        _lanJoined = null;
        _lanInfo = null;
        _lanBeacon?.Dispose();
        _lanBeacon = null;
        if (_lanHost is { } host)
        {
            _lanHost = null;
            _ = Task.Delay(1000).ContinueWith(_ => host.Dispose(), TaskScheduler.Default);
        }
    }

    /// <summary>--room=lan or --room=lan-join (builds run from source): host on this network, or join the first room found.</summary>
    private string? _devLan;

    /// <summary>Each frame: what the beacon says, and looking for rooms only while PLAY ONLINE is open outside a room.</summary>
    private void TickLan()
    {
        if (_devLan != null && _phase == Phase.Menu && _shot == null)
        {
            EnterRoomScreen();
            if (_devLan == "lan")
            {
                _devLan = null;
                OpenLanRoom();
            }
        }
        else if (_devLan == "lan-join" && _lanFinder?.Rooms is { Count: > 0 } rooms)
        {
            _devLan = null;
            JoinLanRoom(rooms[0]);
        }

        if (_lanHost != null && _room is { InRoom: true } room)
        {
            var info = new LanRoomInfo(room.Code, room.NameOf(room.You), _lanHost.Port, room.Roster.Players.Count, room.Pcs.Count, GameVersion);
            if (info != _lanInfo)
            {
                _lanInfo = info;
            }
        }

        var looking = _phase == Phase.Room && _room == null;
        if (looking && _lanFinder == null)
        {
            _lanFinder = new LanFinder();
            if (_lanFinder.Error is { } error)
            {
                GD.PrintErr($"[lan] can't look for rooms on this network: {error}");
            }
        }
        else if (!looking && _lanFinder != null)
        {
            _lanFinder.Dispose();
            _lanFinder = null;
        }
    }

    /// <summary>PLAY ONLINE outside a room: open one on this network, and the rooms other PCs here host.</summary>
    private void LanRoomEntries(List<MenuEntry> list)
    {
        list.Add(new MenuEntry("lanopen", new MenuItem("OPEN A ROOM ON THIS NETWORK", Badge: "NO ACCOUNT",
            Hint: "For PCs on the same network as you: they see your room here and join with one press. Works without the internet. Windows may ask to let Riffover use the network: allow it, or the others can't find you."),
            OpenLanRoom));
        var found = _lanFinder?.Rooms ?? (IReadOnlyList<LanRoomFound>)Array.Empty<LanRoomFound>();
        foreach (var r in found.Take(6))
        {
            var room = r;
            var full = r.Pcs >= LoopbackRelay.MaxPcs;
            var badge = full ? "FULL" : r.Players >= Lobby.MaxSeats ? "WATCH" : $"{r.Players} PLAYING";
            list.Add(new MenuEntry($"lan:{r.Address}:{r.Port}", new MenuItem($"JOIN {Short(r.Name.Length > 0 ? r.Name : "A PLAYER").ToUpperInvariant()}'S ROOM", badge,
                full ? "That room has eight PCs in it already."
                    : r.Players >= Lobby.MaxSeats ? "On this network. Its four places are taken: you'll watch, and can play when one opens."
                    : $"On this network: {r.Players} playing, {r.Pcs} PC{(r.Pcs == 1 ? "" : "s")} in it. Joins straight away, no code.",
                Enabled: !full), () => JoinLanRoom(room)));
        }

        if (found.Count == 0)
        {
            list.Add(new MenuEntry("lanlooking", new MenuItem("LOOKING ON THIS NETWORK…", Hint: _lanFinder?.Error is { } e
                ? $"Riffover can't look for rooms on this network: {e}"
                : "Rooms that PCs on your network open show up here. Guest Wi-Fi often keeps PCs apart, so try your home network.", Enabled: false)));
        }
    }
}
