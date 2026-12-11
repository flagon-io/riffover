using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// A songlist played as a room (docs/online-multiplayer.md, "Songlists"): the host picks one of their lists on the room's
/// page, and the room plays it song after song. The first song opens part select as usual. After each song, the results
/// stay up for <see cref="RoomListResultsSec"/> seconds (NEXT goes sooner), then the next song opens on every PC with each
/// player on the part they played, already ready; the host's game starts it once everyone is, a few seconds later. A player
/// changes part by backing out of ready on part select. Songs the host can't play are skipped. Every PC keeps the list
/// (<see cref="RoomClient.Setlist"/>), so a new host carries on with it.
/// </summary>
public partial class Main
{
    /// <summary>How long the results of one of the list's songs stay up before the next song opens.</summary>
    private const double RoomListResultsSec = 15;

    /// <summary>How long after everyone's ready the host's game starts one of the list's songs.</summary>
    private const double RoomListStartSec = 3;

    /// <summary>The room's page shows the host's songlists to pick one from.</summary>
    private bool _roomListPick;

    /// <summary>When the results give way to the list's next song (this PC's clock, seconds), or 0.</summary>
    private double _roomNextAt;

    /// <summary>When the host's game starts the list's song everyone's ready for (seconds), or 0.</summary>
    private double _roomAutoStartAt;

    /// <summary>The host's songs on a list that can be played here, in the list's order.</summary>
    private List<SongEntry> RoomListSongs(string listId) =>
        _songlists.Songs(listId).Select(x => SongByKey(x.Key)).OfType<SongEntry>().Where(CanPlayHere).ToList();

    /// <summary>A list's song is on part select now, after the first: every player keeps their part.</summary>
    private bool RoomListKeepsParts(SongEntry song) =>
        _room is { InRoom: true, Setlist: { At: > 0 } list } && list.Current?.Key == song.TrackKey;

    /// <summary>The room's page: the host starts a list or carries on with one; a guest sees where the room is in it.</summary>
    private void RoomSetlistEntries(RoomClient room, List<MenuEntry> list)
    {
        if (room.Setlist is { } playing)
        {
            var where = $"{playing.At + 1} OF {playing.Songs.Count}";
            if (room.IsHost && !Spectating)
            {
                if (playing.Current is { } now && SongByKey(now.Key) is { } song && CanPlayHere(song))
                {
                    list.Add(new MenuEntry("listgo", new MenuItem($"CONTINUE “{Short(playing.Name).ToUpperInvariant()}”", where,
                        $"Song {playing.At + 1}: “{Short(now.Title)}”. Part select opens on every PC."), () => EnterPartSelect(song, Phase.Room)));
                }

                list.Add(new MenuEntry("liststop", new MenuItem("STOP THE LIST", Hint: "Back to picking songs one at a time."), StopRoomSetlist));
            }
            else
            {
                list.Add(new MenuEntry("listinfo", new MenuItem("SONGLIST", where,
                    $"The host is playing “{Short(playing.Name)}”: song after song, and you keep your part. To change it, back out of READY on part select.", Enabled: false)));
            }

            return;
        }

        if (room.IsHost && !Spectating && _songlists.Lists.Any(l => l.Count > 0))
        {
            list.Add(new MenuEntry("lists", new MenuItem("PLAY A SONGLIST", Hint: "One of your lists, song after song for the whole room, with everyone keeping their part."),
                () =>
                {
                    _roomListPick = true;
                    _menuSel.Remove(Phase.Room);
                }));
        }
    }

    /// <summary>The host's lists to play with the room, each with how many of its songs can be played here.</summary>
    private List<MenuEntry> RoomListPickMenu()
    {
        var list = new List<MenuEntry>();
        foreach (var songlist in _songlists.Lists.Where(l => l.Count > 0))
        {
            var count = RoomListSongs(songlist.Id).Count;
            var id = songlist.Id;
            list.Add(new MenuEntry($"list:{id}", new MenuItem(Short(songlist.Name).ToUpperInvariant(), count == 1 ? "1 SONG" : $"{count} SONGS",
                count == 0 ? "None of its songs can be played on this PC." : "The room plays it song after song. Songs a PC doesn't have it gets, or sits out.",
                Enabled: count > 0), () => StartRoomSetlist(id)));
        }

        list.Add(new MenuEntry("back", new MenuItem("BACK"), CloseRoomListPick));
        return list;
    }

    private void CloseRoomListPick()
    {
        _crowd.MenuBack();
        _roomListPick = false;
        _menuSel[Phase.Room] = "lists";
    }

    /// <summary>The host starts a list: the room hears it, then the first song's part select opens on every PC.</summary>
    private void StartRoomSetlist(string listId)
    {
        _roomListPick = false;
        if (_room is not { IsHost: true } room || _songlists.Find(listId) is not { } songlist || RoomListSongs(listId) is not { Count: > 0 } songs)
        {
            return;
        }

        room.SetSetlist(new RoomSetlist(songlist.Name, songs.Select(s => new RoomSetlistSong(s.TrackKey, s.Title, s.Artist)).ToList(), 0));
        GD.Print($"[room] playing the list {songlist.Name} ({songs.Count} songs)");
        Toast($"Playing “{Short(songlist.Name)}” with the room", songs.Count == 1 ? "One song." : $"{songs.Count} songs, one after another. Everyone keeps their part after the first.");
        EnterPartSelect(songs[0], Phase.Room);
    }

