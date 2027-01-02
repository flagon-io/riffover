using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;
using Riffover.Charts.Import;
using Riffover.Game;
using Riffover.Online;
using Riffover.Online.Rooms;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// PLAY ONLINE: a room with friends on other PCs (docs/online-multiplayer.md). The host opens a room (signed in) and gets a
/// code; friends join with it. The host picks songs from their setlist; everyone else's PC finds the song in its own
/// library (or takes the host's chart when theirs differs), and part select shows every PC's players. The host starts
/// the song when everyone is ready, and every PC counts in to the same moment on the relay's clock. Each PC judges its
/// own players and shares snapshots (<see cref="RoomClient"/> is the seat feed); pausing pauses everyone.
/// </summary>
public partial class Main
{
    /// <summary>The relay, unless --relay= or RIFFOVER_RELAY says otherwise (services/rooms runs one locally on 8787).</summary>
    private const string DefaultRelay = "wss://rooms.riffover.com/rooms";

    private RoomClient? _room;
    private string _roomSeatsSent = "";

    /// <summary>The shared start (and resume) moment on this PC's clock (seconds), set by the room for the next count-in.</summary>
    private double _roomStartAt = -1, _roomResumeAt = -1, _roomResumeFrom = -1;

    /// <summary>Where each PC stopped when the song paused: the room resumes from the earliest.</summary>
    private double _roomPausedAt = -1;

    private string _roomStatus = "";

    /// <summary>The host's pick this PC is downloading from Explore (or waiting on Explore's list for), and how far it had got when last told.</summary>
    private RoomSong? _roomGetting;
    private string _roomGettingId = "";
    private int _roomGettingSent = -1;
    private bool _roomGettingAsked;

    /// <summary>The host's pick this PC asked the host to send, and how far it had got when last told the room.</summary>
    private RoomSong? _roomReceiving;
    private int _roomReceivingSent = -1;

    /// <summary>A song that arrived from the host, being unpacked, then waited for in the library (after a scan).</summary>
    private System.Threading.Tasks.Task<string>? _roomUnpack;
    private RoomSong? _roomImporting;
    private bool _roomImportScanned;

    /// <summary>The host zipping song folders that PCs asked for, off the main thread.</summary>
    private readonly List<(System.Threading.Tasks.Task<byte[]> Zip, int Pc, string Key)> _roomPacking = new();

    private bool InRoom => _room is { InRoom: true };

    /// <summary>
    /// Whether the room service is live (wss://rooms.riffover.com/rooms). Off, PLAY ONLINE (and riffover://room links)
    /// only show when a relay is given with --relay= or RIFFOVER_RELAY.
    /// </summary>
    private const bool RoomsLive = true;

    private static string? RelayOverride =>
        AllCmdlineArgs().FirstOrDefault(a => a.StartsWith("--relay=", StringComparison.Ordinal))?["--relay=".Length..]
        ?? (System.Environment.GetEnvironmentVariable("RIFFOVER_RELAY") is { Length: > 0 } env ? env : null);

    private static string RelayUrl => RelayOverride ?? DefaultRelay;

    private static bool RoomsOffered => RoomsLive || RelayOverride != null;

    /// <summary>--net-delay=120,30 in dev builds: every round trip to the relay 120 ms slower, plus up to 30 ms jitter.</summary>
    private static (double, double)? NetDelay =>
        !OS.HasFeature("template") && AllCmdlineArgs().FirstOrDefault(a => a.StartsWith("--net-delay=", StringComparison.Ordinal)) is { } arg
            ? DelayedRoomTransport.Parse(arg["--net-delay=".Length..])
            : null;

    /// <summary>
    /// Which page the room screen shows outside a room: PLAY's (the band and PICK A SONG) or PLAY ONLINE's, a row on
    /// it (open, join, this network, friends). Both have the band's lobby beside them; in a room it's the room's page.
    /// </summary>
    private bool _onlinePage;

    /// <summary>The room screen; <paramref name="online"/> picks PLAY ONLINE's page or PLAY's, left out it stays as it was.</summary>
    private void EnterRoomScreen(bool? online = null)
    {
        if (online is { } o)
        {
            _onlinePage = o;
        }

        _phase = Phase.Room;
        _menuSel.Remove(Phase.Room);
        _roomListPick = false;
    }

    // --- Opening and joining ----------------------------------------------------------------------------------

    private void OpenRoom()
    {
        if (!_account.SignedIn)
        {
            Toast("Sign in to open a room", "Opening a room takes a riffover.com account; friends can join yours without one.");
            SignInFromMenu();
            return;
        }

        Connect(null);
    }

