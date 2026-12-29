using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Riffover.Game;
using Riffover.Online;
using Riffover.Online.Rooms;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// FRIENDS (main menu, and JOIN A FRIEND in PLAY ONLINE): the people the player follows on riffover.com and who
/// follow them. Friends (following each other) show who's online, playing or in a room, or when they were last on;
/// one in a room with a free place can be joined with Enter. Add a friend by username, follow back, and remove
/// (unfollow, asked first; they aren't told). The website keeps the lists (docs/accounts-and-scores.md).
///
/// While the game runs and the player is signed in, it tells friends what they're doing about once a minute
/// (Settings → PRIVACY → SHOW FRIENDS I'M ONLINE, on unless turned off), and signs off when it closes. With nobody at
/// the game, or nobody followed, it asks and tells riffover.com nothing (OnlinePace): that lets the database sleep.
/// </summary>
public partial class Main
{
    private FriendsClient? _friends;
    private readonly CancellationTokenSource _friendsCts = new();

    private IReadOnlyList<Person> _people = Array.Empty<Person>();
    private bool _peopleLoaded;
    private string _peopleError = "";
    private Task<IReadOnlyList<Person>?>? _peopleTask;
    private double _peopleAt = double.NegativeInfinity;

    /// <summary>The person whose page is open (their username), or null for the list.</summary>
    private string? _personOpen;

    /// <summary>FRIENDS was opened from the main menu or the room screen: Back returns there.</summary>
    private Phase _friendsFrom = Phase.Menu;


    private FriendsClient Friends => _friends ??= new FriendsClient(_account);

    // --- Presence -------------------------------------------------------------------------------------------

    private Activity? _reported;
    private double _reportedAt = double.NegativeInfinity;
    private Task<bool>? _reportTask;
    private bool _signedOn;
    private AccountClient? _friendsAccount;

    private const double ReportEverySec = 60;

    /// <summary>When something was last pressed or moved.</summary>
    private double _inputAt;

    /// <summary>The game is open with nobody at it: it stops asking riffover.com for things until something is pressed (OnlinePace).</summary>
    private bool Away => OnlinePace.Away(Now - _inputAt, _phase is Phase.Intro or Phase.Playing or Phase.Cue, InRoom);

    private bool FriendsPossible => OnlinePace.FriendsPossible(_peopleLoaded, _people.Any(p => p.YouFollow));

    /// <summary>What friends see the player doing: playing a song, in a room (its code while it has a free place), or in the menus.</summary>
    private Activity CurrentActivity()
    {
        if (_phase is Phase.Intro or Phase.Playing or Phase.Paused or Phase.Cue)
        {
            return new Activity("playing");
        }

        if (_room is { InRoom: true } room)
        {
            // The code goes to friends only while the host lets friends join (WHO CAN JOIN) and there's a place free.
            return new Activity("room", room.DoingOf(room.Host).Friends && !RoomOnLan && room.Pcs.Count < LoopbackRelay.MaxPcs ? room.Code : null);
        }

        return new Activity("menu");
    }

    // --- Hooks for builds run from source ---------------------------------------------------------------------
    // --sign-in starts signing in at launch (the code goes to the log), --friends-shot=<png> opens FRIENDS and saves
    // it once the lists are in, --join-friend=<username> joins that friend's room as Enter on their row would.

    private bool _devChecked;
    private bool _devSignIn;
    private string? _devFriendsShot;
    private string? _devJoinFriend;
    private double _devLoadedAt = -1;

