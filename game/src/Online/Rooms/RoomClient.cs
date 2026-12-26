using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Online.Rooms;

/// <summary>A PC in the room, as the relay names it.</summary>
public sealed record RoomPc(int Id, string Name, bool SignedIn, bool Away = false);

/// <summary>One seat a PC's player holds: that PC's own seat number (its player 1 is 0), the part, and whether they're ready.</summary>
public sealed record RoomSeat(int Seat, Part Part, bool Ready, string Name, int Line = 0);

/// <summary>The host's song pick, with the fingerprint of the host's chart for it (<c>ChartVersions.CurrentHash</c>).</summary>
/// <param name="Catalog">The song's id in Explore's free songs when the host's copy came from there, so a PC without it downloads it from Explore.</param>
/// <param name="SendBytes">When the host's copy is a song folder with its own audio (not a chart for the music app), about how big it is: a PC without it can ask the host to send it. 0 otherwise.</param>
/// <summary>
/// What a PC is up to, for the others' room screen: <paramref name="What"/> ("CHOOSING A SONG"), a detail (the song it's
/// looking at), the seed its players' avatars are drawn from (<see cref="RoomAvatar"/>), the id of its signed-in player's
/// picture on riffover.com (<paramref name="Picture"/>, 32 hex digits, or ""), and, from the host, whether friends may join
/// from their FRIENDS list (<paramref name="Friends"/>; false: only with the code).
/// </summary>
public sealed record RoomDoing(string What, string Detail, string Avatar, string Picture = "", bool Friends = false)
{
    public static readonly RoomDoing None = new("", "", "");

    /// <summary>A picture id as riffover.com makes them (/avatars/&lt;id&gt;/&lt;size&gt;), or "" for anything else.</summary>
    public static string PictureId(string? id) =>
        id is { Length: 32 } && id.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') ? id : "";
}

/// <param name="Versus">Head to head: everyone's score side by side and a winner at the end, instead of one band's result.</param>
public sealed record RoomSong(string Key, string Title, string Artist, string Chart, string Catalog = "", long SendBytes = 0, bool Versus = false);

/// <summary>One song of a songlist the room plays through.</summary>
public sealed record RoomSetlistSong(string Key, string Title, string Artist);

/// <summary>
/// A songlist the host plays with the room, song after song: its songs in order and the one the room is on. Every PC
/// keeps it, so a new host carries on with it.
/// </summary>
public sealed record RoomSetlist(string Name, IReadOnlyList<RoomSetlistSong> Songs, int At)
{
    /// <summary>The most songs a list sends (a message is at most 64 kB).</summary>
    public const int MaxSongs = 200;

    public RoomSetlistSong? Current => At >= 0 && At < Songs.Count ? Songs[At] : null;

    /// <summary>The song after the current one, or null on the last.</summary>
    public RoomSetlistSong? Next => At + 1 >= 0 && At + 1 < Songs.Count ? Songs[At + 1] : null;
}

/// <summary>A PC's answer to the song pick (docs/online-multiplayer.md, "Agreeing on the song").</summary>
public enum RoomHave
{
    Unknown,
    Have,
    Get,
    Different,
    Cant,
    Getting,
}

public abstract record RoomEvent;

/// <summary>In the room (or the PCs in it changed): <see cref="RoomClient.Pcs"/>, <see cref="RoomClient.Host"/>.</summary>
public sealed record RoomChanged : RoomEvent;

/// <summary>A PC's seats changed: <see cref="RoomClient.SeatsOf"/>.</summary>
public sealed record RoomSeatsChanged(int Pc) : RoomEvent;

/// <summary>The host changed who plays: <see cref="RoomClient.Roster"/>.</summary>
public sealed record RoomRosterChanged : RoomEvent;

public sealed record RoomSongPicked(RoomSong Song) : RoomEvent;

/// <summary>The host took back its pick (a new host that can't play the last one): no song is picked.</summary>
public sealed record RoomSongCleared : RoomEvent;

/// <summary>The host started, moved along or stopped a songlist (<see cref="RoomClient.Setlist"/>).</summary>
public sealed record RoomSetlistChanged : RoomEvent;

/// <summary>The host's tour took the room to a gig, or it's been played (<see cref="RoomClient.Tour"/>).</summary>
public sealed record RoomTourChanged(RoomTour? Tour) : RoomEvent;

/// <summary>
/// The room passed to another PC (<see cref="RoomClient.Host"/>): the host left, was away too long, or passed it on.
/// <paramref name="From"/> is the old host, who may still be in the room, and <paramref name="FromName"/> their name (also
/// when they've left). Comes after the <see cref="RoomChanged"/>.
/// </summary>
public sealed record RoomHostChanged(int From, string FromName) : RoomEvent;

public sealed record RoomHaveChanged(int Pc, string Key, RoomHave Answer) : RoomEvent;

/// <summary>A PC said yes to the host's chart (only the host hears it).</summary>
public sealed record RoomChartRequested(int Pc, string Key) : RoomEvent;

/// <summary>The host's chart arrived whole (a zip of song.ini and notes.mid).</summary>
public sealed record RoomChartReceived(string Key, byte[] Zip) : RoomEvent;

/// <summary>A PC asked the host to send it the picked song's folder (only the host hears it).</summary>
public sealed record RoomSongRequested(int Pc, string Key) : RoomEvent;

/// <summary>The host's song folder arrived whole, zipped.</summary>
public sealed record RoomSongReceived(string Key, byte[] Zip) : RoomEvent;

/// <summary>Start the song: its time 0 falls at this local time (ms, the clock the client was given).</summary>
public sealed record RoomStart(string Key, double AtLocalMs) : RoomEvent;

public sealed record RoomPaused(int Pc, double AtSec) : RoomEvent;

/// <summary>Play on from song time <see cref="FromSec"/>, counted in so it starts at this local time.</summary>
public sealed record RoomResumed(double FromSec, double AtLocalMs) : RoomEvent;

/// <summary>A guest pressed RESUME (only the host hears it, and resumes everyone).</summary>
public sealed record RoomResumeRequested(int Pc) : RoomEvent;

