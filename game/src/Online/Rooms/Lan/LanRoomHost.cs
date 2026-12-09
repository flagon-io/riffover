using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Online.Rooms.Lan;

/// <summary>
/// A room this PC's own game hosts on the local network: one <see cref="LoopbackRelay"/>, served over WebSockets at
/// <c>ws://&lt;this PC&gt;:&lt;port&gt;/rooms</c> so the other PCs on the network join it with an ordinary
/// <see cref="WebSocketRoomTransport"/>, no internet and no account needed. The host's own game doesn't go through a
/// socket: it takes <see cref="ConnectLocal"/> (or <c>Relay.Connect()</c>) and opens the room with a normal hello.
/// PCs from the network may only join the room this host opened (their first message must be a hello with its code),
/// and each of their sockets has the real relay's limits: a size cap, a message rate, text only, and at most
/// <see cref="MaxConnections"/> at once. Listening, reading and writing all happen on background tasks, so nothing
/// the game calls waits on the network. Thread-safe; no Godot.
/// </summary>
public sealed class LanRoomHost : IDisposable
{
    /// <summary>The port tried first, so the address a player might type stays the same; another is taken if it's busy.</summary>
    public const int DefaultPort = 47821;

    /// <summary>The most sockets open from the network at once (connecting ones included).</summary>
    public const int MaxConnections = 16;

    /// <summary>The biggest message a PC may send (the room's own messages stay under about 64 kB).</summary>
    public const int MaxMessageBytes = 256 * 1024;

    /// <summary>Messages a second each socket may send on average, as the relay allows.</summary>
    public const double RatePerSecond = 120;

    /// <summary>How many messages a socket may send at once before the average applies.</summary>
    public const double RateBurst = 240;

    private const int MaxRequestBytes = 8 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(2);

    /// <summary>How long a socket's pump waits for a wake-up before looking for messages anyway (the host's game may use Relay.Connect() directly).</summary>
    private static readonly TimeSpan IdlePoll = TimeSpan.FromMilliseconds(15);

    private readonly TcpListener? _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<Line, byte> _lines = new();
    private volatile string? _roomCode;
    private int _open;
    private volatile bool _disposed;

    /// <param name="relay">The relay to serve; a new one when null (see <see cref="Relay"/>).</param>
    /// <param name="port">The port to try first; when it's taken, any free port. 0 takes any free port straight away.</param>
    /// <param name="bind">The address to listen on: every network by default (tests use loopback).</param>
    public LanRoomHost(LoopbackRelay? relay = null, int port = DefaultPort, IPAddress? bind = null)
    {
        Relay = relay ?? new LoopbackRelay();
        foreach (var p in port == 0 ? new[] { 0 } : new[] { port, 0 })
        {
            var listener = Listener(bind, p);
            try
            {
                listener.Start(MaxConnections);
                _listener = listener;
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                Error = null;
                break;
            }
            catch (SocketException ex)
            {
                listener.Stop();
                Error = $"Couldn't open the room to this network ({ex.SocketErrorCode}).";
            }
        }

        if (_listener != null)
        {
            _ = Task.Run(AcceptLoop);
        }
    }

    /// <summary>
    /// Every network by default, IPv4 and IPv6 on one socket (dual mode) where the OS has IPv6; IPv4 alone otherwise.
    /// </summary>
    private static TcpListener Listener(IPAddress? bind, int port)
    {
        if (bind == null && Socket.OSSupportsIPv6)
        {
            try
            {
                var dual = new TcpListener(IPAddress.IPv6Any, port);
                dual.Server.DualMode = true;
                return dual;
            }
            catch (Exception ex) when (ex is SocketException or NotSupportedException)
            {
                // IPv4 alone
            }
        }

        return new TcpListener(bind ?? IPAddress.Any, port);
    }

    /// <summary>The relay this host serves. The host's own game connects to it with <see cref="ConnectLocal"/>.</summary>
    public LoopbackRelay Relay { get; }

    /// <summary>The port PCs on the network connect to (0 when the room couldn't listen; see <see cref="Error"/>).</summary>
    public int Port { get; }

    /// <summary>Whether PCs on the network can connect.</summary>
    public bool Listening => _listener != null && !_disposed;

    /// <summary>Why the room couldn't be opened to the network, for the player; null when it's listening.</summary>
    public string? Error { get; }

    /// <summary>How many sockets from the network are open now (connecting ones included).</summary>
    public int Connections => Volatile.Read(ref _open);