    private void TickFriendsDev()
    {
        if (!_devChecked)
        {
            _devChecked = true;
            if (OS.HasFeature("template"))
            {
                return;
            }

            var args = AllCmdlineArgs();
            string? Arg(string name) => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
            _devFriendsShot = Arg("--friends-shot=");
            _devJoinFriend = Arg("--join-friend=");
            if (args.Contains("--sign-in") && !_account.SignedIn)
            {
                _devSignIn = true;
                BeginSignIn();
            }

            if (_devFriendsShot != null)
            {
                EnterFriends(Phase.Menu);
            }
        }

        if ((_devFriendsShot == null && _devJoinFriend == null) || !_peopleLoaded)
        {
            return;
        }

        if (_devLoadedAt < 0)
        {
            _devLoadedAt = Now;
        }

        if (_devFriendsShot is { } shot && Now - _devLoadedAt > 1.5)
        {
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GD.Print($"[friends] saved {shot} with {_people.Count} people");
            _devFriendsShot = null;
        }

        if (_devFriendsShot == null && _devJoinFriend is { } who)
        {
            if (_people.FirstOrDefault(p => string.Equals(p.Username, who, StringComparison.OrdinalIgnoreCase)) is { Room: not null } friend)
            {
                _devJoinFriend = null;
                OpenPerson(friend);
            }
            else if (Now - _peopleAt > 5)
            {
                _peopleAt = Now - 115; // ask again in a few seconds
            }
        }
    }

    private void TickFriends()
    {
        TickFriendsDev();
        TickFollow();
        TickInvites();
        // A new sign-in (or signing out) makes a new client.
        if (!ReferenceEquals(_friendsAccount, _account))
        {
            _friendsAccount = _account;
            _friends = null;
            _people = Array.Empty<Person>();
            _peopleLoaded = false;
            _reported = null;
            _signedOn = false;
            _profileRead = false;
        }

        TickPeople();
        if (ShotRequested || !_account.SignedIn)
        {
            return;
        }

        if (!_profileRead)
        {
            // Once a launch: the name and picture as riffover.com has them now (the picture shows in rooms).
            _profileRead = true;
            var account = _account;
            _ = Task.Run(() => account.RefreshProfileAsync(_friendsCts.Token));
        }

        if (_reportTask is { IsCompleted: true } done)
        {
            _reportTask = null;
            if (!done.IsCompletedSuccessfully || !done.Result)
            {
                _reported = null; // try again at the next tick that's due
                _reportedAt = Now - ReportEverySec + 15;
            }
        }

        if (!_settings.ShowOnline)
        {
            if (_signedOn && _reportTask == null)
            {
                _signedOn = false;
                _reported = null;
                var friends = Friends;
                _ = Task.Run(() => friends.SignOffAsync(_friendsCts.Token));
            }

            return;
        }

        // Away, or with nobody who could see it: friends see the player go offline a couple of minutes later.
        if (Away || !FriendsPossible)
        {
            return;
        }

        var now = CurrentActivity();
        if (_reportTask != null || (now == _reported && Now - _reportedAt < ReportEverySec))
        {
            return;
        }

        _reported = now;
        _reportedAt = Now;
        _signedOn = true;
        var client = Friends;
        _reportTask = Task.Run(() => client.ReportAsync(now, _friendsCts.Token));
    }

    private void DisposeFriends()
    {
        // Closing: friends see the player go offline now, not in a few minutes. Short, so quitting never waits long.
        if (_signedOn && _friends is { } friends)
        {
            try
            {
                Task.Run(() => friends.SignOffAsync(CancellationToken.None)).Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
                // Offline: they'll see it go quiet instead.
            }
        }

        _friendsCts.Cancel();
    }

    /// <summary>Settings → PRIVACY.</summary>
    private MenuEntry PresenceEntry() => new("presence", new MenuItem("SHOW FRIENDS I'M ONLINE", _settings.ShowOnline ? "ON" : "OFF",
        _settings.ShowOnline
            ? "Friends (people you follow who follow you back) see when you're online, playing or in a room, and can join your room while it has space. Nobody else sees it."
            : "Friends see you as offline, with when you were last on before you turned this off. You still see them.",
        Adjustable: true), ToggleShowOnline, _ => ToggleShowOnline());