    private void JoinRoom(string code)
    {
        var clean = new string(code.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (clean.Length != 6)
        {
            Toast("A room code has six letters and numbers", "Like K7Q-2MX: ask the host for theirs.");
            return;
        }

        Connect(clean);
    }

    /// <summary>A riffover://room link: the room page, joining that room (asking first when it means leaving another).</summary>
    private void OpenRoomLink(string code)
    {
        if (!RoomsOffered)
        {
            Toast("Online rooms aren't open yet", "This build of Riffover can't join rooms. Play together on one PC in the meantime.");
            return;
        }

        if (_phase == Phase.Part)
        {
            _partSong = null;
        }

        EnterRoomScreen(online: true);
        if (_room is { } current && current.Code == code)
        {
            return;
        }

        if (code.Length == 0)
        {
            // --room=open: a local relay (services/rooms run without the API) needs no account, so neither does a dev build here.
            var local = !OS.HasFeature("template") && Uri.TryCreate(RelayUrl, UriKind.Absolute, out var relay) && relay.IsLoopback;
            if (local)
            {
                Connect(null);
            }
            else
            {
                OpenRoom();
            }
        }
        else if (InRoom)
        {
            AskFirst(new ConfirmQuestion("JOIN ANOTHER ROOM?", $"You're in room {RoomClient.Pretty(_room!.Code)}. Leave it for {RoomClient.Pretty(code)}?", "JOIN", "", "Room link"),
                () => JoinRoom(code));
        }
        else
        {
            JoinRoom(code);
        }
    }

    private async void Connect(string? code, string? rejoin = null)
    {
        LeaveRoom(quiet: true);
        _roomStatus = code == null ? "Opening a room…" : $"Joining {RoomClient.Pretty(code)}…";
        string? token = null;
        if (_account.SignedIn)
        {
            try
            {
                token = await _account.AccessTokenAsync(_accountCts.Token);
            }
            catch (Exception)
            {
                // offline: join as a guest
            }
        }

        IRoomTransport transport = new WebSocketRoomTransport(new Uri(RelayUrl));
        if (NetDelay is var (rtt, jitter))
        {
            transport = new DelayedRoomTransport(transport, () => Now * 1000, rtt, jitter);
            GD.Print($"[room] simulating {rtt:0} ms round trips, up to {jitter:0} ms jitter");
        }

        StartRoom(transport, token, code, rejoin); // Main.Lan.cs
        GD.Print($"[room] connecting to {RelayUrl} ({(code == null ? "open" : "join " + code)})");
    }

    private void LeaveRoom(bool quiet = false)
    {
        if (_room == null)
        {
            return;
        }

        GD.Print($"[room] leaving {_room.Code}");
        ForgetRoomPlace();
        _room.Leave();
        _room = null;
        StopLan(); // Main.Lan.cs: a room hosted here closes
        _feed = new InMemorySeatFeed();
        _roomStatus = "";
        ClearRemoteSeats();
        if (!quiet)
        {
            Toast("Left the room", "");
        }
    }

    private void ClearRemoteSeats()
    {
        foreach (var s in _lobby.Seats.Where(s => s.Owner.IsRemote).ToList())
        {
            _lobby.Release(s.Index);
        }

        if (_lobby.Watching)
        {
            _lobby.Play(InputDevices.Keyboard); // out of the room, a PC that watched plays on its own again
        }
    }

    // --- Every frame --------------------------------------------------------------------------------------------

    private void TickRoom()
    {
        if (!_rejoinChecked && _phase == Phase.Menu && _shot == null)
        {
            _rejoinChecked = true;
            OfferRejoin();
        }

        TickLan(); // Main.Lan.cs
        TickDemo(); // Main.Demo.cs: rooms with nobody at the controllers (dev builds)
        TickSmoke(); // Main.Smoke.cs: --smoke-play
        if (_room == null)
        {
            return;
        }

        _room.Poll();
        while (_room != null && _room.TryEvent(out var e))
        {
            OnRoomEvent(e);
        }

        if (_room is not { InRoom: true } room)
        {
            return;
        }

        // Players the host gave a place, from other PCs, into this PC's open seats, and this PC's own seats out to them when
        // they change. A seat of this PC's the host turned down goes first (the room's places were taken).
        SettleRoomPlaces(room); // Main.Watch.cs
        var claims = room.Pcs.ToDictionary(p => p.Id, p => room.SeatsOf(p.Id));
        var remoteSeats = RoomSeating.Apply(_lobby, room.You, claims, room.NameOf, room.IsPlaying);
        room.MapSeats(remoteSeats);
        foreach (var (seat, line) in RoomSeating.Lines(remoteSeats, claims))
        {
            _plays[seat].VocalLine = line; // the line each singer elsewhere picked: harmonies split across PCs
        }

        var mine = _lobby.Seats.Where(s => s.Owner.IsLocal).Select(s => new RoomSeat(s.Index, _plays[s.Index].Part,
            _phase == Phase.Part ? _plays[s.Index].Step == 2 : s.Ready, s.Index == _lobby.AccountSeat ? "" : $"{room.NameOf(room.You)} {s.Index + 1}",
            _plays[s.Index].VocalLine)).ToList();
        var key = string.Join("|", mine.Select(s => $"{s.Seat},{s.Part},{s.Ready},{s.Name},{s.Line}"));
        if (key != _roomSeatsSent)
        {
            _roomSeatsSent = key;
            room.SendSeats(mine);
        }

        TickRoomGetting(room);
        TickRoomSharing(room);
        TickRoomCatchUp(room);
        var (what, detail) = RoomDoingNow();
        room.SetDoing(what, detail, RoomAvatarSeed, _account.SignedIn ? _account.Picture : "", room.IsHost && _settings.RoomFriendsJoin);
        // A room hosted here ends with this game, so only a guest keeps its place (online, or on this network).
        if (room.RejoinToken.Length > 0 && _lanHost == null && Now - _roomSavedAt > 30)
        {
            _roomSavedAt = Now;
            SaveRoomPlace(room);
        }

        if (room.IsHost && _phase is Phase.Results or Phase.Room or Phase.Menu or Phase.Setlist)
        {
            room.EndRun(); // a PC that comes back now waits for the next song
        }
        if (_phase == Phase.Part && room.IsHost)
        {
            TryStartAll(); // remote players' ready arrives any time
        }

        SettleRoomTour(); // Main.RoomTour.cs: how a gig went, once everyone's last notes are in
        TickRoomSetlist(room); // Main.RoomSetlist.cs: a songlist played as a room moves on by itself
    }

    private void OnRoomEvent(RoomEvent e)
    {
        switch (e)
        {
            case RoomChanged when _room is { } room:
                if (_roomStatus.Length > 0)
                {
                    _roomStatus = "";
                    _menuSel.Remove(Phase.Room); // from CANCEL to the room's first row
                    GD.Print($"[room] in {room.Code} as PC {room.You} (host PC {room.Host})");
                    Toast(room.IsHost ? $"Room {RoomClient.Pretty(room.Code)} is open" : $"In {room.NameOf(room.Host)}'s room",
                        room.IsHost ? RoomOnLan ? "PCs on this network see it on PLAY ONLINE. Pick a song when everyone's here." : "Give friends the code. Pick a song when everyone's here." : "The host picks the songs.");
                }

                break;
            case RoomClosed closed:
                OnRoomClosed(closed);
                break;
            case RoomSongPicked picked:
                OnSongPicked(picked.Song);
                break;
            case RoomSetlistChanged when _room is { IsHost: false } room:
                if (room.Setlist is { At: 0 } started && started.Name != _roomListHeard)
                {
                    Toast($"{room.NameOf(room.Host)} is playing “{Short(started.Name)}”", $"{started.Songs.Count} songs, one after another. After the first, you keep your part: back out of READY on part select to change it.");
                }
                else if (room.Setlist == null && _roomListHeard.Length > 0)
                {
                    Toast($"{room.NameOf(room.Host)} stopped the list", "The host picks songs one at a time again.");
                }

                _roomListHeard = room.Setlist?.Name ?? "";
                break;
            case RoomTourChanged heard when _room is { } room:
                OnRoomTour(room, heard.Tour); // Main.RoomTour.cs
                break;
            case RoomSongCleared when _room is { IsHost: false }:
                _roomReadyKey = "";
                if (_phase == Phase.Part)
                {
                    _partSong = null;
                    EnterRoomScreen(); // the song this part select was for isn't the room's any more
                }

                break;
            case RoomHostChanged changed when _room is { } room:
                OnRoomHostChanged(room, changed);
                break;
            case RoomHaveChanged { Answer: RoomHave.Getting } have when _room is { IsHost: true } room && room.ProgressOf(have.Pc) == 0:
                Toast($"{room.NameOf(have.Pc)} is getting “{Short(room.Song?.Title ?? "")}”", room.Song?.SendBytes > 0 && room.Song.Catalog.Length == 0
                    ? "Your PC is sending it. The song can start once it's in." : "From Explore. The song can start once it's in.");
                break;
            case RoomHaveChanged have when have.Answer == RoomHave.Cant && _room is { } room:
                Toast($"{room.NameOf(have.Pc)} doesn't have this song", "Pick one everyone has (the room marks them), or wait for them to get it.");
                break;
            case RoomChartRequested request when _room is { IsHost: true } room:
                SendChartTo(request.Pc, request.Key);
                break;
            case RoomSongRequested request when _room is { IsHost: true }:
                PackSongFor(request.Pc, request.Key);
                break;
            case RoomSongReceived received:
                TakeHostsSong(received.Key, received.Zip);
                break;
            case RoomChartReceived chart:
                TakeHostsChart(chart.Key, chart.Zip);
                break;
            case RoomStart start:
                OnRoomStart(start);
                break;
            case RoomPaused paused when _room is { } room:
                _roomPausedAt = _roomPausedAt < 0 ? paused.AtSec : Math.Min(_roomPausedAt, paused.AtSec);
                if (_phase is Phase.Intro or Phase.Playing)
                {
                    EnterPause(sendPause: true, stoppedAt: null, fromRoom: true);
                    Toast($"{room.NameOf(paused.Pc)} paused", room.IsHost ? "RESUME counts everyone back in." : "RESUME asks the host to count everyone back in.");
                }

                break;
            case RoomResumeRequested when _room is { IsHost: true } && _phase == Phase.Paused:
                ResumeRoom();
                break;
            case RoomResumeRequested when _room is { IsHost: true } room && _phase is not (Phase.Intro or Phase.Playing) && _roomPausedAt >= 0:
                room.ResumeIn(_roomPausedAt, 4000); // the host left the song: the ones still in it count back in without this PC
                _roomPausedAt = -1;
                break;
            case RoomCatchUp catchUp:
                _roomCatchUp = catchUp; // acted on once this PC's clock has settled (TickRoomCatchUp)
                break;
            case RoomResumed resumed when _phase is not (Phase.Intro or Phase.Playing or Phase.Paused) && _roomJoinOnResume is { } waiting
                && waiting == _room?.Song?.Key && SongByKey(waiting) is { } song:
                _roomJoinOnResume = null;
                JoinRunInProgress(song, resumed.AtLocalMs - resumed.FromSec * 1000);
                break;
            case RoomResumed resumed when _phase == Phase.Paused:
                _roomResumeFrom = resumed.FromSec;
                _roomResumeAt = resumed.AtLocalMs / 1000;
                _roomPausedAt = -1;
                BeginResume();
                break;
        }
    }

    private void OnRoomClosed(RoomClosed closed)
    {
        GD.Print($"[room] closed: {closed.Code} {closed.Message}");
        SettleRoomTour(now: true); // a gig that was waiting for the others' notes: what's in is what counts
        if (closed.Code != "lost")
        {
            ForgetRoomPlace(); // a lost connection keeps its place a while: the next launch can come back
        }

        var (title, body) = closed.Code switch
        {
            "host-left" => ("The host left, so the room closed", RoomOnLan ? "A room on this network ends with its host's game. Open your own, or join another."
                : "Nobody left in it was signed in to take over. Open your own room, or join another with its code."),
            "removed" => ("The host removed you from the room", ""),
            "not-found" => ("No room with that code", "Check the code with the host: it's six letters and numbers, like K7Q-2MX."),
            "full" => ("That room is full", "A room holds eight PCs."),
            "slow-down" => ("Too many codes tried", "Wait a few minutes, then try again."),
            "sign-in" => ("Sign in to open a room", "Opening a room takes a riffover.com account; joining one doesn't."),
            "lost" => ("Lost the room", closed.Message),
            _ => ("The room closed", closed.Message),
        };
        _room = null;
        StopLan();
        _feed = new InMemorySeatFeed();
        _roomStatus = "";
        ClearRemoteSeats();
        Toast(title, body);
        if (_phase is Phase.Part or Phase.Room)
        {
            _partSong = null;
            EnterRoomScreen();
        }
    }

    /// <summary>
    /// The room passed to another PC. A new host that isn't in a song keeps the last pick when it can play the same chart,
    /// and takes it back otherwise (everyone's part select for it closes). In a song, the song plays on and the new host
    /// answers RESUME.
    /// </summary>
    private void OnRoomHostChanged(RoomClient room, RoomHostChanged changed)
    {
        GD.Print($"[room] host passed from PC {changed.From} to PC {room.Host}");
        var old = room.Pcs.FirstOrDefault(p => p.Id == changed.From);
        var why = old == null ? $"{changed.FromName} left" : old.Away ? $"{changed.FromName} dropped out" : $"{changed.FromName} handed it over";
        if (!room.IsHost)
        {
            if (room.You == changed.From && room.Song is { } mine)
            {
                _roomReadyKey = mine.Key; // the old host has its own pick: the room page still offers it
            }

            if (_phase == Phase.Tour)
            {
                EnterRoomScreen(); // the new host picks the songs: this PC's tour keeps
            }

            Toast($"{room.NameOf(room.Host)} is the host now", room.You == changed.From ? "They pick the songs and start them. You're still in the room." : $"{why}. {room.NameOf(room.Host)} picks the songs now.");
            return;
        }

        var inSong = _phase is Phase.Intro or Phase.Playing or Phase.Paused;
        if (!inSong)
        {
            room.EndRun();
            if (room.Song is { } pick && !(SongByKey(pick.Key) is { } song && CanPlayHere(song) && (pick.Chart.Length == 0 || SafeHash(song.Path) == pick.Chart)))
            {
                room.ClearSong(); // this PC can't play the last host's pick: the room picks again
            }
        }

        Toast("You're the host now", $"{why}. You pick the songs and start them{(inSong ? ", and RESUME counts everyone back in" : "")}.");
    }

    /// <summary>
    /// Who the room would pass to if its host left now: the first to join of the signed-in PCs, one that's here before one
    /// that's away (the relay's rule, where opening a room needs an account). Null on this network, where the room ends with
    /// the host's game, or when there's nobody.
    /// </summary>
    private RoomPc? NextHost(RoomClient room) => RoomOnLan ? null
        : room.Pcs.Where(p => p.Id != room.Host && p.SignedIn).OrderBy(p => p.Away).ThenBy(p => p.Id).FirstOrDefault();

    // --- The song ----------------------------------------------------------------------------------------------

    /// <summary>The host's last pick has been played: picking the same song again is news to the room.</summary>
    private bool _roomPickPlayed;

    /// <summary>The host's part select opened on a song: tell the room, with this chart's fingerprint.</summary>
    private void RoomPickSong(SongEntry song)
    {
        if (_room is not { IsHost: true } room)
        {
            return;
        }

        var versus = _settings.RoomVersus && !_onTour; // a tour's one band
        var chart = SafeHash(song.Path);
        if (!_roomPickPlayed && room.Song is { } already && already.Key == song.TrackKey && already.Chart == chart && already.Versus == versus)
        {
            return; // back on part select for the song already picked: nothing new for the room
        }

        var catalog = CatalogSongFor(song.TrackKey)?.Id ?? "";
        // A song folder with its own audio can go to a PC that hasn't got it; a chart over the music app never does.
        var send = catalog.Length == 0 && HasOwnAudioFiles(song) ? SharedSong.SizeOf(song.Provenance!.ImportedFrom!) : 0;
        room.PickSong(new RoomSong(song.TrackKey, song.Title, song.Artist, chart, catalog, send, versus));
        _roomPickPlayed = false;
        GD.Print($"[room] picked {song.TrackKey} ({chart[..Math.Min(8, chart.Length)]})");
    }

    private static string SafeHash(string dir)
    {
        try
        {
            return ChartVersions.CurrentHash(dir);
        }
        catch (Exception)
        {
            return "";
        }
    }

    /// <summary>A guest hears the host's pick: play it from this PC's library, offer the host's chart, or say it isn't here.</summary>
    private void OnSongPicked(RoomSong pick)
    {
        if (_room is not { } room)
        {
            return;
        }

        if (_roomGetting?.Key != pick.Key)
        {
            _roomGetting = null; // a new pick: whatever was downloading for the last one carries on, but isn't the room's
        }

        var song = SongByKey(pick.Key);
        if (song == null && OfferFromExplore(pick))
        {
            return;
        }

        if (song == null && pick.SendBytes > 0 && OfferFromHost(pick))
        {
            return;
        }

        if (song == null || !CanPlayHere(song))
        {
            room.Answer(pick.Key, RoomHave.Cant);
            Toast($"{room.NameOf(room.Host)} picked “{Short(pick.Title)}”", song == null
                ? "It isn't in your setlist, so you'll sit this one out. Riffover never sends audio between PCs."
                : "It plays along with a music app, and this PC can't follow one yet.");
            return;
        }

        if (pick.Chart.Length > 0 && SafeHash(song.Path) is var mine && mine.Length > 0 && mine != pick.Chart)
        {
            room.Answer(pick.Key, RoomHave.Different);
            if (!CanVersion(song))
            {
                Toast("Your chart for this song is different from the host's", "It's an imported chart, which Riffover doesn't change. Ask the host to pick another song.");
                return;
            }

            AskFirst(new ConfirmQuestion("YOUR CHART IS DIFFERENT",
                    $"Your chart for “{Short(pick.Title)}” isn't the one {room.NameOf(room.Host)} has. Get theirs to play this song together? Yours stays as a version you can switch back to.",
                    "GET CHART", "CANCEL sits this song out.", "From the room"),
                () =>
                {
                    if (_room is { } r)
                    {
                        r.Answer(pick.Key, RoomHave.Getting);
                        r.RequestChart(pick.Key);
                        Toast("Getting the host's chart…", "");
                    }
                });
            return;
        }

        room.Answer(pick.Key, RoomHave.Have);
        GoToRoomSong(song);
    }

    /// <summary>
    /// The host's pick isn't on this PC but is one of Explore's free songs: ask once, then download it from Explore (never from
    /// the host's PC) while the room waits. True when that's under way, or Explore's list is still loading.
    /// </summary>
    private bool OfferFromExplore(RoomSong pick)
    {
        if (_room is not { } room)
        {
            return false;
        }

        var listed = _catalog.AllSongs().FirstOrDefault(s => (pick.Catalog.Length > 0 && s.Id == pick.Catalog) || KeyOfCatalog(s) == pick.Key);
        if (listed == null)
        {
            if (pick.Catalog.Length > 0 && _catalog.Status == Catalog.CatalogStatus.Loading)
            {
                _roomGetting = pick; // asked again once the list arrives (TickRoomGetting)
                _roomGettingId = "";
                _roomGettingAsked = false;
                return true;
            }

            return false;
        }

        _roomGetting = pick;
        _roomGettingId = listed.Id;
        _roomGettingSent = -1;
        if (_catalog.DownloadingId == listed.Id || _catalog.IsQueued(listed.Id))
        {
            room.Answer(pick.Key, RoomHave.Getting, 0);
            return true;
        }

        if (_roomGettingAsked)
        {
            return true;
        }

        _roomGettingAsked = true;
        room.Answer(pick.Key, RoomHave.Get);
        var license = listed.License.Name.Length > 0 ? listed.License.Name : listed.License.Id;
        AskFirst(new ConfirmQuestion($"GET “{Short(listed.Title).ToUpperInvariant()}”?",
                $"{room.NameOf(room.Host)} picked a free song from Explore that isn't on this PC: “{listed.Title}” by {listed.Artist}, {Catalog.SongInstall.FormatSize(listed.TotalSize)}, {license}. It downloads from Explore while the room waits.",
                "GET IT", "CANCEL sits this song out.", "From the room"),
            () =>
            {
                if (_room is { } r && _roomGetting?.Key == pick.Key && _catalog.Download(listed))
                {
                    r.Answer(pick.Key, RoomHave.Getting, 0);
                    Toast($"Getting “{Short(listed.Title)}” from Explore", "Part select opens when it's in.");
                }
            },
            () =>
            {
                if (_room is { } r && _roomGetting?.Key == pick.Key)
                {
                    _roomGetting = null;
                    r.Answer(pick.Key, RoomHave.Cant);
                }
            });
        return true;
    }

    /// <summary>The host's pick is a song folder the host can send: ask once, then ask the host for it.</summary>
    private bool OfferFromHost(RoomSong pick)
    {
        if (_room is not { } room)
        {
            return false;
        }

        if (_roomReceiving?.Key == pick.Key || _roomImporting?.Key == pick.Key)
        {
            return true; // on its way already
        }

        room.Answer(pick.Key, RoomHave.Get);
        var host = room.NameOf(room.Host);
        AskFirst(new ConfirmQuestion($"GET “{Short(pick.Title).ToUpperInvariant()}” FROM {host.ToUpperInvariant()}?",
                $"“{pick.Title}” by {pick.Artist} isn't on this PC. {host} can send it from theirs ({Catalog.SongInstall.FormatSize(pick.SendBytes)}); it's kept with your songs. Only share songs you have the rights to share.",
                "GET IT", "CANCEL sits this song out.", "From the room"),
            () =>
            {
                if (_room is { } r && r.Song?.Key == pick.Key)
                {
                    _roomReceiving = pick;
                    _roomReceivingSent = -1;
                    r.RequestSong(pick.Key);
                    r.Answer(pick.Key, RoomHave.Getting, 0);
                    Toast($"Getting “{Short(pick.Title)}” from {host}", "Part select opens when it's in.");
                }
            },
            () =>
            {
                if (_room is { } r && r.Song?.Key == pick.Key)
                {
                    r.Answer(pick.Key, RoomHave.Cant);
                }
            });
        return true;
    }

    /// <summary>The host zips the picked song's folder for a PC that asked, off the main thread.</summary>
    private void PackSongFor(int pc, string key)
    {
        if (SongByKey(key) is not { } song || !HasOwnAudioFiles(song) || CatalogSongFor(key) != null)
        {
            return;
        }

        var source = song.Provenance!.ImportedFrom!;
        GD.Print($"[room] packing {key} for PC {pc}");
        _roomPacking.Add((System.Threading.Tasks.Task.Run(() => SharedSong.Pack(source)), pc, key));
    }

    /// <summary>Per frame: send what's packed, tell the room how much of the host's song has arrived, and import what came.</summary>
    private void TickRoomSharing(RoomClient room)
    {
        for (var i = _roomPacking.Count - 1; i >= 0; i--)
        {
            var (zip, pc, key) = _roomPacking[i];
            if (!zip.IsCompleted)
            {
                continue;
            }

            _roomPacking.RemoveAt(i);
            if (zip.IsFaulted || !room.SendSong(key, pc, zip.Result))
            {
                GD.PrintErr($"[room] couldn't send {key}: {zip.Exception?.GetBaseException().Message ?? "too big"}");
                Toast($"Couldn't send the song to {room.NameOf(pc)}", zip.Exception?.GetBaseException().Message ?? "It's too big to send through a room.");
                continue;
            }

            GD.Print($"[room] sending {key} to PC {pc} ({zip.Result.Length} bytes)");
        }

        if (_roomReceiving is { } receiving)
        {
            if (room.Song?.Key != receiving.Key)
            {
                _roomReceiving = null;
            }
            else
            {
                var pct = (int)(room.ReceivingProgress(receiving.Key) * 100);
                if (pct / 10 != _roomReceivingSent / 10)
                {
                    _roomReceivingSent = pct;
                    room.Answer(receiving.Key, RoomHave.Getting, pct);
                }
            }
        }

        if (_roomUnpack is { IsCompleted: true } unpack && _roomImporting is { } importing)
        {
            _roomUnpack = null;
            if (unpack.IsFaulted)
            {
                _roomImporting = null;
                room.Answer(importing.Key, RoomHave.Cant);
                Toast("Couldn't use the song", unpack.Exception?.GetBaseException().Message ?? "");
            }
            else
            {
                GD.Print($"[room] unpacked {importing.Key} into {unpack.Result}");
                _roomImportScanned = false;
                StartImportScan(manual: false);
            }
        }

        if (_roomImporting is { } waited && _roomUnpack == null)
        {
            if (SongByKey(waited.Key) != null)
            {
                _roomImporting = null;
                if (room.Song?.Key == waited.Key)
                {
                    OnSongPicked(waited); // the usual checks, then part select
                }
            }
            else if (_importTask != null)
            {
                _roomImportScanned = true;
            }
            else if (_roomImportScanned && !_libraryDirty)
            {
                _roomImporting = null;
                room.Answer(waited.Key, RoomHave.Cant);
                Toast($"Got “{Short(waited.Title)}”, but it didn't import", "It's in your songs; Settings → SONGS & MUSIC → SONGS FOLDER → RESCAN tries again.");
            }
        }
    }

    private void TakeHostsSong(string key, byte[] zip)
    {
        if (_room is not { } room || _roomReceiving?.Key != key)
        {
            return;
        }

        var pick = _roomReceiving;
        _roomReceiving = null;
        _roomImporting = pick;
        var dir = ChartLibrary.SharedDir;
        var name = $"{pick.Artist} - {pick.Title}";
        GD.Print($"[room] received {key} ({zip.Length} bytes)");
        _roomUnpack = System.Threading.Tasks.Task.Run(() => SharedSong.Unpack(zip, dir, name));
        room.Answer(key, RoomHave.Getting, 100);
    }

    /// <summary>Per frame while getting the host's pick: tell the room how far it's got, and open part select once it's in.</summary>
    private void TickRoomGetting(RoomClient room)
    {
        if (_roomGetting is not { } pick)
        {
            return;
        }

        if (room.Song?.Key != pick.Key)
        {
            _roomGetting = null;
            return;
        }

        if (_roomGettingId.Length == 0)
        {
            if (_catalog.Status != Catalog.CatalogStatus.Loading)
            {
                _roomGetting = null;
                OnSongPicked(pick); // Explore's list is in: offer it, or say it isn't here
            }

            return;
        }

        if (SongByKey(pick.Key) != null)
        {
            _roomGetting = null;
            _roomGettingAsked = false;
            OnSongPicked(pick); // installed: the usual checks, then part select
            return;
        }

        if (_catalog.DownloadingId == _roomGettingId)
        {
            var pct = (int)(_catalog.Progress * 100);
            if (pct / 10 != _roomGettingSent / 10)
            {
                _roomGettingSent = pct;
                room.Answer(pick.Key, RoomHave.Getting, pct);
            }
        }
        else if (_roomGettingSent >= 0 && !_catalog.IsQueued(_roomGettingId) && !_catalog.Installed.ContainsKey(_roomGettingId))
        {
            _roomGetting = null; // the download failed (its own toast says why)
            room.Answer(pick.Key, RoomHave.Cant);
        }
    }

    /// <summary>A guest's part select for the host's song, from wherever they are between songs.</summary>
    private void GoToRoomSong(SongEntry song)
    {
        _roomReadyKey = song.TrackKey; // this PC can play the room's pick: the room page offers it again after Back
        if (Spectating)
        {
            Toast($"{_room?.NameOf(_room.Host)} picked “{Short(song.Title)}”", "You're watching: you'll see it when the room starts it. PLAY takes a place if one's open.");
            return;
        }

        if (_phase is not (Phase.Room or Phase.Results or Phase.Menu or Phase.Setlist or Phase.Part))
        {
            Toast($"{_room?.NameOf(_room.Host)} picked “{Short(song.Title)}”", "Open PLAY to play it with the room.");
            return;
        }

        EnterPartSelect(song, Phase.Room);
    }

    /// <summary>The host sends its chart's note files to a PC that asked.</summary>
    private void SendChartTo(int pc, string key)
    {
        if (_room is not { } room || SongByKey(key) is not { } song)
        {
            return;
        }

        try
        {
            using var mem = new MemoryStream();
            using (var zip = new ZipArchive(mem, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var name in new[] { ChartImporter.MidiFile, ChartImporter.ChartFile })
                {
                    var path = Path.Combine(song.Path, name);
                    if (File.Exists(path))
                    {
                        zip.CreateEntryFromFile(path, name);
                    }
                }
            }

            room.SendChart(key, pc, mem.ToArray());
            GD.Print($"[room] sent the chart of {key} to PC {pc} ({mem.Length} bytes)");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[room] couldn't send the chart of {key}: {ex.Message}");
        }
    }

    /// <summary>The host's chart arrived: keep this PC's chart as a version, use the host's (kept as a version too), and play.</summary>
    private void TakeHostsChart(string key, byte[] bytes)
    {
        if (_room is not { } room || SongByKey(key) is not { } song || !CanVersion(song))
        {
            return;
        }

        try
        {
            KeepCurrentVersion(song);
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            var names = new[] { ChartImporter.MidiFile, ChartImporter.ChartFile };
            var entries = zip.Entries.Where(e => names.Contains(e.FullName) && e.Length < 4_000_000).ToList();
            if (entries.Count == 0)
            {
                throw new InvalidDataException("no chart in it");
            }

            foreach (var name in names)
            {
                var path = Path.Combine(song.Path, name);
                if (File.Exists(path))
                {
                    File.Delete(path); // the host's note files only, so the fingerprints match
                }
            }

            foreach (var entry in entries)
            {
                entry.ExtractToFile(Path.Combine(song.Path, entry.FullName), overwrite: true);
            }

            ChartVersions.SaveCurrent(song.Path, VersionHow.Room, room.NameOf(room.Host));
            VersionsChanged();
            RefreshLibrary();
            GD.Print($"[room] took the host's chart of {key}");
            if (room.Song?.Key == key && SongByKey(key) is { } fresh)
            {
                room.Answer(key, RoomHave.Have);
                Toast("Got the host's chart", "Your own is kept as a version of the song.");
                GoToRoomSong(fresh);
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[room] couldn't take the chart of {key}: {ex.Message}");
            room.Answer(key, RoomHave.Cant);
            Toast("Couldn't use the host's chart", ex.Message);
        }
    }

    // --- Starting, pausing, resuming ---------------------------------------------------------------------------

    /// <summary>Whether the host can start: everyone on every PC ready, and every PC has the song.</summary>
    private bool RoomCanStart => _room is { IsHost: true } room && _partSong != null && room.Song?.Key == _partSong.TrackKey && room.EveryoneHas
        && _lobby.Occupied.All(s => s.Owner.IsRemote ? s.Ready : _plays[s.Index].Step == 2);

    /// <summary>The host starts the song for everyone: five seconds out, so every PC has paused, sought and can count in.</summary>
    private void StartRoomSong()
    {
        var song = _partSong!;
        _roomStartAt = _room!.StartIn(song.TrackKey, 5000) / 1000;
        _roomPickPlayed = true;
        _room.NewRun();
        _roomPausedAt = -1;
        GD.Print($"[room] starting {song.TrackKey} for {_room.Pcs.Count} PCs");
        _partSong = null;
        StartSong(song);
    }

    private void OnRoomStart(RoomStart start)
    {
        if (WatchRoomStart(start)) // Main.Watch.cs: a watching PC comes along to watch
        {
            return;
        }

        if (_phase != Phase.Part || _partSong?.TrackKey != start.Key)
        {
            _roomMissedKey = start.Key;
            Toast("The room started a song without you", "JOIN THE SONG on the room's page brings you in where it is.");
            return;
        }

        _roomStartAt = start.AtLocalMs / 1000;
        _roomPickPlayed = true; // should this PC become the host
        _room!.NewRun();
        _roomPausedAt = -1;
        var song = _partSong;
        _partSong = null;
        StartSong(song);
    }

    /// <summary>This PC paused (Esc, Start, or the music app paused): everyone pauses at the same spot.</summary>
    private void RoomPaused(double atSec)
    {
        if (_room is not { InRoom: true } room)
        {
            return;
        }

        _roomPausedAt = _roomPausedAt < 0 ? atSec : Math.Min(_roomPausedAt, atSec);
        room.Pause(atSec);
    }

    /// <summary>RESUME in a room: the host counts everyone back in from where the first PC stopped; a guest asks the host to.</summary>
    private void ResumeRoom()
    {
        if (_room is not { } room)
        {
            BeginResume();
            return;
        }

        if (!room.IsHost)
        {
            room.RequestResume();
            Toast("Asked the host to resume", "Everyone counts back in together.");
            return;
        }

        var from = _roomPausedAt >= 0 ? _roomPausedAt : _clock.PositionAt(Now);
        _roomResumeFrom = from;
        _roomResumeAt = room.ResumeIn(from, 4000) / 1000;
        _roomPausedAt = -1;
        BeginResume();
    }

    /// <summary>The count-in lands on the room's moment: the song's start (or resume) falls when everyone's does.</summary>
    private bool RoomCountIn(double now, ref double resumePos)
    {
        var at = _resuming ? _roomResumeAt : _roomStartAt;
        if (at < 0)
        {
            return false;
        }

        if (_resuming && _roomResumeFrom >= 0)
        {
            resumePos = _roomResumeFrom;
        }
        else if (!_resuming && _roomJoinFrom >= 0)
        {
            resumePos = _roomJoinFrom; // coming back into a song under way
        }

        _songStartAt = Math.Max(at, now + 0.05);
        _countStartAt = _songStartAt - 4 * _beatLen;
        _roomStartAt = _roomResumeAt = _roomResumeFrom = _roomJoinFrom = -1;
        return true;
    }

    // --- Coming back after the game closed ---------------------------------------------------------------------

    /// <summary>The room this PC is in, kept on disk (user://room.json) so the next launch can come back after a crash.</summary>
    /// <summary><paramref name="Relay"/>: the relay's address, or for a room on this network (<paramref name="Lan"/>) the host PC's.</summary>
    private sealed record SavedRoom(string Code, string Token, string Relay, long At, bool Lan = false);

    private static string SavedRoomPath => ProjectSettings.GlobalizePath("user://room.json");

    private double _roomSavedAt = -1;
    private bool _rejoinChecked;

    /// <summary>The host's song was already under way when this PC came back, waiting for this PC's clock to settle.</summary>
    private RoomCatchUp? _roomCatchUp;

    /// <summary>The room was paused when this PC came back: it comes in on the host's RESUME.</summary>
    private string? _roomJoinOnResume;

    /// <summary>Where a song joined under way starts (song seconds), or -1: the intro seeks there and the count-in lands on the room's moment.</summary>
    private double _roomJoinFrom = -1;

    private void SaveRoomPlace(RoomClient room)
    {
        try
        {
            var lan = RoomOnLan && _lanJoined != null;
            File.WriteAllText(SavedRoomPath, JsonSerializer.Serialize(new SavedRoom(room.Code, room.RejoinToken, lan ? _lanJoined!.ToString() : RelayUrl,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), lan)));
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[room] couldn't keep the room's place: {ex.Message}");
        }
    }

    private void ForgetRoomPlace()
    {
        _roomSavedAt = -1;
        try
        {
            File.Delete(SavedRoomPath);
        }
        catch (Exception)
        {
            // nothing kept
        }
    }

    /// <summary>On the first main menu: the game closed in a room a moment ago, so offer to go back (the relay keeps the place a few minutes).</summary>
    private void OfferRejoin()
    {
        if (_room != null || !File.Exists(SavedRoomPath))
        {
            return;
        }

        SavedRoom? saved = null;
        try
        {
            saved = JsonSerializer.Deserialize<SavedRoom>(File.ReadAllText(SavedRoomPath));
        }
        catch (Exception)
        {
            // unreadable: nothing to come back to
        }

        ForgetRoomPlace();
        var age = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - (saved?.At ?? 0);
        if (saved is not { Code.Length: 6, Token.Length: > 0 } || age > LoopbackRelay.AwayMs - 15_000
            || (saved.Lan ? !Uri.TryCreate(saved.Relay, UriKind.Absolute, out _) : !RoomsOffered || saved.Relay != RelayUrl))
        {
            return;
        }

        if (saved.Lan)
        {
            GD.Print($"[room] the game closed in {saved.Code} on this network {age / 1000:0} s ago: offering to rejoin");
            AskFirst(new ConfirmQuestion("REJOIN THE ROOM?", "Riffover closed while you were in a room on this network. If its host is still playing, your place is kept for a few minutes: rejoin and you're back in.",
                "REJOIN", "", "Room"), () =>
            {
                EnterRoomScreen();
                RejoinLanRoom(new Uri(saved.Relay), saved.Code, saved.Token);
            });
            return;
        }

        GD.Print($"[room] the game closed in {saved.Code} {age / 1000:0} s ago: offering to rejoin");
        AskFirst(new ConfirmQuestion("REJOIN THE ROOM?", $"Riffover closed while you were in room {RoomClient.Pretty(saved.Code)}. Your place is kept for a few minutes: rejoin and you're back in, mid-song if one's playing.",
            "REJOIN", "", "Room"), () =>
        {
            EnterRoomScreen();
            Connect(saved.Code, saved.Token);
        });
    }

    /// <summary>The host's song is under way: once this PC's clock has settled, come into it at the room's moment.</summary>
    private void TickRoomCatchUp(RoomClient room)
    {
        if (_roomCatchUp is not { } c || room.Clock.Samples < 4)
        {
            return;
        }

        if (c.Key.Length == 0)
        {
            _roomCatchUp = null; // asked to come in, but the song's over
            _roomMissedKey = "";
            Toast("That song just ended", "You're in for the next one.");
            if (_phase == Phase.Part)
            {
                PartBack(P1);
            }

            return;
        }

        _roomMissedKey = "";

        if (SongByKey(c.Key) is not { } song)
        {
            if (_roomGetting == null && _roomReceiving == null && room.HaveOf(room.You) != RoomHave.Getting)
            {
                _roomCatchUp = null; // not on this PC, and not on its way: the next song, then
            }

            return; // still getting it: come in once it's here
        }

        _roomCatchUp = null;
        if (_phase is Phase.Intro or Phase.Playing or Phase.Paused)
        {
            return;
        }

        if (c.PausedAtSec >= 0)
        {
            _roomJoinOnResume = c.Key;
            Toast("The room is paused", "You'll come back into the song when it resumes.");
            return;
        }

        JoinRunInProgress(song, room.Clock.ToLocal(c.ZeroRelayMs));
    }

    /// <summary>Comes into the room's song where it is now: a few seconds out, so the music can be cued and counted in like a resume.</summary>
    private void JoinRunInProgress(SongEntry song, double zeroLocalMs)
    {
        var land = Now + 4.5;
        var from = land - zeroLocalMs / 1000;
        if (song.DurationSec > 0 && from > song.DurationSec - 8)
        {
            Toast("The room's song is nearly over", "You'll play the next one with them.");
            return;
        }

        GD.Print($"[room] coming back into {song.TrackKey} at {from:0.0}s");
        Toast("Back in the room", $"Coming in at {(int)from / 60}:{(int)from % 60:00} of “{Short(song.Title)}”.");
        _roomStartAt = land;
        _roomPickPlayed = true; // should this PC become the host
        _roomJoinFrom = Math.Max(0, from);
        _room?.NewRun();
        _roomPausedAt = -1;
        _partSong = null;
        StartSong(song);
    }

    // --- The lobby: who's here and what the host is up to --------------------------------------------------------

    private string? _guestAvatar;

    /// <summary>The host's MODE row: one band, or head to head. A song already picked is picked again in the new mode.</summary>
    /// <summary>The PC the host's REMOVE A PC row points at (left and right pick another).</summary>
    private int _removePick = -1;

    /// <summary>
    /// One row for taking a PC out of the room, however many there are: left and right pick the PC, and choosing it
    /// asks first. Null when the host is alone.
    /// </summary>
    private MenuEntry? RemoveEntry(RoomClient room)
    {
        var others = room.Pcs.Where(p => p.Id != room.You).ToList();
        if (others.Count == 0)
        {
            return null;
        }

        var at = Math.Max(0, others.FindIndex(p => p.Id == _removePick));
        var pick = others[at];
        _removePick = pick.Id;
        var name = pick.Name.ToUpperInvariant();
        var hint = (others.Count > 1 ? "Left and right pick the PC. " : "")
            + (RoomOnLan ? "Takes this PC out of the room. They can find it again on this network." : "Takes this PC out of the room. They can rejoin with the code; open a new room for a fresh one.");
        return new MenuEntry("remove", new MenuItem("REMOVE A PC", name, hint, Adjustable: others.Count > 1),
            () =>
            {
                var id = pick.Id;
                AskFirst(new ConfirmQuestion($"REMOVE {name}?", "Their PC leaves the room.", "REMOVE", "", "Room"), () => _room?.Remove(id));
            },
            step =>
            {
                _removePick = others[((at + step) % others.Count + others.Count) % others.Count].Id;
            });
    }

    private int _hostPick = -1;

    /// <summary>MAKE HOST: the host hands the room to another signed-in PC that's here (not on this network).</summary>
    private MenuEntry? MakeHostEntry(RoomClient room)
    {
        var others = RoomOnLan ? new List<RoomPc>() : room.Pcs.Where(p => p.Id != room.You && p.SignedIn && !p.Away).ToList();
        if (others.Count == 0)
        {
            return null;
        }

        var at = Math.Max(0, others.FindIndex(p => p.Id == _hostPick));
        var pick = others[at];
        _hostPick = pick.Id;
        var name = pick.Name.ToUpperInvariant();
        return new MenuEntry("host", new MenuItem("MAKE HOST", name,
            (others.Count > 1 ? "Left and right pick the PC. " : "") + "They pick the songs and start them from then on. You stay in the room. Only signed-in players can host.",
            Adjustable: others.Count > 1),
            () =>
            {
                var id = pick.Id;
                AskFirst(new ConfirmQuestion($"MAKE {name} THE HOST?", "They pick the songs and start them from now on. You stay in the room.", "MAKE HOST", "", "Room"),
                    () => _room?.PassHost(id));
            },
            step =>
            {
                _hostPick = others[((at + step) % others.Count + others.Count) % others.Count].Id;
            });
    }

    private MenuEntry RoomModeEntry() => new("mode", new MenuItem("MODE", _settings.RoomVersus ? "HEAD TO HEAD" : "BAND",
        _settings.RoomVersus
            ? "Everyone's score side by side, and a winner at the end. Pick the same part and difficulty to make it a fair fight."
            : "Everyone plays in one band, and the band's result comes at the end.",
        Adjustable: true), ToggleRoomMode, _ => ToggleRoomMode());

    private void ToggleRoomMode()
    {
        _settings.RoomVersus = !_settings.RoomVersus;
        _settings.Save();
        if (_room is { IsHost: true, Song: { } picked } room && SongByKey(picked.Key) is { } song)
        {
            RoomPickSong(song); // the room hears the new mode with the pick
        }

        Toast(_settings.RoomVersus ? "Head to head" : "One band", _settings.RoomVersus ? "A winner at the end of each song." : "Results together at the end of each song.");
    }

    /// <summary>Everyone in the room was ready last time it was looked at (so "Everyone's ready" shows once).</summary>
    private bool _roomAllReady;

    /// <summary>The song the room started without this PC (it was on another page): JOIN THE SONG brings it in.</summary>
    private string _roomMissedKey = "";

    /// <summary>The room's pick this PC has, ready to play (its own copy, or one it got for the room).</summary>
    private string _roomReadyKey = "";

    /// <summary>The name of the room's songlist this guest last heard of, to say when one starts or stops.</summary>
    private string _roomListHeard = "";

    /// <summary>Players' riffover.com pictures for the lobby.</summary>
    private readonly PictureCache _pictures = new();

    /// <summary>This PC's avatar seed: the account when signed in (the same look in every room), else one made up per launch.</summary>
    private string RoomAvatarSeed => _account.SignedIn && _account.Username.Length > 0 ? RoomAvatar.ForAccount(_account.Username) : _guestAvatar ??= RoomAvatar.NewGuest();

    /// <summary>What this PC is up to, for the others' lobby: the screen it's on, and the song it's looking at.</summary>
    private (string What, string Detail) RoomDoingNow()
    {
        string SongLine(SongEntry s) => $"{Short(s.Title)} · {Short(s.Artist)}";
        return _phase switch
        {
            Phase.Room => ("IN THE ROOM", ""),
            Phase.Setlist => ("CHOOSING A SONG", _setIndex >= 0 && _setIndex < _filtered.Count ? SongLine(_filtered[_setIndex]) : ""),
            Phase.Part => ("PICKING PARTS", _partSong != null ? SongLine(_partSong) : ""),
            Phase.Intro or Phase.Playing => ("PLAYING", _room?.Song is { } s ? $"{Short(s.Title)} · {Short(s.Artist)}" : ""),
            Phase.Paused => ("PAUSED", ""),
            Phase.Results => ("ON THE RESULTS", ""),
            Phase.Tour => ("ON TOUR", _tour.Run is { } run ? run.BoostOffers.Count > 0 ? "Picking a boost" : $"Picking a gig, stop {run.Stop + 1} of {Tour.Stops}" : "About to hit the road"),
            Phase.Settings => ("IN SETTINGS", ""),
            Phase.Explore => ("BROWSING EXPLORE", ""),
            Phase.Studio => ("IN STUDIO", ""),
            _ => ("IN THE MENUS", ""),
        };
    }

    /// <summary>The lobby beside the room's menu: the host's doings up top, then up to four places (open ones show the code).</summary>
    private RoomLobby? BuildRoomLobby()
    {
        if (_room == null)
        {
            return BuildBandLobby(); // Main.Band.cs: this PC's band
        }

        if (_room is not { InRoom: true } room)
        {
            return null;
        }

        var seats = RosterPlaces(room, out var watching); // Main.Watch.cs: the players with places, and who's watching

        while (seats.Count < Lobby.MaxSeats)
        {
            seats.Add(new RoomPlace("OPEN", "", "", RoomOnLan ? "PCS ON THIS NETWORK JOIN FROM PLAY ONLINE" : $"FRIENDS JOIN WITH {RoomClient.Pretty(room.Code)}", false, true, false));
            if (seats.Count == Lobby.MaxSeats && !_lobby.Watching && seats[^1].Open && JoinLine() is var join && join.StartsWith("PRESS", System.StringComparison.Ordinal))
            {
                seats[^1] = seats[^1] with { Line = $"{join} ON THIS PC" }; // the last open place: how a player here joins
            }
        }

        var host = room.NameOf(room.Host).ToUpperInvariant();
        var hostDoing = room.DoingOf(room.Host);
        string head, detail;
        if (room.IsHost)
        {
            head = room.Song is { } picked ? $"YOU PICKED {Short(picked.Title).ToUpperInvariant()}" : "YOU'RE THE HOST";
            detail = room.Song != null ? "Part select opens for everyone who has it." : "Pick a song: everyone plays it together.";
        }
        else if (room.Pcs.FirstOrDefault(p => p.Id == room.Host)?.Away == true)
        {
            head = $"{host} DROPPED OUT";
            detail = NextHost(room) is { Away: false } heir
                ? $"If they're not back in half a minute, {(heir.Id == room.You ? "you host" : $"{heir.Name} hosts")}."
                : "Their place is kept a few minutes while they come back.";
        }
        else if (hostDoing.What.Length > 0)
        {
            head = $"{host} IS {hostDoing.What}";
            detail = hostDoing.Detail.Length == 0 ? "" : hostDoing.What == "CHOOSING A SONG" ? $"Looking at {hostDoing.Detail}" : hostDoing.Detail;
        }
        else
        {
            head = $"WAITING FOR {host}";
            detail = "The host picks the songs.";
        }

        return new RoomLobby(head, detail, seats.Take(Lobby.MaxSeats).ToList(),
            room.IsHost ? "Everyone plays the song you pick, on their own PC. Friends who don't have it can get it while the room waits."
                : "Each PC plays the song from its own copy and judges its own players, so the network never touches your timing.", watching, LanHostAloneHint(room) ?? "");
    }

    // --- The room screen ---------------------------------------------------------------------------------------

    private List<MenuEntry> RoomMenu()
    {
        var list = new List<MenuEntry>();
        if (_room == null && !_onlinePage)
        {
            BandEntries(list); // Main.Band.cs: PICK A SONG for this PC's band, and its guests
            if (RoomsOffered)
            {
                list.Add(new MenuEntry("online", new MenuItem("PLAY ONLINE",
                    Hint: "Take the band into a room with friends on their own PCs: open one and give them the code, join theirs, or play with PCs on this network."),
                    () => EnterRoomScreen(online: true)));
            }

            list.Add(new MenuEntry("back", new MenuItem("BACK"), RoomBack));
            return list;
        }

        if (_room == null)
        {
            list.Add(new MenuEntry("open", new MenuItem("OPEN A ROOM", Badge: _account.SignedIn ? "" : "SIGN IN",
                Hint: _account.SignedIn
                    ? "Get a code to give friends: four play a song together, and up to eight PCs can hang out, watch and swap in."
                    : "Opening a room takes a riffover.com account (friends can join yours without one). Choose this to sign in."), OpenRoom));
            if (_account.SignedIn)
            {
                list.Add(RoomPrivacyEntry());
            }

            list.Add(new MenuEntry("join", new MenuItem("JOIN A ROOM", Hint: "Type the code a friend gave you. No account needed."), AskRoomCode));
            LanRoomEntries(list); // Main.Lan.cs: rooms on this network
            if (_account.SignedIn)
            {
                var rooms = _people.Count(p => p.Friend && p.Room != null);
                list.Add(new MenuEntry("friends", new MenuItem("JOIN A FRIEND", rooms > 0 ? $"{rooms} ROOM{(rooms == 1 ? "" : "S")}" : "",
                    "Your friends, who's online, and the rooms they're in: Enter on one to join."), () => EnterFriends(Phase.Room)));
            }

            list.Add(new MenuEntry("back", new MenuItem("BACK"), RoomBack));
            return list;
        }

        var room = _room;
        if (_roomListPick && room is { InRoom: true, IsHost: true })
        {
            return RoomListPickMenu(); // Main.RoomSetlist.cs: the host's songlists
        }

        if (!room.InRoom)
        {
            list.Add(new MenuEntry("cancel", new MenuItem("CANCEL", Hint: $"{(_roomStatus.Length > 0 ? _roomStatus : "Connecting…")} {(_roomOnLan ? "On this network." : $"Riffover's room service: {RelayUrl}")}"), () => LeaveRoom(quiet: true)));
            return list;
        }

        if (Spectating)
        {
            WatcherRoomEntries(room, list); // Main.Watch.cs: START (a watching host), WATCH THE SONG, PLAY
        }
        else if (!room.IsHost && _roomMissedKey.Length > 0 && SongByKey(_roomMissedKey) is { } missed)
        {
            // The room's song started without this PC: choose a part, then come in where the song is now.
            list.Add(new MenuEntry("joinsong", new MenuItem($"JOIN THE SONG", Short(missed.Title).ToUpperInvariant(),
                "The room is playing. Choose your part and you come in where the song is now."),
                () => EnterPartSelect(missed, Phase.Room)));
        }
        else if (room.Song is { } picked && SongByKey(picked.Key) is { } pickedSong && (room.IsHost || _roomReadyKey == picked.Key))
        {
            // Back to part select for the song that's picked: everyone chooses a part there, sees the others', and the host starts it.
            list.Add(new MenuEntry("parts", new MenuItem($"PLAY “{Short(picked.Title).ToUpperInvariant()}”", "CHOOSE PART",
                room.IsHost ? "Choose your part and see everyone's. Once everyone's ready, you start the song." : "Choose your part and see everyone's. The host starts the song once everyone's ready."),
                () => EnterPartSelect(pickedSong, Phase.Room)));
        }

        if (room.IsHost)
        {
            list.Add(new MenuEntry("pick", new MenuItem(room.Song != null ? "PICK ANOTHER SONG" : "PICK A SONG", Hint: "Your setlist: everyone plays the song you pick. Songs they don't have can't be played together."),
                () => { EnterSetlist(); }));
        }

        if (room.IsHost && !Spectating)
        {
            list.Add(TourEntry()); // Main.Tour.cs: the host's tour, with everyone on stage
        }

        RoomSetlistEntries(room, list); // Main.RoomSetlist.cs: PLAY A SONGLIST, or where the room is in one

        if (!Spectating && room.Pcs.Count > 1)
        {
            list.Add(new MenuEntry("watch", new MenuItem("WATCH INSTEAD", Hint: "Give your place to someone else and watch the room's songs. PLAY takes a place again when one's open."),
                () => WatchInRoom(full: false)));
        }

        if (_account.SignedIn && !RoomOnLan && room.Pcs.Count < LoopbackRelay.MaxPcs)
        {
            list.Add(new MenuEntry("invite", new MenuItem("INVITE A FRIEND", Hint: "Your friends: choose one and INVITE TO MY ROOM. It shows in their game."),
                () => EnterFriends(Phase.Room)));
        }

        if (SteamInviteEntry(room) is { } steamInvite)
        {
            list.Add(steamInvite); // Main.Steam.cs
        }

        if (!RoomOnLan)
        {
            list.Add(new MenuEntry("copy", new MenuItem("COPY CODE", RoomClient.Pretty(room.Code), "Copies the room's code to give friends."),
                () => { DisplayServer.ClipboardSet(RoomClient.Pretty(room.Code)); Toast("Copied the room code", RoomClient.Pretty(room.Code)); }));
            list.Add(new MenuEntry("copylink", new MenuItem("COPY INVITE LINK", Hint: "Copies a link to this room: paste it in any chat. It opens the game here, or shows a friend where to get it."),
                () => { DisplayServer.ClipboardSet($"{SiteBase}/room/{RoomClient.Pretty(room.Code)}"); Toast("Copied the invite link", "Paste it to a friend. Anyone with the link can join."); }));
        }

        if (room.IsHost)
        {
            list.Add(RoomModeEntry());
            if (!RoomOnLan)
            {
                list.Add(RoomPrivacyEntry());
            }

            if (MakeHostEntry(room) is { } makeHost)
            {
                list.Add(makeHost);
            }

            if (RemoveEntry(room) is { } remove)
            {
                list.Add(remove);
            }
        }

        var heir = room.IsHost ? NextHost(room) : null;
        list.Add(new MenuEntry("leave", new MenuItem("LEAVE ROOM", Hint: !room.IsHost ? "Back to playing on your own."
                : heir != null ? $"The room stays open, and {heir.Name} becomes the host." : "Closes the room for everyone."),
            () =>
            {
                if (_room is { IsHost: true, Pcs.Count: > 1 } && NextHost(_room) is { } next)
                {
                    AskFirst(new ConfirmQuestion("LEAVE THE ROOM?", $"The room stays open for everyone else, and {next.Name} becomes the host.", "LEAVE", "", "Room"), () => LeaveRoom());
                }
                else if (_room is { IsHost: true, Pcs.Count: > 1 })
                {
                    AskFirst(new ConfirmQuestion("CLOSE THE ROOM?", RoomOnLan
                        ? "You're the host, and the room runs on this PC: leaving closes it for everyone in it."
                        : "You're the host, and nobody else here is signed in to take over: leaving closes the room for everyone in it.", "LEAVE", "", "Room"), () => LeaveRoom());
                }
                else
                {
                    LeaveRoom();
                }
            }));
        return list;
    }

    /// <summary>A remote player's PC, as part select shows it while that PC gets the song or can't play it.</summary>
    private string RoomNoteFor(string peerId)
    {
        if (_room is not { } room || !RoomSeating.TryParse(peerId, out var pc, out _))
        {
            return "";
        }

        return room.HaveOf(pc) switch
        {
            RoomHave.Getting => room.ProgressOf(pc) is >= 0 and var pct ? $"GETTING THE SONG · {pct}%" : "GETTING THE SONG",
            RoomHave.Get => "DECIDING WHETHER TO GET IT",
            RoomHave.Different => "THEIR CHART IS DIFFERENT",
            RoomHave.Cant => "DOESN'T HAVE THIS SONG",
            _ => "",
        };
    }

    /// <summary>The room's card on the right: who's in it and what's happening.</summary>
    private StudioCard RoomCard()
    {
        if (_room is not { InRoom: true } room)
        {
            return new StudioCard("PLAY ONLINE", "WITH FRIENDS", "Four players at a time, up to eight PCs",
                _room != null ? "CONNECTING" : "NOT IN A ROOM", false,
                "Each PC plays the song from its own copy and judges its own players, so the network never touches your timing. Pausing pauses everyone.");
        }

        var names = string.Join(" · ", room.Pcs.Select(p => p.Id == room.Host ? $"{p.Name} (host)" : p.Name));
        var status = room.Song is { } song && _phase == Phase.Room ? $"PICKED: {Short(song.Title).ToUpperInvariant()}"
            : room.IsHost ? "PICK A SONG" : $"WAITING FOR {room.NameOf(room.Host).ToUpperInvariant()}";
        return new StudioCard(RoomOnLan ? "ON THIS NETWORK" : "ROOM CODE", RoomOnLan ? room.NameOf(room.Host).ToUpperInvariant() : RoomClient.Pretty(room.Code), names, status, true,
            $"{room.Pcs.Count} PC{(room.Pcs.Count == 1 ? "" : "s")} in the room. Friends join from PLAY ONLINE → JOIN A ROOM with the code.");
    }

    /// <summary>JOIN A ROOM: the code, asked for in a dialog.</summary>
    private void AskRoomCode() =>
        AskText(ConfirmQuestion.Typing("JOIN A ROOM", "Type the code the host gave you, like K7Q-2MX. No account needed.", "JOIN", "K7Q-2MX", 7,
                c => char.IsLetterOrDigit(c) || c == '-' ? char.ToUpperInvariant(c) : null, "Play online"),
            code => Task.FromResult(new string(code.Where(char.IsLetterOrDigit).ToArray()).Length == 6 ? null : "A room code has six letters and numbers, like K7Q-2MX."),
            JoinRoom);

    private void RoomBack()
    {
        if (_roomListPick)
        {
            CloseRoomListPick();
            return;
        }

        _crowd.MenuBack();
        if (_room == null && _onlinePage)
        {
            // PLAY ONLINE's page is a row on PLAY's: back to the band.
            EnterRoomScreen(online: false);
            _menuSel[Phase.Room] = "online";
            return;
        }

        _phase = Phase.Menu;
        _menuSel[Phase.Menu] = "setlist";
    }

    // --- Pause and results in a room ---------------------------------------------------------------------------

    private List<MenuEntry> RoomPauseMenu() => new()
    {
        new("resume", new MenuItem("RESUME", "", _room is { IsHost: true } ? "Counts everyone back in together." : "Asks the host to count everyone back in."), ResumeRoom),
        new("leave", new MenuItem("LEAVE THE SONG", "", _onTour ? "Off the stage, and a missed goal: one chance gone. The others play on."
            : "Off the stage (no score) and back to the room. The others play on."), () =>
        {
            // The others are paused with this PC: count them back in without it.
            if (_room is { InRoom: true } room)
            {
                if (room.IsHost)
                {
                    room.ResumeIn(_roomPausedAt >= 0 ? _roomPausedAt : _clock.PositionAt(Now), 4000);
                }
                else
                {
                    room.RequestResume();
                }
            }

            _roomPausedAt = -1;
            LogJudge();
            FinishReplay("quit", SongTimeAt(Now));
            TourSongEnded(finished: false); // the host's gig (Main.Tour.cs)
            var left = _tourOutcome;
            EnterMenu("", "");
            EnterRoomScreen();
            if (left != null)
            {
                Toast("You left the gig", ChancesLine(left));
                _menuSel[Phase.Room] = "tour";
            }
        }),
    };

    private List<MenuEntry> RoomResultsMenu()
    {
        var list = new List<MenuEntry>();
        if (_room is { } inRoom)
        {
            RoomTourResultsEntries(list); // Main.RoomTour.cs: on with the tour
            RoomSetlistResultsEntries(inRoom, list); // Main.RoomSetlist.cs: the list's next song
        }

        if (_room is { IsHost: true, Setlist: null } && _tourOutcome == null && _tourSettleAt <= 0 && SongByKey(_songKey) is { } played)
        {
            list.Add(new MenuEntry("again", new MenuItem("PLAY AGAIN", Hint: "The same song for the whole room: part select opens on every PC."),
                () => EnterPartSelect(played, Phase.Room)));
            list.Add(new MenuEntry("pick", new MenuItem("NEXT SONG", Hint: "Pick the room's next song from your setlist."), () =>
            {
                EnterMenu("", "");
                EnterSetlist();
            }));
        }

        if (TimingEntry() is { } timing)
        {
            list.Add(timing); // Main.Timing.cs
        }

        list.AddRange(RatingEntries());
        list.Add(new MenuEntry("room", new MenuItem("BACK TO THE ROOM", Hint: _room is { IsHost: true } ? "The room's page: its code and who's in it." : "Wait there for the host's next song."), () =>
        {
            EnterMenu("", "");
            EnterRoomScreen();
        }));
        return list;
    }
}
