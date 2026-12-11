using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Riffover.Online.Rooms;

/// <summary>
/// The room relay in memory, following the same rules as services/rooms (docs/online-multiplayer.md, "Wire
/// format"): hello and room, ping and pong, forwarding with <c>from</c> and <c>to</c>, host-only messages,
/// remove, and what happens when its host leaves: with <see cref="PassesHost"/> the room passes on as the relay's
/// does (to the PC that joined first among those that may host); without it, it closes. Tests run several <see cref="RoomClient"/>s through one
/// (two games on one PC talk through the Node relay run locally instead). Thread-safe; no Godot.
/// Message size and rate limits are left to the real relay.
/// </summary>
public sealed class LoopbackRelay
{
    /// <summary>As the relay's MAX_PCS: four play at a time (<see cref="RoomRoster"/>), the rest watch.</summary>
    public const int MaxPcs = 8;

    private const string CodeAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    private static readonly HashSet<string> HostOnly = new() { "song", "start", "chart", "resume", "remove", "roster", "host", "setlist" };

    private readonly object _gate = new();
    private readonly Dictionary<string, Room> _rooms = new();
    private readonly Func<double> _nowMs;
    private readonly Random _random;

    public LoopbackRelay(Func<double>? nowMs = null, int seed = 0)
    {
        _nowMs = nowMs ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _random = seed == 0 ? new Random() : new Random(seed);
    }

    /// <summary>Opening a room needs a token (any token stands for an account here; the real relay asks the API).</summary>
    public bool RequireAccountToOpen { get; init; }

    /// <summary>
    /// The room outlives its host, as on the relay: the host leaving, running out of time, or away
    /// <see cref="HostAwayMs"/> passes it on, and the host may pass it with <c>host</c>. Off for a room on this network,
    /// which this PC's game serves: it ends with the host's game.
    /// </summary>
    public bool PassesHost { get; init; }

    /// <summary>A new connection to this relay, as a PC would open one.</summary>
    public IRoomTransport Connect() => new Socket(this);

    public int RoomCount
    {
        get
        {
            lock (_gate)
            {
                return _rooms.Count;
            }
        }
    }

    /// <summary>How long a PC whose connection closed without a goodbye keeps its place (its game crashed): as the relay's AWAY_MS.</summary>
    public const double AwayMs = 180_000;

    /// <summary>A host away this long passes the room on (with <see cref="PassesHost"/>): as the relay's HOST_AWAY_MS.</summary>
    public const double HostAwayMs = 30_000;

    private sealed class Room
    {
        public required string Code;
        public int NextId = 1;
        public int Host;
        public readonly List<Socket> Pcs = new();

        /// <summary>PCs whose connection closed without a goodbye: their place, until they come back with their token or time's up.</summary>
        public readonly List<(int Id, string Name, string Token, double Until, bool SignedIn)> Away = new();
    }

    /// <summary>Whether a PC may host: signed in (has a token), where opening a room needs an account.</summary>
    private bool MayHost(bool signedIn) => signedIn || !RequireAccountToOpen;

    /// <summary>Who takes the room from its host: the first to join of the PCs that may host, one that's here before one that's away. 0: nobody.</summary>
    private int Successor(Room room, bool hereOnly)
    {
        var here = room.Pcs.Where(p => p.Id != room.Host && MayHost(p.SignedIn)).Select(p => p.Id).DefaultIfEmpty().Min();
        if (here != 0 || hereOnly)
        {
            return here;
        }

        return room.Away.Where(a => a.Id != room.Host && MayHost(a.SignedIn)).Select(a => a.Id).DefaultIfEmpty().Min();
    }

    /// <summary>The host left for good: pass the room on, or close it. False when it closed.</summary>
    private bool HostGone(Room room)
    {
        var next = PassesHost ? Successor(room, hereOnly: false) : 0;
        if (next == 0)
        {
            CloseRoom(room);
            return false;
        }

        room.Host = next;
        return true;
    }

    /// <summary>Away PCs whose time is up leave; the host's leaving closes the room. False when the room closed.</summary>
    private bool Expire(Room room)
    {
        var now = _nowMs();
        if (PassesHost && room.Away.Any(a => a.Id == room.Host && a.Until - AwayMs + HostAwayMs <= now) && Successor(room, hereOnly: true) is > 0 and var next)
        {
            room.Host = next;
            Broadcast(room);
        }

        var gone = room.Away.Where(a => a.Until <= now).ToList();
        if (gone.Count == 0)
        {
            return true;
        }

        room.Away.RemoveAll(a => a.Until <= now);
        if (room.Pcs.Count == 0 && room.Away.Count == 0)
        {
            _rooms.Remove(room.Code);
            return false;
        }

        if (gone.Any(a => a.Id == room.Host) && !HostGone(room))
        {
            return false;
        }

        Broadcast(room);
        return true;
    }