    /// <summary>Who can join the rooms this player opens. On the room screen and in Settings → PRIVACY.</summary>
    private MenuEntry RoomPrivacyEntry() => new("roomprivacy", new MenuItem("WHO CAN JOIN MY ROOMS", _settings.RoomFriendsJoin ? "FRIENDS + CODE" : "CODE ONLY",
        _settings.RoomFriendsJoin
            ? "Friends see your room on their FRIENDS list and join in one press; anyone else needs the code. Rooms are never public."
            : "Only people you give the code can join. Friends see you're in a room, not which one.",
        Adjustable: true), ToggleRoomPrivacy, _ => ToggleRoomPrivacy());

    private void ToggleRoomPrivacy()
    {
        _settings.RoomFriendsJoin = !_settings.RoomFriendsJoin;
        _settings.Save();
        _reported = null;
        Toast(_settings.RoomFriendsJoin ? "Friends and anyone with the code" : "Only people with the code", _settings.RoomFriendsJoin
            ? "Friends can join your rooms from their FRIENDS list."
            : "Friends don't see which room you're in.");
    }

    private void ToggleShowOnline()
    {
        _settings.ShowOnline = !_settings.ShowOnline;
        _settings.Save();
        _reported = null;
        Toast(_settings.ShowOnline ? "Friends see when you're online" : "Friends see you as offline", _settings.ShowOnline
            ? "Only people you follow who follow you back."
            : "Turn it back on here any time.");
    }

    // --- The list ---------------------------------------------------------------------------------------------

    /// <summary>The main menu's FRIENDS row: how many friends are online, or a room to join.</summary>
    private MenuEntry FriendsMenuEntry()
    {
        var rooms = _people.Count(p => p.Friend && p.Room != null);
        var online = _people.Count(p => p.Friend && p.Online);
        var badge = rooms > 0 ? $"{rooms} ROOM{(rooms == 1 ? "" : "S")} TO JOIN" : online > 0 ? $"{online} ONLINE" : "";
        return new MenuEntry("friends", new MenuItem("FRIENDS", Badge: badge,
            Hint: "Who's online, and their rooms to join. Add friends by username: when you follow each other, you're friends."), () => EnterFriends(Phase.Menu));
    }

    private void EnterFriends(Phase from)
    {
        _crowd.MenuConfirm();
        _friendsFrom = from;
        _phase = Phase.Settings;
        _settingsPage = SettingsPage.Friends;
        _personOpen = null;
        _menuSel.Remove(Phase.Settings);
        _peopleAt = double.NegativeInfinity; // fresh as it opens
    }

    /// <summary>The lists: every 20 s while FRIENDS is open, every 2 minutes otherwise (for the main menu's count).</summary>
    private void TickPeople()
    {
        if (_peopleTask is { IsCompleted: true } done)
        {
            _peopleTask = null;
            if (done.IsCompletedSuccessfully && done.Result is { } people)
            {
                _people = people;
                _peopleLoaded = true;
                _peopleError = "";
            }
            else if (!done.IsCompletedSuccessfully)
            {
                _peopleError = "Couldn't reach riffover.com. Trying again in a moment.";
            }
        }

        if (!_account.SignedIn || ShotRequested || _peopleTask != null || Away)
        {
            return;
        }

        var open = _phase == Phase.Settings && _settingsPage == SettingsPage.Friends;
        if (Now - _peopleAt < OnlinePace.PeopleEverySec(open, _peopleLoaded, _people.Any(p => p.YouFollow)))
        {
            return;
        }

        _peopleAt = Now;
        var client = Friends;
        _peopleTask = Task.Run(() => client.PeopleAsync(_friendsCts.Token));
    }

    private void RefreshPeopleSoon() => _peopleAt = double.NegativeInfinity;