/// <summary>Out of the room: the relay's reason (host-left, removed, full, not-found…) or a lost connection.</summary>
public sealed record RoomClosed(string Code, string Message) : RoomEvent;

/// <summary>
/// The host's song is already under way (this PC came back after its game closed, or joined late): song time 0 fell, or
/// falls, at <paramref name="ZeroRelayMs"/> on the relay's clock (convert with <see cref="RoomClient.Clock"/> once it's
/// synced: a PC that just came back hasn't). <paramref name="PausedAtSec"/> is where the room is paused, or -1.
/// </summary>
public sealed record RoomCatchUp(string Key, double ZeroRelayMs, double PausedAtSec) : RoomEvent;

/// <summary>
/// This PC in an online room: it speaks the wire format (docs/online-multiplayer.md) over an
/// <see cref="IRoomTransport"/>, keeps the room's state (the PCs, everyone's seats, the song pick and the
/// answers, the shared clock), and turns what arrives into <see cref="RoomEvent"/>s for the game. It's
/// also the game's <see cref="ISeatFeed"/>: local seats' snapshots go out as <c>snap</c> messages at
/// <see cref="SnapHz"/>, with only the note marks that changed, and remote seats' snapshots are rebuilt
/// from them. Nothing here waits: the game calls <see cref="Poll"/> once a frame. No Godot: unit tested
/// against a <see cref="LoopbackRelay"/>.
/// </summary>
public sealed class RoomClient : ISeatFeed, IDisposable
{
    public const double SnapHz = 30;

    /// <summary>Snapshots a second from one PC, all its seats together, kept under the relay's 120 messages a second.</summary>
    public const double SnapBudget = 90;

    /// <summary>Pings while the clock settles, then a slower beat that keeps it fresh.</summary>
    private const double FastPingMs = 150, SlowPingMs = 2000;

    /// <summary>How big a piece of a chart one message carries (base64 text), under the relay's 64 kB.</summary>
    public const int ChartPiece = 48 * 1024;

    /// <summary>Song folders go out at this many pieces a second (of <see cref="ChartPiece"/>), well under the relay's rate limit with snaps alongside: about 2 MB/s.</summary>
    public const double FilePiecesPerSecond = 50;

    /// <summary>The biggest song folder sent or taken: 6,000 pieces, about 215 MB zipped.</summary>
    public const int MaxFilePieces = 6000;

    private readonly IRoomTransport _transport;
    private readonly Func<double> _nowMs;
    private readonly string _name;
    private readonly string? _token;
    private readonly string _build;
    private readonly string? _joinCode;
    private readonly string? _rejoin;

    /// <summary>The other PCs that are away (their game closed or lost its connection; the relay keeps their place a while).</summary>
    private HashSet<int> _awayPcs = new();

    private readonly Dictionary<int, RoomDoing> _doing = new();
    private RoomDoing _doingOut = RoomDoing.None;
    private RoomDoing? _doingSent;
    private double _nextDoing;

    /// <summary>
    /// The song under way, for a PC that comes back: song time 0 on the relay's clock, and where it's paused (or -1). Every PC
    /// keeps it, so one that becomes the host mid-song can still send it.
    /// </summary>
    private (string Key, double ZeroRelayMs, double PausedAtSec)? _run;
    private readonly Queue<RoomEvent> _events = new();
    private readonly Dictionary<int, List<RoomSeat>> _seats = new();

    /// <summary>This PC's <c>seat</c> messages, numbered (the last one sent), and for the host, the newest it read from each PC.</summary>
    private long _seatSeq = -1;
    private readonly Dictionary<int, long> _seatSeen = new();

    /// <summary>The host's claims, oldest first: who asked for a place first gets it.</summary>
    private readonly List<RosterPlace> _claimOrder = new();

    /// <summary>This PC just became the host: it tells the room who plays even if nothing changed.</summary>
    private bool _sendRoster;

    /// <summary>The other PCs this one has seen join (a new one is sent what it missed).</summary>
    private readonly HashSet<int> _known = new();
    private readonly Dictionary<int, RoomHave> _have = new();
    private readonly Dictionary<int, int> _progress = new();
    private readonly Queue<OutgoingFile> _filesOut = new();
    private double _fileTokens, _fileTokensAt;
    private string _fileInKey = "";
    private string?[] _fileIn = Array.Empty<string?>();
    private int _fileInCount;

    private sealed class OutgoingFile
    {
        public required string Key;
        public required int To;
        public required string Data;
        public required int Of;
        public int Next;
    }
    private readonly Dictionary<double, double> _pings = new();
    private readonly Dictionary<(int Pc, int Seat), RemoteSeat> _remote = new();
    private Dictionary<int, (int Pc, int Seat)> _lobbyMap = new();
    private readonly Dictionary<int, SeatSnapshot> _pendingSnap = new();
    private readonly Dictionary<int, NoteMark[]> _sentMarks = new();
    private readonly Dictionary<string, string?[]> _chartPieces = new();
    private bool _helloSent;
    private bool _closed;
    private double _nextPing;
    private double _nextSnap;

    /// <param name="rejoin">The secret this PC was given in the room it's coming back to (<see cref="RejoinToken"/>), so it gets its place back.</param>
    public RoomClient(IRoomTransport transport, Func<double> nowMs, string name, string? token, string build, string? joinCode, string? rejoin = null)
    {
        _rejoin = rejoin;
        _transport = transport;
        _nowMs = nowMs;
        _name = name;
        _token = token;
        _build = build;
        _joinCode = joinCode;
    }

    public RelayClock Clock { get; } = new();

    /// <summary>The room code once in a room ("K7Q2MX"); show it with <see cref="Pretty"/>.</summary>
    public string Code { get; private set; } = "";

    /// <summary>This PC's id in the room (0 until the relay has answered).</summary>
    public int You { get; private set; }

    public int Host { get; private set; }

    /// <summary>This PC's secret for coming back to the room with the same place in it (after its game closed), or "".</summary>
    public string RejoinToken { get; private set; } = "";

    public bool IsHost => You != 0 && You == Host;

    public bool InRoom => You != 0 && !_closed;

    public bool Closed => _closed;

