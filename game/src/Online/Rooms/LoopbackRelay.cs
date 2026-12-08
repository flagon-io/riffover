using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Riffover.Online.Rooms;

/// <summary>
/// The room relay in memory, following the same rules as services/rooms (docs/online-multiplayer.md, "Wire
/// format"): hello and room, ping and pong, forwarding with <c>from</c> and <c>to</c>, host-only messages,
/// remove, and the room closing when its host leaves. Tests run several <see cref="RoomClient"/>s through one
/// (two games on one PC talk through the Node relay run locally instead). Thread-safe; no Godot.
/// Message size and rate limits are left to the real relay.
/// </summary>
public sealed class LoopbackRelay
{
    public const int MaxPcs = 4;

    private const string CodeAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    private static readonly HashSet<string> HostOnly = new() { "song", "start", "chart", "resume", "remove" };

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

    private sealed class Room
    {
        public required string Code;
        public int NextId = 1;
        public int Host;
        public readonly List<Socket> Pcs = new();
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
        else if (!_rooms.TryGetValue(code, out room))
        {
            Fail(from, "not-found", "There's no room with that code.");
            return;
        }
        else if (room.Pcs.Count >= MaxPcs)
        {
            Fail(from, "full", "That room is full.");
            return;
        }

        var name = ((string?)msg["name"] ?? "").Trim();
        from.Id = room.NextId++;
        from.Name = name.Length == 0 ? $"Player {from.Id}" : name[..Math.Min(24, name.Length)];
        from.Room = room;
        if (room.Pcs.Count == 0)
        {
            room.Host = from.Id;
        }

        room.Pcs.Add(from);
        Broadcast(room);
    }

    private void Broadcast(Room room)
    {
        var pcs = new JsonArray(room.Pcs.Select(p => (JsonNode)new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["signedIn"] = false }).ToArray());
        foreach (var pc in room.Pcs)
        {
            pc.Deliver(new JsonObject { ["type"] = "room", ["code"] = room.Code, ["you"] = pc.Id, ["host"] = room.Host, ["pcs"] = pcs.DeepClone() }.ToJsonString());
        }
    }

    private void Leave(Socket pc)
    {
        var room = pc.Room;
        if (room == null || !room.Pcs.Remove(pc))
        {
            return;
        }

        if (pc.Id == room.Host)
        {
            foreach (var other in room.Pcs.ToList())
            {
                Fail(other, "host-left", "The host left, so the room closed.");
            }

            room.Pcs.Clear();
        }
        else
        {
            Broadcast(room);
        }

        if (room.Pcs.Count == 0)
        {
            _rooms.Remove(room.Code);
        }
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
                _relay.Leave(this);
            }

            State = RoomTransportState.Closed;
        }

        public void Dispose() => Close();
    }
}