    private List<MenuEntry> FriendsMenu()
    {
        var list = new List<MenuEntry>();
        if (!_account.SignedIn)
        {
            list.Add(new MenuEntry("signin", new MenuItem("SIGN IN", "",
                "Friends are people you follow on riffover.com who follow you back. Sign in to see who's online and join their rooms."), () => { EnterAccountPage(); }));
            list.Add(new MenuEntry("back", new MenuItem("BACK"), FriendsBack));
            return list;
        }

        if (_personOpen != null && _people.FirstOrDefault(p => p.Username == _personOpen) is { } open)
        {
            return PersonPage(open);
        }

        list.AddRange(InviteEntries());
        list.Add(new MenuEntry("add", new MenuItem("ADD A FRIEND", "",
            "Follow someone by their riffover.com username. When they follow you back, you're friends: you see when each other is online and can join each other's rooms."),
            AskAddFriend));

        if (!_peopleLoaded)
        {
            list.Add(new MenuEntry("loading", new MenuItem(_peopleError.Length > 0 ? "CAN'T REACH RIFFOVER" : "LOADING…", "", _peopleError.Length > 0 ? _peopleError : "Asking riffover.com for your friends."), () => { }));
        }
        else if (_people.Count == 0)
        {
            list.Add(new MenuEntry("none", new MenuItem("NO FRIENDS YET", "",
                "Add a friend by username above, or follow players from their profiles on riffover.com. Friends who follow you back show here."), () => { }));
        }

        var now = DateTime.UtcNow;
        foreach (var p in _people)
        {
            var person = p;
            var hint = p.Friend
                ? p.Room != null ? $"@{p.Username} is in a room with space. Enter to join, remove them, or see their profile."
                : p.Online ? $"@{p.Username} is on Riffover now. Enter to remove them or see their profile."
                : $"@{p.Username}, your friend. Enter to remove them or see their profile."
                : p.FollowsYou ? $"@{p.Username} follows you. Enter to follow them back and be friends."
                : $"You follow @{p.Username}. When they follow you back, you're friends. Enter to unfollow.";
            list.Add(new MenuEntry("person:" + p.Username, new MenuItem(p.DisplayName.ToUpperInvariant(), FriendsClient.StatusOf(p, now), hint),
                () => OpenPerson(person)));
        }

        list.Add(new MenuEntry("back", new MenuItem("BACK"), FriendsBack));
        return list;
    }

    private void OpenPerson(Person p)
    {
        _crowd.MenuConfirm();
        // Joining is what a room row is for: straight in.
        if (p.Friend && p.Room is { } code && RoomsOffered && !(_room is { } r && r.Code == code))
        {
            JoinFriendRoom(p, code);
            return;
        }

        _personOpen = p.Username;
        _menuSel.Remove(Phase.Settings);
    }

    private List<MenuEntry> PersonPage(Person p)
    {
        var list = new List<MenuEntry>();
        var name = p.DisplayName.ToUpperInvariant();
        if (p.Friend && p.Room is { } code)
        {
            list.Add(new MenuEntry("join", new MenuItem("JOIN THEIR ROOM", RoomClient.Pretty(code),
                RoomsOffered ? "Joins their room: you play the songs the host picks, together." : "This build can't join online rooms yet."),
                () => JoinFriendRoom(p, code)));
        }

        if (InviteEntry(p) is { } invite)
        {
            list.Add(invite);
        }

        if (p.Friend)
        {
            list.Add(new MenuEntry("remove", new MenuItem("REMOVE FRIEND", "",
                "You stop following them, so you're not friends anymore: you stop seeing each other online. They aren't told."),
                () => AskFirst(new ConfirmQuestion($"REMOVE {ConfirmQuestion.Quote(p.DisplayName)}?",
                    "You stop following them, so you're not friends anymore and stop seeing when each other is online. They aren't told.",
                    "REMOVE", "Add them again any time by username.", "Friends"), () => Unfollow(p, removed: true))));
        }
        else if (p.FollowsYou)
        {
            list.Add(new MenuEntry("followback", new MenuItem("FOLLOW BACK", "", $"Follow @{p.Username} too, and you're friends."), () => Follow(p.Username)));
        }
        else
        {
            list.Add(new MenuEntry("unfollow", new MenuItem("UNFOLLOW", "", "Stop following them. They aren't told."), () => Unfollow(p, removed: false)));
        }

        list.Add(new MenuEntry("profile", new MenuItem("SEE THEIR PROFILE", "", $"Opens @{p.Username} on riffover.com in your browser."),
            () => OS.ShellOpen($"{SiteBase}/u/{Uri.EscapeDataString(p.Username)}")));
        list.Add(new MenuEntry("back", new MenuItem("BACK"), FriendsBack));
        return list;
    }