    public IReadOnlyList<RoomPc> Pcs { get; private set; } = Array.Empty<RoomPc>();

    /// <summary>The song the host picked, if any.</summary>
    public RoomSong? Song { get; private set; }

    /// <summary>"K7Q2MX" as "K7Q-2MX".</summary>
    public static string Pretty(string code) => code.Length == 6 ? $"{code[..3]}-{code[3..]}" : code;

    public string NameOf(int pc) => Pcs.FirstOrDefault(p => p.Id == pc)?.Name ?? $"Player {pc}";

    /// <summary>A PC's seats as it last announced them.</summary>
    public IReadOnlyList<RoomSeat> SeatsOf(int pc) => _seats.TryGetValue(pc, out var s) ? s : Array.Empty<RoomSeat>();

    /// <summary>Who plays: the players the host gave the room's four places. Everyone else in the room watches.</summary>
    public RoomRoster Roster { get; private set; } = RoomRoster.Empty;

    /// <summary>Whether a PC's seat has one of the room's places.</summary>
    public bool IsPlaying(int pc, int seat) => Roster.Has(pc, seat);

    /// <summary>
    /// The host had read this PC's latest seats when it last said who plays, so a seat of this PC's that isn't in
    /// <see cref="Roster"/> was turned down (the places were taken first), not just not looked at yet.
    /// </summary>
    public bool MySeatsSettled => _seatSeq >= 0 && Roster.SeenOf(You) >= _seatSeq;

    /// <summary>
    /// This PC's seats the host turned down: claimed in this PC's last <c>seat</c> message, read by the host, and not in
    /// <see cref="Roster"/>. A player who joined since that message isn't here: they haven't been asked for yet.
    /// </summary>
    public IReadOnlyList<int> TurnedDown => MySeatsSettled
        ? SeatsOf(You).Where(s => !IsPlaying(You, s.Seat)).Select(s => s.Seat).ToList()
        : Array.Empty<int>();

    /// <summary>Every other PC's answer to the current song pick.</summary>
    public RoomHave HaveOf(int pc) => _have.GetValueOrDefault(pc);

    /// <summary>How far a PC that's getting the song has got (0–100), or -1.</summary>
    public int ProgressOf(int pc) => HaveOf(pc) == RoomHave.Getting ? _progress.GetValueOrDefault(pc, -1) : -1;

    /// <summary>Whether every other PC with a player in the song can play the current pick (answered "have"). PCs that watch don't hold it up.</summary>
    public bool EveryoneHas => Pcs.Where(p => p.Id != You && Roster.Plays(p.Id)).All(p => HaveOf(p.Id) == RoomHave.Have);

    public bool TryEvent(out RoomEvent e) => _events.TryDequeue(out e!);

    /// <summary>What a PC is up to (this PC's own as last set), or <see cref="RoomDoing.None"/> before it's said.</summary>
    public RoomDoing DoingOf(int pc) => pc == You ? _doingOut : _doing.GetValueOrDefault(pc, RoomDoing.None);

    /// <summary>
    /// What this PC is up to, for the other PCs' room screens. Call as often as you like: it goes out when it changes, at
    /// most four times a second (the latest wins).
    /// </summary>
    public void SetDoing(string what, string detail, string avatar, string picture = "", bool friends = false) =>
        _doingOut = new RoomDoing(what, detail, avatar, RoomDoing.PictureId(picture), friends);

    /// <summary>Once a frame: say hello, read what arrived, ping the clock, send the latest snapshots.</summary>
    public void Poll()
    {
        if (_closed)
        {
            return;
        }

        var now = _nowMs();
        if (!_helloSent && _transport.State == RoomTransportState.Open)
        {
            _helloSent = true;
            Send(new JsonObject { ["type"] = "hello", ["name"] = _name, ["token"] = _token, ["build"] = _build, ["room"] = _joinCode, ["rejoin"] = _rejoin });
        }

        while (_transport.TryReceive(out var text))
        {
            Handle(text, now);
        }

        if (_closed)
        {
            return;
        }

        if (_transport.State == RoomTransportState.Closed)
        {
            Close("lost", _transport.CloseReason ?? "Lost the connection to the room.");
            return;
        }

        if (You != 0 && now >= _nextPing)
        {
            _nextPing = now + (Clock.Samples < RelayClock.Keep ? FastPingMs : SlowPingMs);
            _pings[now] = now;
            Send(new JsonObject { ["type"] = "ping", ["t"] = now });
        }

        SendFilePieces(now);
        if (You != 0 && _doingOut != RoomDoing.None && _doingOut != _doingSent && now >= _nextDoing)
        {
            _doingSent = _doingOut;
            _nextDoing = now + 250;
            Send(new JsonObject
            {
                ["type"] = "doing", ["what"] = _doingOut.What, ["detail"] = _doingOut.Detail, ["avatar"] = _doingOut.Avatar,
                ["picture"] = _doingOut.Picture, ["friends"] = _doingOut.Friends,
            });
        }

        if (You != 0 && now >= _nextSnap - 1 && _pendingSnap.Count > 0) // a millisecond early is on time: frames don't land exactly
        {
            var interval = 1000 / Math.Min(SnapHz, SnapBudget / _pendingSnap.Count);
            _nextSnap = _nextSnap + interval < now ? now + interval : _nextSnap + interval; // on the beat, unless it fell behind
            foreach (var snap in _pendingSnap.Values)
            {
                SendSnap(snap);
            }

            _pendingSnap.Clear();
        }
    }

    // ---- Sending -------------------------------------------------------------------------------------------

    /// <summary>This PC's seats, all of them (send whenever one changes).</summary>
    public void SendSeats(IEnumerable<RoomSeat> seats)
    {
        var list = seats.ToList();
        _seats[You] = list;
        _seatSeq++;
        _seatSeen[You] = _seatSeq;
        Send(new JsonObject
        {
            ["type"] = "seat",
            ["seq"] = _seatSeq,
            ["seats"] = new JsonArray(list.Select(s => (JsonNode)new JsonObject
            {
                ["seat"] = s.Seat, ["part"] = PartName(s.Part.Instrument), ["difficulty"] = DifficultyName(s.Part.Difficulty), ["ready"] = s.Ready,
                ["name"] = s.Name, ["line"] = s.Line,
            }).ToArray()),
        });
        Regrant();
    }

