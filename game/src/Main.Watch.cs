using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Game;
using Riffover.Online.Rooms;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Watching a room (docs/online-multiplayer.md, "Who plays"). A room holds up to eight PCs and four players at a time:
/// the host grants the places (<see cref="RoomRoster"/>), and a PC with no player in one watches. A watching PC's lobby
/// has no seat of its own (<see cref="Lobby.Watch"/>), so every seat shows a player elsewhere; it follows the room's
/// songs like a player who joins late, judges nobody, saves and uploads nothing, and its Esc stops watching instead of
/// pausing the room. Between songs anyone can swap: WATCH INSTEAD gives this PC's places up, PLAY takes an open one.
/// </summary>
public partial class Main
{
    /// <summary>This PC is in a room watching: none of its players has a place.</summary>
    private bool Spectating => InRoom && _lobby.Watching;

    /// <summary>
    /// Seats the host turned down because the room's four places were taken first (two PCs added players at once, or
    /// this PC joined a full room): a guest's seat goes, and if player 1 was turned down this PC watches.
    /// </summary>
    private void SettleRoomPlaces(RoomClient room)
    {
        if (_lobby.Watching)
        {
            return;
        }

        var turnedDown = room.TurnedDown;
        var refused = _lobby.Seats.Where(s => s.Owner.IsLocal && turnedDown.Contains(s.Index)).Select(s => s.Index).ToList();
        if (refused.Count == 0)
        {
            return;
        }

        if (refused.Contains(_lobby.AccountSeat))
        {
            GD.Print($"[room] the host had no place for player 1: watching");
            WatchInRoom(full: true);
            return;
        }

        foreach (var i in refused)
        {
            _lobby.Release(i);
            _plays[i].Clear();
            _plays[i].Results = null;
        }

        GD.Print($"[room] the host had no place for player {string.Join(", ", refused.Select(i => i + 1))}");
        Toast("The room's four places are taken", refused.Count == 1 ? $"Player {refused[0] + 1} can watch, and join when a place opens." : "Your extra players can join when places open.");
    }

    /// <summary>WATCH INSTEAD, or the room had no place: this PC's players give up their places and watch.</summary>
    private void WatchInRoom(bool full)
    {
        _lobby.Watch();
        foreach (var p in _plays)
        {
            p.Clear();
            p.Results = null;
        }

        if (_phase == Phase.Part)
        {
            _partSong = null;
            EnterRoomScreen();
        }

        Toast(full ? "Watching: the room's four places are taken" : "You're watching",
            full ? "PLAY on the room's page takes a place when one opens." : "You'll watch the room's songs. PLAY takes a place again when one's open.");
    }

    /// <summary>PLAY on the room's page: back from watching into an open place (the host grants it).</summary>
    private void PlayInRoom()
    {
        if (_room is not { InRoom: true } room || !_lobby.Watching)
        {
            return;
        }

        if (room.Roster.Open == 0)
        {
            Toast("All four places are taken", "When a player switches to watching, PLAY takes their place.");
            return;
        }

        _lobby.Play(_menuDevice);
        foreach (var p in _plays)
        {
            p.Clear();
            p.Results = null;
        }

        _crowd.MenuConfirm();
        Toast("You're playing", room.Song != null ? "Choose your part for the room's song." : "You'll play the host's next song.");
    }

    /// <summary>A watching host can still start the song from the room's page once every player is ready and has it.</summary>
    private bool WatchingHostCanStart(RoomClient room) =>
        room.IsHost && room.Song is { } song && SongByKey(song.Key) != null && room.EveryoneHas
        && _lobby.Occupied.Any() && _lobby.Occupied.All(s => s.Ready);

    /// <summary>What a watching PC's room page offers: START for a watching host, WATCH THE SONG when one's under way, and PLAY.</summary>
    private void WatcherRoomEntries(RoomClient room, List<MenuEntry> list)
    {
        if (room.IsHost && room.Song is { } picked && SongByKey(picked.Key) is { } song)
        {
            var waiting = _lobby.Occupied.Where(s => !s.Ready).Select(s => s.Owner.Name).ToList();
            var why = !_lobby.Occupied.Any() ? "Nobody's playing yet: someone has to take a place first."
                : !room.EveryoneHas ? "Not every player has the song yet."
                : waiting.Count > 0 ? $"Waiting for {string.Join(", ", waiting)} to choose a part."
                : "Everyone's ready: start the song for the room.";
            list.Add(new MenuEntry("start", new MenuItem($"START “{Short(picked.Title).ToUpperInvariant()}”", WatchingHostCanStart(room) ? "READY" : "",
                why, Enabled: WatchingHostCanStart(room)), () =>
            {
                if (_room is { } r && WatchingHostCanStart(r))
                {
                    _partSong = song;
                    StartRoomSong();
                }
            }));
        }

        if (_roomMissedKey.Length > 0 && SongByKey(_roomMissedKey) is { } missed)
        {
            list.Add(new MenuEntry("watchsong", new MenuItem("WATCH THE SONG", Short(missed.Title).ToUpperInvariant(),
                "The room is playing. Come in where the song is now and watch."), () =>
            {
                _room?.RequestCatchUp();
                Toast("Coming in…", "Asking the host where the song is.");
            }));
        }

        var open = room.Roster.Open;
        list.Add(new MenuEntry("play", new MenuItem("PLAY", open > 0 ? $"{open} PLACE{(open == 1 ? "" : "S")} OPEN" : "FULL",
            open > 0 ? "Take an open place and play the room's next song." : "All four places are taken. When a player switches to watching, take theirs here.",
            Enabled: open > 0), PlayInRoom));
    }

