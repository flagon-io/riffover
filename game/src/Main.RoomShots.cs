using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover;

/// <summary>
/// PLAY ONLINE screenshots (see Main.Shots.cs), with a room in memory (<see cref="LoopbackRelay"/>) and a friend's PC
/// in it, so nothing goes over the network: room-join (typing a code), room (the host's room), room-guest (in a
/// friend's room), room-part (the host's part select with the friend's player on drums, ready).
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
            case "room-join":
                EnterRoomScreen();
                _roomTyping = true;
                _roomCodeInput = "K7Q-2";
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
            default:
                return false;
        }

        _feed = _room;
        _roomStatus = "";
        TickRoom();
        _shotFriend.Poll();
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

    private RoomClient ShotFriend(string code, string name)
    {
        var friend = new RoomClient(_shotRelay!.Connect(), () => Now * 1000, name, null, GameVersion, code);
        friend.Poll();
        friend.SendSeats(new[] { new RoomSeat(0, new Part(Instrument.Drums, Difficulty.Expert), true, "") });
        return friend;
    }
}