    /// <summary>
    /// The host works out who plays from everyone's claims (<see cref="RoomRoster.Grant"/>) and tells the room when
    /// that, or which claims it has read, changed. Other PCs keep the host's word.
    /// </summary>
    private void Regrant()
    {
        if (!IsHost)
        {
            return;
        }

        var here = Pcs.Select(p => p.Id).Append(You).ToHashSet();
        foreach (var gone in _seatSeen.Keys.Where(pc => !here.Contains(pc)).ToList())
        {
            _seatSeen.Remove(gone);
        }

        var claimed = _seats.Where(kv => here.Contains(kv.Key)).SelectMany(kv => kv.Value.Select(s => new RosterPlace(kv.Key, s.Seat))).ToHashSet();
        _claimOrder.RemoveAll(c => !claimed.Contains(c));
        foreach (var c in claimed.OrderBy(c => c.Pc).ThenBy(c => c.Seat).Where(c => !_claimOrder.Contains(c)))
        {
            _claimOrder.Add(c);
        }

        var next = RoomRoster.Grant(Roster, claimed, _claimOrder, _seatSeen);
        if (next.SameAs(Roster) && !_sendRoster)
        {
            return;
        }

        _sendRoster = false;
        Roster = next;
        Send(RosterMessage(null));
        _events.Enqueue(new RoomRosterChanged());
    }

    private JsonObject RosterMessage(int? to)
    {
        var seen = new JsonObject();
        foreach (var (pc, seq) in Roster.Seen)
        {
            seen[pc.ToString(System.Globalization.CultureInfo.InvariantCulture)] = seq;
        }

        var msg = new JsonObject
        {
            ["type"] = "roster",
            ["players"] = new JsonArray(Roster.Players.Select(p => (JsonNode)new JsonObject { ["pc"] = p.Pc, ["seat"] = p.Seat }).ToArray()),
            ["seen"] = seen,
        };
        if (to != null)
        {
            msg["to"] = to;
        }

        return msg;
    }

    /// <summary>The host picks a song: every other PC answers with <see cref="Answer"/>.</summary>
    public void PickSong(RoomSong song)
    {
        Song = song;
        _have.Clear();
        Send(SongMessage(song, null));
    }

    /// <summary>The songlist the room is playing through, or null. The host sets it with <see cref="SetSetlist"/>.</summary>
    public RoomSetlist? Setlist { get; private set; }

    /// <summary>The host starts a songlist, moves it along, or stops it (null). Send before picking the song it's on.</summary>
    public void SetSetlist(RoomSetlist? list)
    {
        Setlist = list is { Songs.Count: > 0 } ? list with { Songs = list.Songs.Take(RoomSetlist.MaxSongs).ToList() } : null;
        Send(SetlistMessage(Setlist, null));
    }

    /// <summary>The gig the room is playing on the host's tour, or null. The host sets it with <see cref="SetTour"/>.</summary>
    public RoomTour? Tour { get; private set; }

    /// <summary>The host takes the room to a gig, says how it went, or leaves the tour (null). Send before picking the gig's song.</summary>
    public void SetTour(RoomTour? tour)
    {
        if (IsHost && tour != Tour)
        {
            Tour = tour;
            Send(RoomTour.Message(tour, null));
        }
    }

    private static JsonObject SetlistMessage(RoomSetlist? list, int? to)
    {
        var msg = new JsonObject { ["type"] = "setlist" };
        if (list != null)
        {
            msg["name"] = list.Name;
            msg["at"] = list.At;
            msg["songs"] = new JsonArray(list.Songs.Select(x => (JsonNode)new JsonObject { ["key"] = x.Key, ["title"] = x.Title, ["artist"] = x.Artist }).ToArray());
        }

        if (to != null)
        {
            msg["to"] = to;
        }

        return msg;
    }

    /// <summary>The host takes back its pick: no song is picked (a new host that can't play the last host's).</summary>
    public void ClearSong()
    {
        Song = null;
        _have.Clear();
        Send(new JsonObject { ["type"] = "song", ["key"] = "" });
    }

    /// <summary>The host passes the room to another PC that's here (signed in, on Riffover's relay). The relay says when it has: <see cref="RoomHostChanged"/>.</summary>
    public void PassHost(int pc) => Send(new JsonObject { ["type"] = "host", ["pc"] = pc });

    private static JsonObject SongMessage(RoomSong song, int? to)
    {
        var msg = new JsonObject { ["type"] = "song", ["key"] = song.Key, ["title"] = song.Title, ["artist"] = song.Artist, ["chart"] = song.Chart };
        if (song.Catalog.Length > 0)
        {
            msg["catalog"] = song.Catalog;
        }

        if (song.SendBytes > 0)
        {
            msg["send"] = song.SendBytes;
        }

        if (song.Versus)
        {
            msg["versus"] = true;
        }

        if (to != null)
        {
            msg["to"] = to;
        }

        return msg;
    }

    /// <param name="progress">For <see cref="RoomHave.Getting"/>: how far the download has got, 0–100.</param>
    public void Answer(string key, RoomHave answer, int progress = -1)
    {
        var msg = new JsonObject { ["type"] = "have", ["key"] = key, ["answer"] = HaveName(answer) };
        if (progress >= 0)
        {
            msg["progress"] = Math.Clamp(progress, 0, 100);
        }

        Send(msg);
    }

    /// <summary>Yes to the host's chart for this song.</summary>
    public void RequestChart(string key) => Send(new JsonObject { ["type"] = "chart-request", ["key"] = key, ["to"] = Host });

    /// <summary>The host sends its chart (a zip of song.ini and notes.mid) to one PC, in pieces.</summary>
    public void SendChart(string key, int to, byte[] zip)
    {
        var data = Convert.ToBase64String(zip);
        var of = Math.Max(1, (data.Length + ChartPiece - 1) / ChartPiece);
        for (var i = 0; i < of; i++)
        {
            var piece = data.Substring(i * ChartPiece, Math.Min(ChartPiece, data.Length - i * ChartPiece));
            Send(new JsonObject { ["type"] = "chart", ["key"] = key, ["to"] = to, ["part"] = i, ["of"] = of, ["data"] = piece });
        }
    }

