using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover;

/// <summary>
/// PLAY ONLINE screenshots (see Main.Shots.cs), with a room in memory (<see cref="LoopbackRelay"/>) and a friend's PC
/// in it, so nothing goes over the network: room-join (typing a code), room (the host's room), room-guest (in a
/// friend's room), room-part (the host's part select with the friend's player on drums, ready), room-full (the host's
/// room with four players and two PCs watching), room-watching (a guest's PC watching a full room), band (PLAY's lobby
/// with a guest on a guitar).
/// </summary>
public partial class Main
{
    private LoopbackRelay? _shotRelay;
    private RoomClient? _shotFriend;

    /// <summary>True when the shot was a room one.</summary>
    private bool ShotRoom(SongEntry? song)
    {
        switch (_shot)
        {
            case "band-week":
                EnterRoomScreen(online: false);
                _menuSel[Phase.Room] = "weekly";
                return true;
            case "band":
                _lobby.Join(InputDevices.FirstXboxOne); // a guest on a guitar beside player 1
                EnterRoomScreen(online: false);
                return true;
            case "room-join":
                EnterRoomScreen(online: true);
                AskRoomCode();
                _ask!.Question.Paste("K7Q-2");
                return true;
            case "room" or "room-part":
                ShotSignIn();
                _shotRelay = new LoopbackRelay();
                _room = new RoomClient(_shotRelay.Connect(), () => Now * 1000, "Sample Player", "shot", GameVersion, null);
                _room.Poll();
                _shotFriend = ShotFriend(_room.Code, "Sam");
                break;
            case "room-guest":
                _shotRelay = new LoopbackRelay();
                _shotFriend = new RoomClient(_shotRelay.Connect(), () => Now * 1000, "Sam", "shot", GameVersion, null);
                _shotFriend.Poll();
                _room = new RoomClient(_shotRelay.Connect(), () => Now * 1000, "", null, GameVersion, _shotFriend.Code);
                _shotFriend.SendSeats(new[] { new RoomSeat(0, new Part(Instrument.Guitar, Difficulty.Hard), false, "") });
                break;
            case "room-full":
                ShotSignIn();
                _shotRelay = new LoopbackRelay();
                _room = new RoomClient(_shotRelay.Connect(), () => Now * 1000, "Sample Player", "shot", GameVersion, null);
                _room.Poll();
                TickRoom(); // the host's own player claims first
                _room.Poll();
                _shotFriend = ShotFriend(_room.Code, "Sam");
                ShotCrowd(_room.Code, ("Kim", 1), ("Alex", 1), ("Jo", 0), ("Lee", 1));
                break;
            case "room-watching":
                _shotRelay = new LoopbackRelay();
                _shotFriend = new RoomClient(_shotRelay.Connect(), () => Now * 1000, "Sam", "shot", GameVersion, null);
                _shotFriend.Poll();
                _shotFriend.SendSeats(new[] { new RoomSeat(0, new Part(Instrument.Guitar, Difficulty.Hard), false, "") });
                ShotCrowd(_shotFriend.Code, ("Kim", 1), ("Alex", 2));
                _room = new RoomClient(_shotRelay.Connect(), () => Now * 1000, "", null, GameVersion, _shotFriend.Code);
                break;
            default:
                return false;
        }

        _feed = _room;
        _roomStatus = "";
        for (var i = 0; i < 4; i++)
        {
            // Hellos, seats and the host's roster go round a few times before the room settles.
            TickRoom();
            _shotFriend.Poll();
            foreach (var pc in _shotRoomPcs)
            {
                pc.Poll();
            }
        }

        _shotFriend.SetDoing(_shot == "room-guest" ? "CHOOSING A SONG" : "IN THE ROOM", _shot == "room-guest" ? "Metal Madness · Sectoid" : "", RoomAvatar.ForAccount("sam"));
        _shotFriend.Poll();
        if (_shot == "room-part" && song != null)
        {
            EnterPartSelect(song, Phase.Room);
        }
        else
        {
            EnterRoomScreen();
        }

        return true;
    }

    private readonly System.Collections.Generic.List<RoomClient> _shotRoomPcs = new();

    /// <summary>More PCs in the shot's room, each with this many players (0: it's only watching).</summary>
    private void ShotCrowd(string code, params (string Name, int Players)[] pcs)
    {
        foreach (var (name, players) in pcs)
        {
            var pc = new RoomClient(_shotRelay!.Connect(), () => Now * 1000, name, null, GameVersion, code);
            pc.Poll();
            pc.SendSeats(Enumerable.Range(0, players).Select(i => new RoomSeat(i, new Part(Instrument.Bass, Difficulty.Medium), false, i == 0 ? "" : $"{name} {i + 1}")));
            pc.SetDoing("IN THE ROOM", "", RoomAvatar.ForAccount(name.ToLowerInvariant()));
            _shotRoomPcs.Add(pc);
        }
    }

    private RoomClient ShotFriend(string code, string name)
    {
        var friend = new RoomClient(_shotRelay!.Connect(), () => Now * 1000, name, null, GameVersion, code);
        friend.Poll();
        friend.SendSeats(new[] { new RoomSeat(0, new Part(Instrument.Drums, Difficulty.Expert), true, "") });
        return friend;
    }
}