    private void CloseRoom(Room room)
    {
        foreach (var other in room.Pcs.ToList())
        {
            other.Deliver(new JsonObject { ["type"] = "error", ["code"] = "host-left", ["message"] = "The host left, so the room closed." }.ToJsonString());
            other.Room = null;
            other.CloseFromRelay(null);
        }

        room.Pcs.Clear();
        room.Away.Clear();
        _rooms.Remove(room.Code);
    }

    /// <summary>A PC's connection closed without a goodbye: it keeps its place for <see cref="AwayMs"/>.</summary>
    private void GoAway(Socket pc)
    {
        var room = pc.Room;
        if (room == null || !room.Pcs.Remove(pc))
        {
            return;
        }

        pc.Room = null;
        room.Away.Add((pc.Id, pc.Name, pc.Token, _nowMs() + AwayMs, pc.SignedIn));
        Broadcast(room);
    }

    private void Receive(Socket from, string text)
    {
        lock (_gate)
        {
            JsonObject msg;
            try
            {
                msg = JsonNode.Parse(text) as JsonObject ?? throw new FormatException();
            }
            catch (Exception)
            {
                Fail(from, "bad-message", "That wasn't a JSON object.");
                return;
            }

            var type = (string?)msg["type"];
            if (type == null)
            {
                Fail(from, "bad-message", "A message needs a type.");
                return;
            }

            if (from.Room is { } current && !Expire(current))
            {
                return;
            }

            if (from.Room == null)
            {
                if (type != "hello")
                {
                    Fail(from, "bad-message", "Say hello first.");
                    return;
                }

                Hello(from, msg);
                return;
            }

            switch (type)
            {
                case "hello":
                    Fail(from, "bad-message", "Hello was already said.");
                    return;
                case "ping":
                    from.Deliver(new JsonObject { ["type"] = "pong", ["t"] = msg["t"]?.DeepClone(), ["relay"] = _nowMs() }.ToJsonString());
                    return;
                case "bye":
                    Leave(from);
                    from.CloseFromRelay(null);
                    return;
            }

            var room = from.Room;
            if (HostOnly.Contains(type) && from.Id != room.Host)
            {
                return; // dropped: only the host may
            }

            if (type == "host")
            {
                var heir = room.Pcs.FirstOrDefault(p => p.Id == (int?)msg["pc"] && p != from);
                if (PassesHost && heir != null && MayHost(heir.SignedIn))
                {
                    room.Host = heir.Id;
                    Broadcast(room);
                }

                return;
            }

            if (type == "remove")
            {
                var target = room.Pcs.FirstOrDefault(p => p.Id == (int?)msg["pc"] && p != from);
                if (target != null)
                {
                    Fail(target, "removed", "The host removed you from the room.");
                }

                return;
            }

            msg["from"] = from.Id;
            var to = (int?)msg["to"];
            var json = msg.ToJsonString();
            foreach (var pc in room.Pcs.ToList())
            {
                if (pc != from && (to == null || pc.Id == to))
                {
                    pc.Deliver(json);
                }
            }
        }
    }

    private void Hello(Socket from, JsonObject msg)
    {
        var code = ((string?)msg["room"])?.Replace("-", "").Trim().ToUpperInvariant();
        Room? room;
        if (string.IsNullOrEmpty(code) && RequireAccountToOpen && string.IsNullOrEmpty((string?)msg["token"]))
        {
            Fail(from, "sign-in", "Opening a room needs a signed-in Riffover account.");
            return;
        }

        if (string.IsNullOrEmpty(code))
        {
            room = new Room { Code = NewCode() };
            _rooms[room.Code] = room;
        }
        else if (!_rooms.TryGetValue(code, out room) || !Expire(room))
        {
            Fail(from, "not-found", "There's no room with that code.");
            return;
        }
        else if ((string?)msg["rejoin"] is { Length: > 0 } token && Rejoin(from, room, token))
        {
            return;
        }
        else if (room.Pcs.Count + room.Away.Count >= MaxPcs)
        {
            Fail(from, "full", "That room is full.");
            return;
        }

        var name = ((string?)msg["name"] ?? "").Trim();
        from.Token = Guid.NewGuid().ToString("N");
        from.SignedIn = !string.IsNullOrEmpty((string?)msg["token"]);
        from.Id = room.NextId++;
        from.Name = name.Length == 0 ? $"Player {from.Id}" : name[..Math.Min(24, name.Length)];
        from.Room = room;
        if (room.Host == 0)
        {
            room.Host = from.Id;
        }

        room.Pcs.Add(from);
        Broadcast(room);
    }