    /// <summary>Ask the host to send the picked song's folder (when its pick says it can: <see cref="RoomSong.SendBytes"/>).</summary>
    public void RequestSong(string key)
    {
        _fileInKey = key;
        _fileIn = Array.Empty<string?>();
        _fileInCount = 0;
        Send(new JsonObject { ["type"] = "song-request", ["key"] = key, ["to"] = Host });
    }

    /// <summary>How much of the song folder asked for has arrived, 0–1 (0 before the first piece).</summary>
    public double ReceivingProgress(string key) => key == _fileInKey && _fileIn.Length > 0 ? _fileInCount / (double)_fileIn.Length : 0;

    /// <summary>The host sends a zipped song folder to a PC, a few pieces each poll (<see cref="FilePiecesPerSecond"/>). False when it's too big.</summary>
    public bool SendSong(string key, int to, byte[] zip)
    {
        var data = Convert.ToBase64String(zip);
        var of = Math.Max(1, (data.Length + ChartPiece - 1) / ChartPiece);
        if (of > MaxFilePieces)
        {
            return false;
        }

        _filesOut.Enqueue(new OutgoingFile { Key = key, To = to, Data = data, Of = of });
        return true;
    }

    /// <summary>Whether a song folder is still going out (to anyone).</summary>
    public bool Sending => _filesOut.Count > 0;

    private void SendFilePieces(double now)
    {
        if (_filesOut.Count == 0)
        {
            _fileTokensAt = now;
            return;
        }

        _fileTokens = Math.Min(8, _fileTokens + (now - _fileTokensAt) * FilePiecesPerSecond / 1000);
        _fileTokensAt = now;
        while (_fileTokens >= 1 && _filesOut.Count > 0)
        {
            var f = _filesOut.Peek();
            if (Pcs.All(p => p.Id != f.To))
            {
                _filesOut.Dequeue(); // they left
                continue;
            }

            var at = f.Next * ChartPiece;
            Send(new JsonObject
            {
                ["type"] = "song-file", ["key"] = f.Key, ["to"] = f.To, ["part"] = f.Next, ["of"] = f.Of,
                ["data"] = f.Data.Substring(at, Math.Min(ChartPiece, f.Data.Length - at)),
            });
            _fileTokens--;
            if (++f.Next >= f.Of)
            {
                _filesOut.Dequeue();
            }
        }
    }

    private void AddSongPiece(string key, int part, int of, string data)
    {
        if (key != _fileInKey || of is < 1 or > MaxFilePieces || part < 0 || part >= of)
        {
            return; // not the song this PC asked for
        }

        if (_fileIn.Length != of)
        {
            _fileIn = new string?[of];
            _fileInCount = 0;
        }

        if (_fileIn[part] == null)
        {
            _fileIn[part] = data;
            _fileInCount++;
        }

        if (_fileInCount < of)
        {
            return;
        }

        var whole = string.Concat(_fileIn);
        _fileIn = Array.Empty<string?>();
        _fileInCount = 0;
        _fileInKey = "";
        try
        {
            _events.Enqueue(new RoomSongReceived(key, Convert.FromBase64String(whole)));
        }
        catch (FormatException)
        {
            // a broken folder is no folder; the player can ask again
        }
    }

    /// <summary>The host starts the song this many milliseconds from now: every PC's time 0 at the same moment. Returns that local time.</summary>
    public double StartIn(string key, double ms)
    {
        var atLocal = _nowMs() + ms;
        Send(new JsonObject { ["type"] = "start", ["key"] = key, ["at"] = Clock.ToRelay(atLocal) });
        _run = (key, Clock.ToRelay(atLocal), -1);
        return atLocal;
    }

    public void Pause(double atSec)
    {
        Send(new JsonObject { ["type"] = "pause", ["at"] = atSec });
        Paused(atSec);
    }

    /// <summary>Where the room paused (the earliest stop), for a PC that comes back.</summary>
    private void Paused(double atSec)
    {
        if (_run is { } run)
        {
            _run = run with { PausedAtSec = run.PausedAtSec < 0 ? atSec : Math.Min(run.PausedAtSec, atSec) };
        }
    }

    /// <summary>The song is over (results, or back to the room): a PC that comes back now isn't sent into it.</summary>
    public void EndRun() => _run = null;

    /// <summary>The host resumes everyone from a song position, this many ms from now. Returns that local time.</summary>
    public double ResumeIn(double fromSec, double ms)
    {
        var atLocal = _nowMs() + ms;
        Send(new JsonObject { ["type"] = "resume", ["position"] = fromSec, ["at"] = Clock.ToRelay(atLocal) });
        if (_run is { } run)
        {
            _run = run with { ZeroRelayMs = Clock.ToRelay(atLocal) - fromSec * 1000, PausedAtSec = -1 };
        }

        return atLocal;
    }

    /// <summary>A guest that missed the song's start asks to come into it (the host answers with a catch-up).</summary>
    public void RequestCatchUp() => Send(new JsonObject { ["type"] = "catch-up-request", ["to"] = Host });

    /// <summary>A guest's RESUME: asks the host to count everyone back in.</summary>
    public void RequestResume() => Send(new JsonObject { ["type"] = "resume-request", ["to"] = Host });

    /// <summary>The host removes a PC from the room.</summary>
    public void Remove(int pc) => Send(new JsonObject { ["type"] = "remove", ["pc"] = pc });

    /// <summary>A new song or a restart: every seat's marks start over.</summary>
    public void NewRun()
    {
        _sentMarks.Clear();
        _pendingSnap.Clear();
        foreach (var r in _remote.Values)
        {
            r.Reset();
            r.HeardAt = _nowMs();
        }

        _runStartedAt = _nowMs();
    }

    private double _runStartedAt;

    /// <summary>A remote player in this lobby seat hasn't been heard from for a while: their PC dropped, or they left the song.</summary>
    public bool IsQuiet(int seat, double quietMs = 3000)
    {
        if (!_lobbyMap.TryGetValue(seat, out var who))
        {
            return false;
        }

        var heard = _remote.TryGetValue(who, out var r) ? Math.Max(r.HeardAt, _runStartedAt) : _runStartedAt;
        return _nowMs() - heard > quietMs;
    }

