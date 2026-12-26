using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;
using Riffover.Online.Rooms.Lan;

namespace Riffover.Tests.Online.Lan;

/// <summary>
/// A room hosted on the local network: the host's game on the relay directly, other PCs over real WebSockets on
/// loopback. Joining, forwarding, the joins it refuses, the socket limits and closing.
/// </summary>
public sealed class LanRoomHostTests : IDisposable
{
    private readonly LanRoomHost _lan = new(port: 0, bind: IPAddress.Loopback);
    private readonly List<RoomClient> _clients = new();

    public void Dispose()
    {
        foreach (var c in _clients)
        {
            c.Dispose();
        }

        _lan.Dispose();
    }

    private Uri Url => new($"ws://127.0.0.1:{_lan.Port}/rooms");

    private static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    private RoomClient Track(RoomClient c)
    {
        _clients.Add(c);
        return c;
    }

    private RoomClient Host() => Track(new RoomClient(_lan.ConnectLocal(), Now, "Chase", null, "test", null));

    private RoomClient Guest(string name, string? code, string? rejoin = null) =>
        Track(new RoomClient(new WebSocketRoomTransport(Url), Now, name, null, "test", code, rejoin));

    /// <summary>Polls the PCs until <paramref name="done"/> holds or fifteen seconds pass (a busy CI runner can be slow to connect).</summary>
    private static bool Until(Func<bool> done, params RoomClient[] pcs)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 15000)
        {
            foreach (var pc in pcs)
            {
                pc.Poll();
                while (pc.TryEvent(out _))
                {
                }
            }

            if (done())
            {
                return true;
            }

            Thread.Sleep(5);
        }

        return false;
    }

    private RoomClient OpenRoom()
    {
        var host = Host();
        Assert.True(Until(() => host.InRoom, host), "host in a room");
        Assert.Equal(host.Code, _lan.RoomCode); // learned from the host's own line
        return host;
    }

    [Fact]
    public void Listens_on_the_port_it_was_given_or_any()
    {
        Assert.True(_lan.Listening);
        Assert.Null(_lan.Error);
        Assert.InRange(_lan.Port, 1, 65535);

        // The same port again is taken: the second host falls back to another.
        using var second = new LanRoomHost(port: _lan.Port, bind: IPAddress.Loopback);
        Assert.True(second.Listening);
        Assert.NotEqual(_lan.Port, second.Port);
    }

    [Fact]
    public void Network_pcs_join_the_hosts_room_and_messages_forward()
    {
        var host = OpenRoom();
        var sam = Guest("Sam", RoomClient.Pretty(host.Code));
        var alex = Guest("Alex", host.Code.ToLowerInvariant());
        var all = new[] { host, sam, alex };
        Assert.True(Until(() => all.All(c => c.Pcs.Count == 3), all), "everyone sees three PCs");
        Assert.All(all, c => Assert.Equal(host.Code, c.Code));
        Assert.Equal(new[] { "Alex", "Chase", "Sam" }, sam.Pcs.Select(p => p.Name).Order()); // the guests connect at once, so either may be first
        Assert.True(host.IsHost);
        Assert.Equal(host.You, alex.Host);

        host.PickSong(new RoomSong("bug-eyes", "Bug Eyes", "Dredg", "abc"));
        Assert.True(Until(() => sam.Song != null && alex.Song != null, all), "the pick reaches both");
        Assert.Equal("abc", alex.Song!.Chart);

        sam.SendSeats(new[] { new RoomSeat(0, new Part(Instrument.Drums, Difficulty.Hard), true, "Sam") });
        Assert.True(Until(() => host.SeatsOf(sam.You).Count == 1 && alex.SeatsOf(sam.You).Count == 1, all), "the seats reach the host and the other guest");
        Assert.Equal(Instrument.Drums, host.SeatsOf(sam.You)[0].Part.Instrument);

        Assert.True(Until(() => sam.Clock.Synced, all), "the network PC's clock syncs over the socket");
    }

    [Fact]
    public void A_pc_that_dropped_rejoins_over_the_network()
    {
        var host = OpenRoom();
        var line = new WebSocketRoomTransport(Url);
        var sam = Track(new RoomClient(line, Now, "Sam", null, "test", host.Code));
        Assert.True(Until(() => sam.InRoom && host.Pcs.Count == 2, host, sam));
        var (id, secret) = (sam.You, sam.RejoinToken);

        line.Close(); // no goodbye, as a crash: its place is kept
        Assert.True(Until(() => host.Pcs.Any(p => p.Id == id && p.Away), host), "away");

        var back = Guest("Sam", host.Code, secret);
        Assert.True(Until(() => back.InRoom && host.Pcs.Count == 2 && host.Pcs.All(p => !p.Away), host, back), "back in its place");
        Assert.Equal(id, back.You);
    }

    [Fact]
    public async Task A_wrong_code_gets_not_found_and_is_closed()
    {
        OpenRoom();
        var (texts, status) = await Raw(Url, Hello("ZZZZZZ"));
        Assert.Equal("not-found", Error(texts));
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, status);
        Assert.Equal(1, _lan.Relay.RoomCount); // it never reached the relay
    }

    [Fact]
    public async Task Opening_a_room_from_the_network_is_refused()
    {
        OpenRoom();
        var (texts, _) = await Raw(Url, Hello(null));
        Assert.Equal("not-found", Error(texts));
        Assert.Equal(1, _lan.Relay.RoomCount);

        // Something other than a hello first is refused the same way.
        (texts, _) = await Raw(Url, "{\"type\":\"ping\",\"t\":1}");
        Assert.Equal("not-found", Error(texts));
    }

    [Fact]
    public async Task Every_join_is_refused_until_the_room_is_open()
    {
        var (texts, _) = await Raw(Url, Hello("K7Q2MX"));
        Assert.Equal("not-found", Error(texts));
        Assert.Equal(0, _lan.Relay.RoomCount);
    }

    [Fact]
    public async Task A_message_over_the_cap_closes_the_socket_and_its_pc_leaves()
    {
        var host = OpenRoom();
        var big = "{\"type\":\"snap\",\"pad\":\"" + new string('x', LanRoomHost.MaxMessageBytes) + "\"}";
        var (texts, status) = await Raw(Url, roomFirst: true, Hello(host.Code), big); // in the room before it's too big
        Assert.Contains(texts, t => t.Contains("\"type\":\"room\""));
        Assert.Equal("bad-message", Error(texts));
        Assert.Equal(WebSocketCloseStatus.MessageTooBig, status);
        Assert.True(Until(() => host.Pcs.Count == 1, host), "it left for good, not away");
    }

    [Fact]
    public async Task A_binary_message_closes_the_socket()
    {
        var host = OpenRoom();
        using var ws = await Open(Url);
        await ws.SendAsync(Encoding.UTF8.GetBytes(Hello(host.Code)), WebSocketMessageType.Text, true, default);
        await ws.SendAsync(new byte[] { 1, 2, 3 }, WebSocketMessageType.Binary, true, default);
        var (texts, status) = await ReadToClose(ws);
        Assert.Equal("bad-message", Error(texts));
        Assert.Equal(WebSocketCloseStatus.InvalidMessageType, status);
    }

    [Fact]
    public async Task Too_many_messages_close_the_socket_with_rate()
    {
        var host = OpenRoom();
        var flood = Enumerable.Range(0, (int)LanRoomHost.RateBurst + 200).Select(i => $"{{\"type\":\"ping\",\"t\":{i}}}");
        var (texts, status) = await Raw(Url, new[] { Hello(host.Code) }.Concat(flood).ToArray());
        Assert.Equal("rate", Error(texts));
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, status);
    }

    [Fact]
    public async Task Other_requests_get_404_or_400()
    {
        Assert.StartsWith("HTTP/1.1 404", await Http("GET /nope HTTP/1.1\r\nHost: x\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 400", await Http("GET /rooms HTTP/1.1\r\nHost: x\r\n\r\n")); // not an upgrade
        Assert.StartsWith("HTTP/1.1 400", await Http(
            "GET /rooms HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: short\r\n\r\n"));
    }

    [Fact]
    public void A_pc_joins_over_ipv6()
    {
        if (!Socket.OSSupportsIPv6)
        {
            return;
        }

        using var lan6 = new LanRoomHost(port: 0, bind: IPAddress.IPv6Loopback);
        Assert.True(lan6.Listening, lan6.Error);
        var host = new RoomClient(lan6.ConnectLocal(), Now, "Host", null, "test", null);
        _clients.Add(host);
        Assert.True(Until(() => host.InRoom, host));
        var found = new LanRoomFound(IPAddress.IPv6Loopback, lan6.Port, host.Code, "Host", 0, 1, "test", DateTime.UtcNow);
        Assert.Equal($"ws://[::1]:{lan6.Port}/rooms", found.Url.ToString());
        var sam = new RoomClient(new WebSocketRoomTransport(found.Url), Now, "Sam", null, "test", host.Code);
        _clients.Add(sam);
        Assert.True(Until(() => sam.InRoom && host.Pcs.Count == 2, host, sam));
    }

    [Fact]
    public void Dispose_closes_the_network_pcs()
    {
        var host = OpenRoom();
        var sam = Guest("Sam", host.Code);
        Assert.True(Until(() => sam.InRoom, host, sam));
        Assert.Equal(1, _lan.Connections);

        _lan.Dispose();
        Assert.False(_lan.Listening);
        Assert.True(Until(() => sam.Closed, sam), "the network PC is told");
        Assert.True(Until(() => _lan.Connections == 0), "every socket closed");
    }

    [Fact]
    public void The_host_leaving_closes_the_network_pcs()
    {
        var host = OpenRoom();
        var sam = Guest("Sam", host.Code);
        Assert.True(Until(() => sam.InRoom, host, sam));
        var closed = new List<RoomEvent>();
        host.Leave();
        var watch = Stopwatch.StartNew();
        while (!sam.Closed && watch.ElapsedMilliseconds < 15000)
        {
            sam.Poll();
            while (sam.TryEvent(out var e))
            {
                closed.Add(e);
            }

            Thread.Sleep(5);
        }

        Assert.Contains(closed, e => e is RoomClosed { Code: "host-left" });
        Assert.True(Until(() => _lan.Connections == 0), "its socket closed");
    }

    // ---- Raw sockets, to see exactly what the host answers -------------------------------------------------

    private static string Hello(string? room) =>
        new JsonObject { ["type"] = "hello", ["name"] = "Raw", ["token"] = null, ["build"] = "test", ["room"] = room }.ToJsonString();

    private static string? Error(List<string> texts) =>
        texts.Select(t => JsonNode.Parse(t)!.AsObject()).Where(o => (string?)o["type"] == "error").Select(o => (string?)o["code"]).LastOrDefault();

    private static async Task<ClientWebSocket> Open(Uri url)
    {
        var ws = new ClientWebSocket();
        using var timeout = new CancellationTokenSource(20_000); // only against a hang: a busy CI PC can take seconds to connect
        await ws.ConnectAsync(url, timeout.Token);
        return ws;
    }

    /// <summary>Sends these messages, then reads everything until the host closes the socket.</summary>
    private static Task<(List<string> Texts, WebSocketCloseStatus? Status)> Raw(Uri url, params string[] messages) => Raw(url, false, messages);

    /// <summary>
    /// Sends these messages, then reads everything until the host closes the socket. With <paramref name="roomFirst"/>,
    /// the rest wait for the room's answer to the first (a hello), so they can't overtake it.
    /// </summary>
    private static async Task<(List<string> Texts, WebSocketCloseStatus? Status)> Raw(Uri url, bool roomFirst, params string[] messages)
    {
        using var ws = await Open(url);
        var inRoom = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reading = ReadToClose(ws, t =>
        {
            if (t.Contains("\"type\":\"room\""))
            {
                inRoom.TrySetResult();
            }
        });
        try
        {
            for (var i = 0; i < messages.Length; i++)
            {
                if (roomFirst && i == 1)
                {
                    await inRoom.Task.WaitAsync(TimeSpan.FromSeconds(20));
                }

                await ws.SendAsync(Encoding.UTF8.GetBytes(messages[i]), WebSocketMessageType.Text, true, default);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException)
        {
            // the host closed it partway, which is what some tests are after
        }

        return await reading;
    }

    private static async Task<(List<string> Texts, WebSocketCloseStatus? Status)> ReadToClose(ClientWebSocket ws, Action<string>? each = null)
    {
        var texts = new List<string>();
        var buffer = new byte[64 * 1024];
        var message = new System.IO.MemoryStream();
        using var timeout = new CancellationTokenSource(20_000);
        while (true)
        {
            var r = await ws.ReceiveAsync(buffer, timeout.Token);
            if (r.MessageType == WebSocketMessageType.Close)
            {
                return (texts, r.CloseStatus);
            }

            message.Write(buffer, 0, r.Count);
            if (r.EndOfMessage)
            {
                texts.Add(Encoding.UTF8.GetString(message.ToArray()));
                each?.Invoke(texts[^1]);
                message.SetLength(0);
            }
        }
    }

    private async Task<string> Http(string request)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, _lan.Port);
        var stream = tcp.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var timeout = new CancellationTokenSource(20_000);
        var buffer = new byte[1024];
        var n = await stream.ReadAsync(buffer, timeout.Token);
        return Encoding.ASCII.GetString(buffer, 0, n);
    }
}