    /// <summary>A hello with a token from this room: that PC's place back (taking it from a connection that's still open).</summary>
    private bool Rejoin(Socket from, Room room, string token)
    {
        var open = room.Pcs.FirstOrDefault(p => p.Token == token);
        var away = room.Away.FindIndex(a => a.Token == token);
        if (open != null)
        {
            room.Pcs.Remove(open);
            open.Room = null;
            open.CloseFromRelay("replaced");
            (from.Id, from.Name, from.SignedIn) = (open.Id, open.Name, open.SignedIn);
        }
        else if (away >= 0)
        {
            (from.Id, from.Name, from.SignedIn) = (room.Away[away].Id, room.Away[away].Name, room.Away[away].SignedIn);
            room.Away.RemoveAt(away);
        }
        else
        {
            return false;
        }

        from.Token = token;
        from.Room = room;
        room.Pcs.Add(from);
        Broadcast(room);
        return true;
    }

    private void Broadcast(Room room)
    {
        var all = room.Pcs.Select(p => (p.Id, p.Name, Away: false)).Concat(room.Away.Select(a => (a.Id, a.Name, Away: true))).OrderBy(p => p.Id);
        var pcs = new JsonArray(all.Select(p =>
        {
            var o = new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["signedIn"] = false };
            if (p.Away)
            {
                o["away"] = true;
            }

            return (JsonNode)o;
        }).ToArray());
        foreach (var pc in room.Pcs)
        {
            pc.Deliver(new JsonObject { ["type"] = "room", ["code"] = room.Code, ["you"] = pc.Id, ["host"] = room.Host, ["pcs"] = pcs.DeepClone(), ["rejoin"] = pc.Token }.ToJsonString());
        }
    }

    private void Leave(Socket pc)
    {
        var room = pc.Room;
        if (room == null || !room.Pcs.Remove(pc))
        {
            return;
        }

        pc.Room = null;
        if (room.Pcs.Count == 0 && room.Away.Count == 0)
        {
            _rooms.Remove(room.Code);
            return;
        }

        if (pc.Id == room.Host && !HostGone(room))
        {
            return;
        }

        Broadcast(room);
    }

    private void Fail(Socket pc, string code, string message)
    {
        pc.Deliver(new JsonObject { ["type"] = "error", ["code"] = code, ["message"] = message }.ToJsonString());
        Leave(pc);
        pc.CloseFromRelay(null);
    }

    private string NewCode()
    {
        string code;
        do
        {
            code = new string(Enumerable.Range(0, 6).Select(_ => CodeAlphabet[_random.Next(CodeAlphabet.Length)]).ToArray());
        }
        while (_rooms.ContainsKey(code));

        return code;
    }

    private sealed class Socket : IRoomTransport
    {
        private readonly LoopbackRelay _relay;
        private readonly ConcurrentQueue<string> _inbox = new();

        public Socket(LoopbackRelay relay) => _relay = relay;

        public Room? Room;
        public int Id;
        public string Name = "";
        public string Token = "";
        public bool SignedIn;

        public RoomTransportState State { get; private set; } = RoomTransportState.Open;

        public string? CloseReason { get; private set; }

        public void Send(string text)
        {
            if (State == RoomTransportState.Open)
            {
                _relay.Receive(this, text);
            }
        }

        public bool TryReceive(out string text) => _inbox.TryDequeue(out text!);

        public void Deliver(string text)
        {
            if (State == RoomTransportState.Open)
            {
                _inbox.Enqueue(text);
            }
        }

        public void CloseFromRelay(string? reason)
        {
            State = RoomTransportState.Closed;
            CloseReason = reason;
        }

        public void Close()
        {
            if (State == RoomTransportState.Closed)
            {
                return;
            }

            lock (_relay._gate)
            {
                _relay.GoAway(this); // closed without a goodbye (a bye already took it out): its place is kept a while
            }

            State = RoomTransportState.Closed;
        }

        public void Dispose() => Close();
    }
}