    /// <summary>
    /// The code of the room this host opened ("K7Q2MX"); PCs from the network may only join that room. It's learned by
    /// itself from the first <c>room</c> message the host's game gets over <see cref="ConnectLocal"/>; a game that uses
    /// <c>Relay.Connect()</c> sets it once its room is open. Until it's known, every join from the network is refused.
    /// </summary>
    public string? RoomCode
    {
        get => _roomCode;
        set => _roomCode = Normalize(value);
    }

    /// <summary>
    /// The host's own game's connection to the relay, without a socket. Prefer it to <c>Relay.Connect()</c>: messages
    /// it sends reach the network PCs straight away, and it tells this host the room's code.
    /// </summary>
    public IRoomTransport ConnectLocal() => new LocalLine(this, Relay.Connect());

    /// <summary>Stops listening and closes every socket from the network (their PCs are told the room went away). Doesn't wait.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _listener?.Stop();
        }
        catch (SocketException)
        {
            // already stopped
        }

        _cts.Cancel();
        foreach (var line in _lines.Keys)
        {
            line.Shutdown();
        }
    }

    /// <summary>A room code as the relay keys it: no dash or spaces, upper case; null when empty.</summary>
    private static string? Normalize(string? code)
    {
        var c = code?.Replace("-", "").Trim().ToUpperInvariant();
        return string.IsNullOrEmpty(c) ? null : c;
    }

    /// <summary>Something reached the relay: every socket's pump looks for messages to pass on now.</summary>
    private void Wake()
    {
        foreach (var line in _lines.Keys)
        {
            line.Wake();
        }
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient tcp;
            try
            {
                tcp = await _listener!.AcceptTcpClientAsync(_cts.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }
            catch (SocketException)
            {
                if (_disposed)
                {
                    return;
                }

                continue; // that one connection failed; keep listening
            }

            if (Interlocked.Increment(ref _open) > MaxConnections)
            {
                Interlocked.Decrement(ref _open);
                _ = Task.Run(() => Refuse(tcp, "503 Service Unavailable"));
                continue;
            }

            _ = Task.Run(() => Serve(tcp));
        }
    }

    private static async Task Refuse(TcpClient tcp, string status)
    {
        using (tcp)
        {
            try
            {
                using var timeout = new CancellationTokenSource(CloseTimeout);
                await WriteStatus(tcp.GetStream(), status, timeout.Token);
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // it's going anyway
            }
        }
    }

    private static Task WriteStatus(Stream stream, string status, CancellationToken ct) =>
        stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), ct).AsTask();

    private async Task Serve(TcpClient tcp)
    {
        try
        {
            using (tcp)
            {
                tcp.NoDelay = true; // snapshots are small and frequent: send each straight away
                var stream = tcp.GetStream();
                if (!await Upgrade(stream))
                {
                    return;
                }

                using var ws = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions
                {
                    IsServer = true,
                    KeepAliveInterval = TimeSpan.FromSeconds(10),
                    KeepAliveTimeout = TimeSpan.FromSeconds(20), // a PC that vanished (unplugged, asleep) goes away instead of hanging on
                });
                var line = new Line(this, ws, Relay.Connect());
                _lines[line] = 0;
                try
                {
                    if (_disposed)
                    {
                        line.Shutdown();
                    }

                    await line.Run();
                }
                finally
                {
                    _lines.TryRemove(line, out _);
                }
            }
        }
        catch (Exception)
        {
            // the connection went (or sent something the socket couldn't take); its PC, if it had joined, is away
        }
        finally
        {
            Interlocked.Decrement(ref _open);
        }
    }

    /// <summary>Reads the HTTP request and answers it: 101 for a WebSocket upgrade to /rooms, 404 or 400 otherwise.</summary>
    private async Task<bool> Upgrade(NetworkStream stream)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        timeout.CancelAfter(RequestTimeout);
        var head = await ReadHead(stream, timeout.Token);
        if (head == null)
        {
            await WriteStatus(stream, "400 Bad Request", timeout.Token);
            return false;
        }

        var lines = head.Split("\r\n");
        var request = lines[0].Split(' ');
        var path = request.Length == 3 ? request[1].Split('?')[0] : "";
        if (request.Length != 3 || request[0] != "GET" || path != "/rooms")
        {
            await WriteStatus(stream, "404 Not Found", timeout.Token);
            return false;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines[1..])
        {
            var colon = line.IndexOf(':');
            if (colon > 0)
            {
                headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }
        }

        var key = headers.GetValueOrDefault("Sec-WebSocket-Key", "");
        if (!headers.GetValueOrDefault("Upgrade", "").Contains("websocket", StringComparison.OrdinalIgnoreCase)
            || !headers.GetValueOrDefault("Connection", "").Contains("upgrade", StringComparison.OrdinalIgnoreCase)
            || headers.GetValueOrDefault("Sec-WebSocket-Version") != "13"
            || !IsWebSocketKey(key))
        {
            await WriteStatus(stream, "400 Bad Request", timeout.Token);
            return false;
        }

        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), timeout.Token);
        return true;
    }

    private static bool IsWebSocketKey(string key)
    {
        Span<byte> bytes = stackalloc byte[24];
        return Convert.TryFromBase64String(key, bytes, out var n) && n == 16;
    }

    /// <summary>
    /// The request up to its blank line, or null when it's too long or the connection closed first. Read a byte at a time,
    /// so nothing after the request (the socket's first frames) is taken from the stream.
    /// </summary>
    private static async Task<string?> ReadHead(NetworkStream stream, CancellationToken ct)
    {
        var head = new byte[MaxRequestBytes];
        var n = 0;
        while (n < head.Length)
        {
            if (await stream.ReadAsync(head.AsMemory(n, 1), ct) == 0)
            {
                return null;
            }

            n++;
            if (n >= 4 && head[n - 4] == '\r' && head[n - 3] == '\n' && head[n - 2] == '\r' && head[n - 1] == '\n')
            {
                return Encoding.ASCII.GetString(head, 0, n - 4);
            }
        }

        return null;
    }

    /// <summary>The host's own game's connection: the relay's, telling the host when it sends and what its room's code is.</summary>
    private sealed class LocalLine : IRoomTransport
    {
        private readonly LanRoomHost _host;
        private readonly IRoomTransport _inner;

        public LocalLine(LanRoomHost host, IRoomTransport inner) => (_host, _inner) = (host, inner);

        public RoomTransportState State => _inner.State;

        public string? CloseReason => _inner.CloseReason;

        public void Send(string text)
        {
            _inner.Send(text);
            _host.Wake();
        }

        public bool TryReceive(out string text)
        {
            if (!_inner.TryReceive(out text))
            {
                return false;
            }

            if (_host._roomCode == null && text.StartsWith("{\"type\":\"room\"", StringComparison.Ordinal))
            {
                try
                {
                    _host.RoomCode = (string?)(JsonNode.Parse(text) as JsonObject)?["code"];
                }
                catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
                {
                    // not the room message after all
                }
            }

            return true;
        }

        public void Close()
        {
            _inner.Close();
            _host.Wake(); // the network PCs hear the host went away
        }

        public void Dispose() => Close();
    }

    /// <summary>One socket from the network, bridged to its own connection to the relay.</summary>
    private sealed class Line
    {
        private readonly LanRoomHost _host;
        private readonly WebSocket _ws;
        private readonly IRoomTransport _transport;
        private readonly CancellationTokenSource _cts = new();
        private readonly SemaphoreSlim _wake = new(0, 1);
        private readonly ConcurrentQueue<string> _own = new();
        private double _tokens = RateBurst;
        private long _tokensAt = Environment.TickCount64;
        private bool _joined;
        private volatile bool _refused;
        private volatile bool _peerDone;
        private volatile bool _shutdown;
        private WebSocketCloseStatus _closeStatus = WebSocketCloseStatus.NormalClosure;
        private string _closeText = "";

        public Line(LanRoomHost host, WebSocket ws, IRoomTransport transport) => (_host, _ws, _transport) = (host, ws, transport);

        public void Wake()
        {
            try
            {
                if (_wake.CurrentCount == 0)
                {
                    _wake.Release();
                }
            }
            catch (SemaphoreFullException)
            {
                // already awake
            }
        }

        /// <summary>The host is closing: tell this PC the room went away, and cut it off if it doesn't go quickly.</summary>
        public void Shutdown()
        {
            _shutdown = true;
            Wake();
            _cts.CancelAfter(CloseTimeout + CloseTimeout);
        }

        public async Task Run()
        {
            var receiving = Task.Run(ReceiveLoop);
            try
            {
                await SendLoop();
                await CloseSocket(receiving);
            }
            finally
            {
                _cts.Cancel();
                try
                {
                    await receiving;
                }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException)
                {
                    // gone
                }

                if (_joined && _refused)
                {
                    _transport.Send("{\"type\":\"bye\"}"); // closed for breaking the limits: it leaves, as the relay's own errors do
                }

                _transport.Close(); // gone without a goodbye: its place is kept a while (nothing when the relay closed it already)
                _host.Wake(); // _cts is left to the collector: the host's Dispose may still reach for it (it's cancelled, so it holds no timer)
            }
        }

        private async Task SendLoop()
        {
            while (true)
            {
                var relayClosed = _transport.State == RoomTransportState.Closed; // read first: anything it said before closing is queued already
                while (_own.TryDequeue(out var mine))
                {
                    await Send(mine);
                }

                while (!_refused && _transport.TryReceive(out var text))
                {
                    await Send(text);
                }

                if (_refused || _peerDone || _shutdown)
                {
                    while (_own.TryDequeue(out var mine))
                    {
                        await Send(mine); // the error that refused it, if it came while relay messages went out
                    }

                    if (_shutdown && !_refused)
                    {
                        (_closeStatus, _closeText) = (WebSocketCloseStatus.EndpointUnavailable, "The host closed the room.");
                    }

                    return;
                }

                if (relayClosed)
                {
                    _closeText = _transport.CloseReason ?? "";
                    return;
                }

                await _wake.WaitAsync(IdlePoll, _cts.Token);
            }
        }

        private Task Send(string text) => _ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, _cts.Token);

        /// <summary>Says goodbye on the socket and gives the PC a moment to answer, so what was sent last arrives.</summary>
        private async Task CloseSocket(Task receiving)
        {
            if (_ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                timeout.CancelAfter(CloseTimeout);
                await _ws.CloseOutputAsync(_closeStatus, _closeText, timeout.Token);
            }

            await Task.WhenAny(receiving, Task.Delay(CloseTimeout, _cts.Token).ContinueWith(_ => { }, TaskScheduler.Default));
        }

        private async Task ReceiveLoop()
        {
            var buffer = new byte[16 * 1024];
            var message = new MemoryStream();
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    var r = await _ws.ReceiveAsync(buffer, _cts.Token);
                    if (r.MessageType == WebSocketMessageType.Close)
                    {
                        return;
                    }

                    if (_refused)
                    {
                        continue; // it's being closed: what else it sends is dropped
                    }

                    if (r.MessageType == WebSocketMessageType.Binary)
                    {
                        Refuse("bad-message", "Messages are JSON text.", WebSocketCloseStatus.InvalidMessageType);
                        continue;
                    }

                    if (message.Length + r.Count > MaxMessageBytes)
                    {
                        Refuse("bad-message", "That message is too big.", WebSocketCloseStatus.MessageTooBig);
                        continue;
                    }

                    message.Write(buffer, 0, r.Count);
                    if (r.EndOfMessage)
                    {
                        var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                        message.SetLength(0);
                        Admit(text);
                    }
                }
            }
            finally
            {
                _peerDone = true;
                Wake();
            }
        }

        /// <summary>A whole message from the PC: within the rate, and (first) a hello for this host's room, it goes to the relay.</summary>
        private void Admit(string text)
        {
            var now = Environment.TickCount64;
            _tokens = Math.Min(RateBurst, _tokens + (now - _tokensAt) * RatePerSecond / 1000);
            _tokensAt = now;
            if (_tokens < 1)
            {
                Refuse("rate", "Too many messages.", WebSocketCloseStatus.PolicyViolation);
                return;
            }

            _tokens--;
            if (!_joined)
            {
                if (!JoinsThisRoom(text))
                {
                    Refuse("not-found", "There's no room with that code.", WebSocketCloseStatus.PolicyViolation);
                    return;
                }

                _joined = true;
            }

            _transport.Send(text);
            _host.Wake();
        }

        /// <summary>Whether a first message is a hello for the room this host opened (a rejoin with its code included).</summary>
        private bool JoinsThisRoom(string text)
        {
            var code = _host._roomCode;
            if (code == null)
            {
                return false;
            }

            try
            {
                return JsonNode.Parse(text) is JsonObject msg
                    && msg["type"] is JsonValue type && type.TryGetValue<string>(out var t) && t == "hello"
                    && msg["room"] is JsonValue room && room.TryGetValue<string>(out var r) && Normalize(r) == code;
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
            {
                return false;
            }
        }

        private void Refuse(string code, string message, WebSocketCloseStatus status)
        {
            if (_refused)
            {
                return;
            }

            _own.Enqueue(new JsonObject { ["type"] = "error", ["code"] = code, ["message"] = message }.ToJsonString());
            (_closeStatus, _closeText) = (status, message);
            _refused = true;
            Wake();
        }
    }
}