    /// <summary>A watching PC starts the room's song with everyone, from wherever it is between songs.</summary>
    private bool WatchRoomStart(RoomStart start)
    {
        if (!Spectating)
        {
            return false;
        }

        if (_phase is not (Phase.Room or Phase.Results) || _roomReadyKey != start.Key || SongByKey(start.Key) is not { } song)
        {
            _roomMissedKey = start.Key;
            Toast("The room started a song", "WATCH THE SONG on the room's page brings you in where it is.");
            return true;
        }

        GD.Print($"[room] watching {start.Key}");
        _roomStartAt = start.AtLocalMs / 1000;
        _roomPickPlayed = true;
        _room!.NewRun();
        _roomPausedAt = -1;
        _partSong = null;
        StartSong(song);
        return true;
    }

    /// <summary>Esc while watching: off the stage and back to the room's page. The room plays on; nobody else pauses.</summary>
    private void StopWatching()
    {
        GD.Print($"[room] stopped watching {_songKey}");
        _ = _bridge.PauseAsync();
        _roomMissedKey = _songKey;
        EnterMenu("", "");
        EnterRoomScreen();
        Toast("Stopped watching", "WATCH THE SONG brings you back in while it's playing.");
    }

    /// <summary>A watching PC's results: every card is a player elsewhere (saved on their own PC). Nothing here is scored.</summary>
    private void ShowWatchedResults(bool abandoned)
    {
        foreach (var p in _resultSeats)
        {
            ShowGuestResults(p, abandoned);
        }

        _results = new ResultsInfo(_songSnap.Title, _songSnap.Artist, "Show's over", 0, 0, 0, 0, 0, 0, 0, "You watched this one.", false, abandoned, "");
        _phase = Phase.Results;
        _ = _bridge.PauseAsync();
        _crowd.SongEnded();
        _menuSel.Remove(Phase.Results);
        if (!abandoned)
        {
            _crowd.Applause(0.7f);
        }

        GD.Print($"[flow] results {_songKey}: watched");
        _clock.Reset();
        _chart = null;
    }

    /// <summary>The room's lobby: the four places from the host's roster (the host's players first, then each PC's), then who's watching.</summary>
    private List<RoomPlace> RosterPlaces(RoomClient room, out string watching)
    {
        var places = new List<RoomPlace>();
        foreach (var place in room.Roster.Players.OrderBy(p => p.Pc != room.Host).ThenBy(p => p.Pc).ThenBy(p => p.Seat)) // the host first, then by PC
        {
            var pc = room.Pcs.FirstOrDefault(p => p.Id == place.Pc);
            if (pc == null)
            {
                continue;
            }

            var doing = room.DoingOf(pc.Id);
            var avatar = doing.Avatar.Length > 0 ? doing.Avatar : $"pc:{room.Code}:{pc.Id}";
            var first = room.Roster.Players.First(p => p.Pc == pc.Id) == place;
            var claim = room.SeatsOf(pc.Id).FirstOrDefault(s => s.Seat == place.Seat);
            var tag = !first ? "" : string.Join(" · ", new[] { pc.Id == room.Host ? "HOST" : "", pc.Id == room.You ? "YOU" : "", pc.SignedIn ? "" : "GUEST" }.Where(t => t.Length > 0));
            var picking = !pc.Away && doing.What == "PICKING PARTS";
            var line = pc.Away ? "DROPPED OUT · CAN REJOIN"
                : picking && claim != null ? $"{PartLabel(claim.Part)}{(claim.Ready ? " · READY" : "")}"
                : doing.What.Length > 0 ? doing.What : "IN THE ROOM";
            var name = claim?.Name is { Length: > 0 } n ? n : pc.Name;
            places.Add(new RoomPlace(name, place.Seat == 0 ? avatar : $"{avatar}#{place.Seat}", tag, line, picking && claim?.Ready == true, false, pc.Away,
                first ? _pictures.Get(doing.Picture, _account) : null));
        }

        var watchers = room.Pcs.Where(p => !room.Roster.Plays(p.Id)).Select(p => p.Id == room.You ? $"{p.Name} (you)" : p.Name).ToList();
        watching = watchers.Count == 0 ? "" : $"WATCHING: {string.Join(" · ", watchers).ToUpperInvariant()}";
        return places;
    }
}
