using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Riffover.Online.Rooms;

public enum RoomTransportState
{
    Connecting,
    Open,
    Closed,
}

/// <summary>
/// One PC's connection to the relay: text messages in and out. Neither call waits: sending queues the
/// message and receiving takes what has arrived, so the game loop never waits on the network.
/// </summary>
public interface IRoomTransport : IDisposable
{
    RoomTransportState State { get; }

    /// <summary>Why it closed, for the player (null while open, or when it closed cleanly).</summary>
    string? CloseReason { get; }

    void Send(string text);

    bool TryReceive(out string text);

    void Close();
}

/// <summary>
/// The relay over a WebSocket (System.Net.WebSockets, so no Godot): connecting, sending and receiving
/// happen on background tasks, and the game polls <see cref="TryReceive"/>.
/// </summary>
public sealed class WebSocketRoomTransport : IRoomTransport
{
    private readonly ClientWebSocket _socket = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Channel<string> _outbox = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ConcurrentQueue<string> _inbox = new();
    private volatile RoomTransportState _state = RoomTransportState.Connecting;
    private volatile string? _closeReason;
    private volatile bool _closing;

    public WebSocketRoomTransport(Uri relay)
    {
        _socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
        _ = Task.Run(() => Run(relay));
    }

    public RoomTransportState State => _state;

    public string? CloseReason => _closeReason;

    public void Send(string text) => _outbox.Writer.TryWrite(text);

    public bool TryReceive(out string text) => _inbox.TryDequeue(out text!);

    public void Close()
    {
        _closing = true;
        _outbox.Writer.TryComplete();
        _cts.CancelAfter(TimeSpan.FromSeconds(1)); // let a last message (bye) go
    }

    public void Dispose()
    {
        Close();
    }

    private async Task Run(Uri relay)
    {
        try
        {
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            connect.CancelAfter(TimeSpan.FromSeconds(8));
            await _socket.ConnectAsync(relay, connect.Token);
            _state = RoomTransportState.Open;
            await Task.WhenAny(SendLoop(), ReceiveLoop()); // either end closing ends both
            _cts.Cancel();
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or System.Net.Http.HttpRequestException)
        {
            if (_state == RoomTransportState.Connecting)
            {
                _closeReason = "Couldn't reach the Riffover room service.";
            }
        }
        finally
        {
            if (_closeReason == null && !_closing)
            {
                _closeReason = _state == RoomTransportState.Connecting ? "Couldn't reach the Riffover room service." : "Lost the connection to the room.";
            }

            _state = RoomTransportState.Closed;
            _socket.Dispose();
        }
    }

    private async Task SendLoop()
    {
        await foreach (var text in _outbox.Reader.ReadAllAsync(_cts.Token))
        {
            await _socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, _cts.Token);
        }

        if (_socket.State == WebSocketState.Open)
        {
            await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        }
    }

    private async Task ReceiveLoop()
    {
        var buffer = new byte[16 * 1024];
        var message = new System.IO.MemoryStream();
        while (!_cts.IsCancellationRequested)
        {
            var r = await _socket.ReceiveAsync(buffer, _cts.Token);
            if (r.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            message.Write(buffer, 0, r.Count);
            if (r.EndOfMessage)
            {
                _inbox.Enqueue(Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length));
                message.SetLength(0);
            }
        }
    }
}
