using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// The band: PLAY's lobby (docs/getting-started.md, "Playing together"). PLAY opens the room screen, which outside a
/// room shows this PC's four places: any guitar, drum kit, controller or the keyboard takes the next one with Green,
/// Start or Enter, and a guest leaves with Red or Esc on their own device. Players stay in the band from song to song
/// (and through the menus) until they leave. PICK A SONG plays on this PC; PLAY ONLINE opens the online rows beside the
/// same band and takes it into a room, where the screen is the room's lobby and this PC's players join it the same way
/// while it has places.
/// </summary>
public partial class Main
{
    /// <summary>The room screen is a lobby players on this PC can join from: the band's, or a room's this PC plays in.</summary>
    private bool BandLobbyOpen => _phase == Phase.Room && (_room == null || _room is { InRoom: true } && !_lobby.Watching);

    /// <summary>In a room, a new player on this PC needs one of its places free (the host has the last word).</summary>
    private bool RoomHasPlace => _room is not { InRoom: true } room || room.Roster.Open > 0;

    /// <summary>What a device is, for its place in the band.</summary>
    private string DeviceLabel(int device)
    {
        if (device == InputDevices.Keyboard)
        {
            return "KEYBOARD";
        }

        if (device >= InputDevices.FirstMicrophone)
        {
            return "MICROPHONE";
        }

        if (IsDrumDevice(device))
        {
            return "DRUM KIT";
        }

        if (device >= InputDevices.FirstXboxOne)
        {
            return "GUITAR";
        }

        var name = Input.GetJoyName(device);
        return name.Length == 0 ? "CONTROLLER" : Short(name, 24).ToUpperInvariant();
    }

    /// <summary>PLAY's first rows: PICK A SONG, and a row for each guest to leave by.</summary>
    private void BandEntries(List<MenuEntry> list)
    {
        var count = _library.Count;
        var players = _lobby.LocalCount;
        list.Add(new MenuEntry("songs", new MenuItem("PICK A SONG", count == 0 ? "NO SONGS YET" : players > 1 ? $"{players} PLAYERS" : "",
            count == 0 ? "No songs yet. Grab free songs from EXPLORE, or chart one in STUDIO."
                : players > 1 ? "Your setlist, for the whole band: everyone picks a part once the song's chosen."
                : "Your setlist. Friends on this PC join first with Green, Start or Enter on their own controller."),
            EnterSetlist));
        list.Add(TourEntry()); // Main.Tour.cs
        if (WeeklyEntry() is { } weekly) // Main.Weekly.cs
        {
            list.Add(weekly);
        }

        foreach (var s in _lobby.Seats.Where(s => s.Owner.IsLocal && s.Index != _lobby.AccountSeat))
        {
            var p = _plays[s.Index];
            list.Add(new MenuEntry($"leave{s.Index}", new MenuItem($"PLAYER {s.Index + 1} LEAVES", DeviceLabel(s.Owner.Device),
                "Frees their place. They can also leave with Red, or Esc on the keyboard."), () => LeaveSeat(p)));
        }
    }

    /// <summary>The lobby beside the band's page: this PC's four places, open ones saying how to join.</summary>
    private RoomLobby BuildBandLobby()
    {
        var you = _account.SignedIn && _account.DisplayName.Length > 0 ? _account.DisplayName : "Player 1";
        var places = _lobby.Seats.Select(s =>
        {
            if (!s.Owner.IsLocal)
            {
                return new RoomPlace("OPEN", "", "", JoinLine(), false, true, false);
            }

            var first = s.Index == _lobby.AccountSeat;
            var device = _lobby.SharedDevices ? "ANY CONTROLLER" : DeviceLabel(s.Owner.Device);
            return new RoomPlace(first ? you : $"Player {s.Index + 1}", first ? RoomAvatarSeed : $"{RoomAvatarSeed}#{s.Index}", first ? "YOU" : "",
                $"{device} · {PartLabel(_plays[s.Index].Part)}", false, false, false, first ? _pictures.Get(_account.SignedIn ? _account.Picture : "", _account) : null);
        }).ToList();
        var players = _lobby.LocalCount;
        return new RoomLobby(players == 1 ? "YOUR BAND" : $"A BAND OF {players}",
            players == 1 ? "Just you so far. Friends on this PC can join in." : "Pick a song: everyone chooses a part.",
            places,
            _onlinePage
                ? "Your band comes along: open a room or join one, and friends on other PCs fill the open places."
                : "Each player plays on their own guitar, drum kit, controller or the keyboard. PLAY ONLINE takes the band into a room with friends on other PCs.");
    }

    /// <summary>An open place's line: what a device without a place presses to take it.</summary>
    private string JoinLine()
    {
        if (!_lobby.JoiningAllowed)
        {
            return "JOINING IS OFF IN SETTINGS";
        }

        var pads = ConnectedDevices().Any(_lobby.CanJoin);
        var keys = _lobby.CanJoin(InputDevices.Keyboard);
        return (pads, keys) switch
        {
            (true, true) => "PRESS GREEN OR ENTER TO JOIN",
            (true, false) => "PRESS GREEN TO JOIN",
            (false, true) => "PRESS ENTER TO JOIN",
            _ => "PLUG IN A CONTROLLER TO JOIN",
        };
    }

    /// <summary>A guest's keyboard on the band's (or room's) page: Esc leaves; nothing else steers player 1's menu.</summary>
    private bool BandGuestKey(InputEventKey key, int seat)
    {
        if (key.PhysicalKeycode is Key.Escape or Key.Backspace && !key.Echo)
        {
            LeaveSeat(_plays[seat]);
        }

        return key.PhysicalKeycode is not (Key.F11 or Key.F3);
    }
}