    public void Leave()
    {
        if (_closed)
        {
            return;
        }

        Send(new JsonObject { ["type"] = "bye" });
        _closed = true;
        _transport.Close();
    }

    public void Dispose() => Leave();

    // ---- ISeatFeed ------------------------------------------------------------------------------------------

    /// <summary>A local seat's state: the latest one goes out at the next snap tick.</summary>
    public void Publish(SeatSnapshot snapshot) => _pendingSnap[snapshot.Seat] = snapshot;

    /// <summary>Which PC's seat each remote lobby seat shows (<see cref="RoomSeating.Apply"/>).</summary>
    public void MapSeats(Dictionary<int, (int Pc, int Seat)> lobbyToRemote) => _lobbyMap = lobbyToRemote;

    /// <summary>The newest state of the remote player in this lobby seat, numbered as this PC's lobby numbers it.</summary>
    public bool TryLatest(int seat, out SeatSnapshot snapshot)
    {
        if (_lobbyMap.TryGetValue(seat, out var who) && _remote.TryGetValue(who, out var r) && r.Snapshot is { } s)
        {
            snapshot = s with { Seat = seat };
            return true;
        }

        snapshot = null!;
        return false;
    }

    private void SendSnap(SeatSnapshot s)
    {
        var sent = _sentMarks.TryGetValue(s.Seat, out var had) && had.Length == s.Marks.Count ? had : new NoteMark[s.Marks.Count];
        int from = -1, to = -1;
        for (var i = 0; i < s.Marks.Count; i++)
        {
            if (s.Marks[i] != sent[i])
            {
                from = from < 0 ? i : from;
                to = i;
            }
        }

        var marks = new StringBuilder();
        for (var i = from; from >= 0 && i <= to; i++)
        {
            marks.Append(s.Marks[i] == sent[i] ? '.' : s.Marks[i] == NoteMark.Hit ? 'H' : s.Marks[i] == NoteMark.Missed ? 'M' : '.');
            sent[i] = s.Marks[i];
        }

        _sentMarks[s.Seat] = sent;
        Send(new JsonObject
        {
            ["type"] = "snap", ["seat"] = s.Seat, ["seq"] = s.Seq, ["notes"] = s.Marks.Count, ["score"] = s.Score, ["streak"] = s.Streak, ["mult"] = s.Multiplier,
            ["health"] = s.Health, ["surge"] = s.SurgeMeter, ["surgeOn"] = s.SurgeActive, ["acc"] = s.AccuracyPct, ["out"] = s.Out, ["hits"] = s.Hits,
            ["misses"] = s.Misses, ["ready"] = s.Ready, ["first"] = Math.Max(0, from), ["marks"] = marks.ToString(), ["held"] = s.Held,
            ["best"] = s.MaxStreak, ["perfects"] = s.Perfects,
        });
    }

    // ---- Receiving ------------------------------------------------------------------------------------------