    private void JoinFriendRoom(Person p, string code)
    {
        if (!RoomsOffered)
        {
            Toast("Online rooms aren't open yet", "This build of Riffover can't join rooms.");
            return;
        }

        GD.Print("[friends] joining a friend's room");
        _personOpen = null;
        OpenRoomLink(code);
    }

    private void Unfollow(Person p, bool removed)
    {
        var client = Friends;
        _people = _people.Where(x => x.Username != p.Username).ToList(); // gone from the list at once
        _personOpen = null;
        _menuSel.Remove(Phase.Settings);
        _ = Task.Run(async () =>
        {
            var ok = await client.UnfollowAsync(p.Username, _friendsCts.Token);
            _exploreDone.Enqueue(() =>
            {
                RefreshPeopleSoon();
                Toast(ok ? removed ? $"Removed {p.DisplayName}" : $"Unfollowed {p.DisplayName}" : $"Couldn't remove {p.DisplayName}",
                    ok ? "They aren't told. Add them again any time by username." : "Couldn't reach riffover.com. Try again in a moment.");
            });
        });
    }

    private bool _profileRead;
    private Task<(bool Ok, string Message)>? _followTask;
    private string _followName = "";

    /// <summary>FOLLOW BACK on a person's page.</summary>
    private void Follow(string username)
    {
        if (_followTask != null)
        {
            return;
        }

        _crowd.MenuConfirm();
        _followName = username;
        _followTask = Friends.FollowAsync(username, _friendsCts.Token);
    }

    private void TickFollow()
    {
        if (_followTask is not { IsCompleted: true } done)
        {
            return;
        }

        _followTask = null;
        var (ok, message) = done.IsCompletedSuccessfully ? done.Result : (false, "Couldn't reach riffover.com. Try again in a moment.");
        var known = _people.FirstOrDefault(p => string.Equals(p.Username, _followName, StringComparison.OrdinalIgnoreCase));
        Toast(ok ? $"You and {known?.DisplayName ?? _followName} are friends" : $"Couldn't follow {_followName}",
            ok ? "You see when each other is online, and can join each other's rooms." : message);
        RefreshPeopleSoon();
    }

    /// <summary>ADD A FRIEND: the username, asked for in a dialog that stays open saying why until it works.</summary>
    private void AskAddFriend() =>
        AskText(ConfirmQuestion.Typing("ADD A FRIEND", "Their riffover.com username. When they follow you back, you're friends.", "ADD", "username", 40,
                c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or '@' ? c : null, "Friends"),
            name =>
            {
                var clean = name.Trim().TrimStart('@');
                return string.Equals(clean, _account.Username, StringComparison.OrdinalIgnoreCase)
                    ? Task.FromResult<string?>("That's you. Type a friend's username.")
                    : Friends.FollowAsync(clean, _friendsCts.Token).ContinueWith(t => t.Result.Ok ? null : t.Result.Message, TaskScheduler.Default);
            },
            name =>
            {
                var clean = name.Trim().TrimStart('@');
                var known = _people.FirstOrDefault(p => string.Equals(p.Username, clean, StringComparison.OrdinalIgnoreCase));
                Toast(known?.FollowsYou == true ? $"You and {known.DisplayName} are friends" : $"Following {clean}",
                    known?.FollowsYou == true ? "You see when each other is online, and can join each other's rooms." : "When they follow you back, you're friends.");
                _personOpen = null;
                RefreshPeopleSoon();
            });

    private void FriendsBack()
    {
        _crowd.MenuBack();
        if (_personOpen is { } open)
        {
            _personOpen = null;
            _menuSel[Phase.Settings] = "person:" + open;
            return;
        }

        _settingsPage = SettingsPage.Main;
        _phase = _friendsFrom;
        _menuSel[_friendsFrom] = "friends";
    }
}