    /// <summary>On to the list's next song this PC can play, or the end of the list.</summary>
    private void AdvanceRoomSetlist()
    {
        _roomNextAt = 0;
        if (_room is not { IsHost: true, Setlist: { } playing } room)
        {
            return;
        }

        for (var i = playing.At + 1; i < playing.Songs.Count; i++)
        {
            if (SongByKey(playing.Songs[i].Key) is { } song && CanPlayHere(song))
            {
                room.SetSetlist(playing with { At = i }); // before the pick, so every PC knows it's the list's
                EnterMenu("", "");
                EnterPartSelect(song, Phase.Room);
                return;
            }
        }

        room.SetSetlist(null);
        Toast($"That's “{Short(playing.Name)}”", "The whole list, played. Pick the room's next song.");
        EnterMenu("", "");
        EnterRoomScreen();
    }

    private void StopRoomSetlist()
    {
        _roomNextAt = 0;
        _roomAutoStartAt = 0;
        if (_room is { IsHost: true, Setlist: { } playing } room)
        {
            room.SetSetlist(null);
            Toast($"Stopped “{Short(playing.Name)}”", "Pick the room's songs one at a time again.");
        }
    }

    /// <summary>
    /// Part select for a list's song after the first: every player on this PC goes straight to ready on the part they played,
    /// where this song has it and they can play it. Anyone whose part isn't there picks as usual.
    /// </summary>
    private void KeepRoomListParts(SongEntry song)
    {
        if (!RoomListKeepsParts(song) || !_lobby.Multiplayer || Spectating)
        {
            return;
        }

        foreach (var p in _plays.Where(p => p.Lobby.Owner.IsLocal && (p == P1 || p.Picked)))
        {
            var at = _partChoices.FindIndex(i => i.Instrument == p.Part.Instrument);
            if (at < 0 || Instruments.StateOf(song, p.Part.Instrument) != PartState.Ready || !SeatCanPlay(p, p.Part.Instrument))
            {
                continue;
            }

            p.Instrument = at;
            p.Difficulty = PartRowOf(p, p.Part.Difficulty);
            var difficulties = PartDifficulties(p);
            if (difficulties.Count == 0 || difficulties[Math.Clamp(p.Difficulty, 0, difficulties.Count - 1)] != p.Part.Difficulty)
            {
                continue; // not at the difficulty they played: they choose
            }

            p.Step = 2;
            p.Lobby.Ready = true;
            GD.Print($"[room] list: player {p.Index + 1} keeps {p.Part}");
        }

        TryStartAll();
    }

    /// <summary>Each frame in a room: the host's list moves on from results, and starts a song once everyone's ready.</summary>
    private void TickRoomSetlist(RoomClient room)
    {
        if (!room.IsHost || room.Setlist is not { } playing || playing.Current is not { } current)
        {
            _roomNextAt = 0;
            _roomAutoStartAt = 0;
            return;
        }

        var now = Now;
        if (_phase == Phase.Results && _songKey == current.Key)
        {
            if (_roomNextAt == 0)
            {
                _roomNextAt = now + RoomListResultsSec;
            }
            else if (now >= _roomNextAt)
            {
                AdvanceRoomSetlist();
            }
        }
        else
        {
            _roomNextAt = 0;
        }

        if (_phase == Phase.Part && playing.At > 0 && _partSong?.TrackKey == current.Key && RoomCanStart)
        {
            if (_roomAutoStartAt == 0)
            {
                _roomAutoStartAt = now + RoomListStartSec;
            }
            else if (now >= _roomAutoStartAt)
            {
                _roomAutoStartAt = 0;
                StartRoomSong();
            }
        }
        else
        {
            _roomAutoStartAt = 0;
        }
    }

    /// <summary>The results of one of the list's songs: what's next, and (for the host) going now or stopping.</summary>
    private void RoomSetlistResultsEntries(RoomClient room, List<MenuEntry> list)
    {
        if (room.Setlist is not { } playing || playing.Current?.Key != _songKey)
        {
            return;
        }

        if (!room.IsHost)
        {
            list.Add(new MenuEntry("listnext", new MenuItem(playing.Next is { } coming ? $"UP NEXT: “{Short(coming.Title).ToUpperInvariant()}”" : "THE LIST'S LAST SONG",
                $"{playing.At + 1} OF {playing.Songs.Count}", playing.Next != null ? "The host's songlist: the next song opens here on its own." : "The host picks what's next.", Enabled: false)));
            return;
        }

        var left = _roomNextAt > 0 ? Math.Max(0, (int)Math.Ceiling(_roomNextAt - Now)) : (int)RoomListResultsSec;
        list.Add(new MenuEntry("listnext", new MenuItem(playing.Next is { } next ? $"NEXT: “{Short(next.Title).ToUpperInvariant()}”" : "END THE LIST", $"IN {left}",
            playing.Next != null ? $"Song {playing.At + 2} of {playing.Songs.Count} in “{Short(playing.Name)}”. It opens on its own; choose to go now." : $"That was the last song in “{Short(playing.Name)}”."),
            AdvanceRoomSetlist));
        list.Add(new MenuEntry("liststop", new MenuItem("STOP THE LIST", Hint: "Stay on these results, and pick songs one at a time again."), StopRoomSetlist));
    }
}