    private void Handle(string text, double now)
    {
        JsonObject m;
        try
        {
            m = JsonNode.Parse(text) as JsonObject ?? throw new FormatException();
        }
        catch (Exception)
        {
            return; // nothing we understand
        }

        var from = (int?)m["from"] ?? 0;
        switch ((string?)m["type"])
        {
            case "room":
                Code = (string?)m["code"] ?? Code;
                You = (int?)m["you"] ?? You;
                var oldHost = Host;
                var oldHostName = NameOf(oldHost);
                Host = (int?)m["host"] ?? Host;
                RejoinToken = (string?)m["rejoin"] ?? RejoinToken;
                Pcs = (m["pcs"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
                    .Select(p => new RoomPc((int?)p["id"] ?? 0, (string?)p["name"] ?? "", (bool?)p["signedIn"] ?? false, (bool?)p["away"] ?? false)).ToList();

                // A PC back from away is a new game on the same place: it's sent what it missed, and its snapshots count from the start.
                foreach (var back in Pcs.Where(p => !p.Away && _awayPcs.Contains(p.Id)).Select(p => p.Id))
                {
                    _known.Remove(back);
                    foreach (var key in _remote.Keys.Where(k => k.Pc == back))
                    {
                        _remote[key].Reset();
                    }
                }

                _awayPcs = Pcs.Where(p => p.Away).Select(p => p.Id).ToHashSet();
                foreach (var gone in _doing.Keys.Where(pc => Pcs.All(p => p.Id != pc)).ToList())
                {
                    _doing.Remove(gone);
                }

                foreach (var gone in _seats.Keys.Where(pc => pc != You && Pcs.All(p => p.Id != pc)).ToList())
                {
                    _seats.Remove(gone);
                    _have.Remove(gone);
                    _events.Enqueue(new RoomSeatsChanged(gone));
                }

                // A PC that just joined heard nothing sent before it: this PC's seats again, and the host's pick.
                var joined = Pcs.Where(p => !p.Away).Select(p => p.Id).Where(id => id != You && _known.Add(id)).ToList();
                if (joined.Count > 0 && _seats.TryGetValue(You, out var mine))
                {
                    SendSeats(mine);
                }

                if (joined.Count > 0)
                {
                    _doingSent = null; // and what this PC's up to
                }

                if (IsHost)
                {
                    foreach (var pc in joined)
                    {
                        Send(RosterMessage(pc));
                    }
                }

                if (IsHost && Setlist is { } list)
                {
                    foreach (var pc in joined)
                    {
                        Send(SetlistMessage(list, pc)); // before the pick, so it knows the pick is the list's
                    }
                }

                if (IsHost && Tour is { } gig)
                {
                    foreach (var pc in joined)
                    {
                        Send(RoomTour.Message(gig, pc)); // before the pick, like a songlist
                    }
                }

                if (IsHost && Song is { } picked)
                {
                    foreach (var pc in joined)
                    {
                        Send(SongMessage(picked, pc));
                        if (_run is { } run && run.Key == picked.Key)
                        {
                            Send(new JsonObject { ["type"] = "catch-up", ["key"] = run.Key, ["zero"] = run.ZeroRelayMs, ["paused"] = run.PausedAtSec, ["to"] = pc });
                        }
                    }
                }

                _known.IntersectWith(Pcs.Select(p => p.Id));
                _events.Enqueue(new RoomChanged());
                if (oldHost != 0 && Host != oldHost)
                {
                    HostChanged(oldHost, oldHostName);
                }

                Regrant(); // a PC that left gives up its places
                break;
            case "pong":
                var t = (double?)m["t"] ?? 0;
                if (_pings.Remove(t))
                {
                    Clock.Pong(t, (double?)m["relay"] ?? 0, now);
                }

                break;
            case "error":
                Close((string?)m["code"] ?? "error", (string?)m["message"] ?? "The room closed.");
                break;
            case "seat":
                _seats[from] = (m["seats"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(s => new RoomSeat(
                    (int?)s["seat"] ?? -1, new Part(ParsePart((string?)s["part"]), ParseDifficulty((string?)s["difficulty"])), (bool?)s["ready"] ?? false,
                    (string?)s["name"] ?? "", (int?)s["line"] ?? 0)).Where(s => s.Seat is >= 0 and < Lobby.MaxSeats).ToList();
                _seatSeen[from] = Math.Max(_seatSeen.GetValueOrDefault(from, -1), (long?)m["seq"] ?? 0);
                _events.Enqueue(new RoomSeatsChanged(from));
                Regrant();
                break;
            case "roster" when from == Host:
                Roster = new RoomRoster(
                    (m["players"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(p => new RosterPlace((int?)p["pc"] ?? 0, (int?)p["seat"] ?? -1))
                        .Where(p => p.Pc > 0 && p.Seat is >= 0 and < Lobby.MaxSeats).Distinct().Take(Lobby.MaxSeats).ToList(),
                    (m["seen"] as JsonObject ?? new JsonObject()).Where(kv => int.TryParse(kv.Key, out _) && kv.Value?.GetValueKind() == System.Text.Json.JsonValueKind.Number)
                        .ToDictionary(kv => int.Parse(kv.Key, System.Globalization.CultureInfo.InvariantCulture), kv => (long)kv.Value!));
                _events.Enqueue(new RoomRosterChanged());
                break;
            case "setlist" when from == Host:
                var songs = (m["songs"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
                    .Select(x => new RoomSetlistSong((string?)x["key"] ?? "", (string?)x["title"] ?? "", (string?)x["artist"] ?? ""))
                    .Where(x => x.Key.Length > 0).Take(RoomSetlist.MaxSongs).ToList();
                Setlist = songs.Count > 0 ? new RoomSetlist((string?)m["name"] ?? "", songs, Math.Clamp((int?)m["at"] ?? 0, 0, songs.Count - 1)) : null;
                _events.Enqueue(new RoomSetlistChanged());
                break;
            case "tour" when from == Host:
                Tour = RoomTour.Parse(m);
                _events.Enqueue(new RoomTourChanged(Tour));
                break;
            case "song" when ((string?)m["key"] ?? "").Length == 0:
                Song = null;
                _have.Clear();
                _events.Enqueue(new RoomSongCleared());
                break;
            case "song":
                Song = new RoomSong((string?)m["key"] ?? "", (string?)m["title"] ?? "", (string?)m["artist"] ?? "", (string?)m["chart"] ?? "", (string?)m["catalog"] ?? "",
                    Math.Max(0, (long?)m["send"] ?? 0), m["versus"]?.GetValueKind() == System.Text.Json.JsonValueKind.True);
                _have.Clear();
                _events.Enqueue(new RoomSongPicked(Song));
                break;
            case "have":
                var answer = ParseHave((string?)m["answer"]);
                _have[from] = answer;
                _progress[from] = (int?)m["progress"] ?? -1;
                _events.Enqueue(new RoomHaveChanged(from, (string?)m["key"] ?? "", answer));
                break;
            case "song-request":
                _events.Enqueue(new RoomSongRequested(from, (string?)m["key"] ?? ""));
                break;
            case "song-file" when from == Host:
                AddSongPiece((string?)m["key"] ?? "", (int?)m["part"] ?? -1, (int?)m["of"] ?? 0, (string?)m["data"] ?? "");
                break;
            case "chart-request":
                _events.Enqueue(new RoomChartRequested(from, (string?)m["key"] ?? ""));
                break;
            case "chart":
                AddChartPiece((string?)m["key"] ?? "", (int?)m["part"] ?? 0, (int?)m["of"] ?? 1, (string?)m["data"] ?? "");
                break;
            case "start":
                _run = ((string?)m["key"] ?? "", (double?)m["at"] ?? 0, -1);
                _events.Enqueue(new RoomStart((string?)m["key"] ?? "", Clock.ToLocal((double?)m["at"] ?? 0)));
                break;
            case "pause":
                Paused((double?)m["at"] ?? 0);
                _events.Enqueue(new RoomPaused(from, (double?)m["at"] ?? 0));
                break;
            case "doing":
                _doing[from] = new RoomDoing(Cap((string?)m["what"], 40), Cap((string?)m["detail"], 120), Cap((string?)m["avatar"], 64),
                    RoomDoing.PictureId(m["picture"]?.GetValueKind() == System.Text.Json.JsonValueKind.String ? (string?)m["picture"] : null),
                    m["friends"]?.GetValueKind() == System.Text.Json.JsonValueKind.True);
                break;
            case "catch-up-request" when IsHost:
                // A PC that missed the start asks to come in: where the song is now, or an empty key when none is under way.
                Send(_run is { } live && Song?.Key == live.Key
                    ? new JsonObject { ["type"] = "catch-up", ["key"] = live.Key, ["zero"] = live.ZeroRelayMs, ["paused"] = live.PausedAtSec, ["to"] = from }
                    : new JsonObject { ["type"] = "catch-up", ["key"] = "", ["to"] = from });
                break;
            case "catch-up" when from == Host:
                if (((string?)m["key"] ?? "") is { Length: > 0 } running)
                {
                    _run = (running, (double?)m["zero"] ?? 0, (double?)m["paused"] ?? -1);
                }

                _events.Enqueue(new RoomCatchUp((string?)m["key"] ?? "", (double?)m["zero"] ?? 0, (double?)m["paused"] ?? -1));
                break;
            case "resume":
                if (_run is { } resumed)
                {
                    _run = resumed with { ZeroRelayMs = ((double?)m["at"] ?? 0) - ((double?)m["position"] ?? 0) * 1000, PausedAtSec = -1 };
                }

                _events.Enqueue(new RoomResumed((double?)m["position"] ?? 0, Clock.ToLocal((double?)m["at"] ?? 0)));
                break;
            case "resume-request":
                _events.Enqueue(new RoomResumeRequested(from));
                break;
            case "snap":
                Snap(m, from);
                break;
        }
    }

    /// <summary>
    /// The room passed from <paramref name="oldHost"/> to <see cref="Host"/>. A new host takes over who plays from the last
    /// roster (its players keep their places, in order, and later claims queue after them) and says so; an old host still
    /// here stops sending its song folder and answers its own pick, which it has, so the new host can start it.
    /// </summary>
    private void HostChanged(int oldHost, string oldHostName)
    {
        Tour = null; // it's the old host's own, and went with them
        if (IsHost)
        {
            _claimOrder.Clear();
            _claimOrder.AddRange(Roster.Players);
            _sendRoster = true;
        }
        else if (You == oldHost)
        {
            _filesOut.Clear();
            if (Song is { } mine)
            {
                Answer(mine.Key, RoomHave.Have);
            }
        }

        _events.Enqueue(new RoomHostChanged(oldHost, oldHostName));
    }

    private void AddChartPiece(string key, int part, int of, string data)
    {
        if (of is < 1 or > 64 || part < 0 || part >= of)
        {
            return;
        }

        if (!_chartPieces.TryGetValue(key, out var pieces) || pieces.Length != of)
        {
            _chartPieces[key] = pieces = new string?[of];
        }

        pieces[part] = data;
        if (pieces.All(p => p != null))
        {
            _chartPieces.Remove(key);
            try
            {
                _events.Enqueue(new RoomChartReceived(key, Convert.FromBase64String(string.Concat(pieces))));
            }
            catch (FormatException)
            {
                // a broken chart is no chart; the player can ask again
            }
        }
    }

    private void Snap(JsonObject m, int pc)
    {
        var seat = (int?)m["seat"] ?? -1;
        if (seat is < 0 or >= Lobby.MaxSeats)
        {
            return;
        }

        if (!_remote.TryGetValue((pc, seat), out var r))
        {
            _remote[(pc, seat)] = r = new RemoteSeat();
        }

        var seq = (long?)m["seq"] ?? 0;
        if (seq <= r.Seq)
        {
            return;
        }

        r.Seq = seq;
        r.HeardAt = _nowMs();
        var notes = Math.Clamp((int?)m["notes"] ?? 0, 0, 100_000);
        if (r.Marks.Length != notes)
        {
            Array.Resize(ref r.Marks, notes);
        }

        var from = (int?)m["first"] ?? 0;
        var marks = (string?)m["marks"] ?? "";
        for (var i = 0; i < marks.Length && from + i < notes; i++)
        {
            if (marks[i] is 'H' or 'M')
            {
                r.Marks[from + i] = marks[i] == 'H' ? NoteMark.Hit : NoteMark.Missed;
            }
        }

        var part = SeatsOf(pc).FirstOrDefault(s => s.Seat == seat)?.Part ?? new Part(Instrument.Guitar, Difficulty.Medium);
        r.Snapshot = new SeatSnapshot(seat, seq, part, (bool?)m["ready"] ?? false, (int?)m["score"] ?? 0, (int?)m["streak"] ?? 0, (int?)m["mult"] ?? 1,
            (float?)m["health"] ?? Health.Start, (float?)m["surge"] ?? 0, (bool?)m["surgeOn"] ?? false, (int?)m["acc"] ?? 0, (bool?)m["out"] ?? false,
            (int?)m["hits"] ?? 0, (int?)m["misses"] ?? 0, (NoteMark[])r.Marks.Clone(), ((int?)m["held"] ?? 0) & 0x3F,
            (int?)m["best"] ?? 0, (int?)m["perfects"] ?? 0);
    }

    private static string Cap(string? text, int max) => text is null ? "" : text.Length > max ? text[..max] : text;

    private sealed class RemoteSeat
    {
        public long Seq = -1;
        public NoteMark[] Marks = Array.Empty<NoteMark>();
        public SeatSnapshot? Snapshot;
        public double HeardAt; // this PC's clock (ms): the last snapshot, or the run's start

        public void Reset()
        {
            Seq = -1;
            Marks = Array.Empty<NoteMark>();
            Snapshot = null;
        }
    }

    private void Close(string code, string message)
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _events.Enqueue(new RoomClosed(code, message));
        _transport.Close();
    }

    private void Send(JsonObject msg)
    {
        if (!_closed)
        {
            _transport.Send(msg.ToJsonString());
        }
    }

    // ---- Names on the wire ----------------------------------------------------------------------------------

    public static string PartName(Instrument i) => i.ToString().ToLowerInvariant();

    public static Instrument ParsePart(string? s) => Enum.TryParse<Instrument>(s, true, out var i) ? i : Instrument.Guitar;

    public static string DifficultyName(Difficulty d) => d.ToString().ToLowerInvariant();

    public static Difficulty ParseDifficulty(string? s) => Enum.TryParse<Difficulty>(s, true, out var d) ? d : Difficulty.Medium;

    private static string HaveName(RoomHave h) => h switch
    {
        RoomHave.Have => "have",
        RoomHave.Get => "get",
        RoomHave.Different => "different",
        RoomHave.Cant => "cant",
        RoomHave.Getting => "getting",
        _ => "unknown",
    };

    private static RoomHave ParseHave(string? s) => s switch
    {
        "have" => RoomHave.Have,
        "get" => RoomHave.Get,
        "different" => RoomHave.Different,
        "cant" => RoomHave.Cant,
        "getting" => RoomHave.Getting,
        _ => RoomHave.Unknown,
    };
}
