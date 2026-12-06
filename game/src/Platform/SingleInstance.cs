using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Platform;

/// <summary>
/// One running copy of the game receives riffover:// links. Clicking a link while Riffover is open
/// starts a second copy with the link as its argument; that copy hands the link to the first one over
/// a named pipe and quits, and the first one comes to the front and opens it.
///
/// The pipe is per Windows user (<see cref="PipeOptions.CurrentUserOnly"/> and the user name in its
/// name), and the exchange is tiny and strict:
///   server → client  "RIFFOVER/1 &lt;pid&gt;\n"   (the pid lets the client allow it to take the foreground)
///   client → server  "&lt;link&gt;\n"            (at most <see cref="DeepLink.MaxLength"/> characters)
///   server → client  "OK\n" or "NO\n"
/// The server parses the link again with <see cref="DeepLink.TryParse"/>; anything else is dropped.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    public const string Hello = "RIFFOVER/1";

    private readonly string _pipeName;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<DeepLink> _received = new();
    private bool _warned;

    /// <summary>Pipe instances this copy keeps open at once: one listening while another is being answered.</summary>
    private const int MaxInstances = 4;

    private SingleInstance(string pipeName)
    {
        _pipeName = pipeName;
    }

    /// <summary>The pipe for this Windows user: "riffover-links-&lt;user&gt;".</summary>
    public static string DefaultPipeName()
    {
        var user = Regex.Replace(Environment.UserName ?? "user", "[^A-Za-z0-9_.-]", "_");
        return $"riffover-links-{user}";
    }

    /// <summary>Start listening for links from later copies. Never throws; null when the pipe can't be made.</summary>
    public static SingleInstance? Listen(string? pipeName = null, Action<string>? log = null)
    {
        try
        {
            var s = new SingleInstance(pipeName ?? DefaultPipeName());
            _ = Task.Run(() => s.ServeAsync(log));
            return s;
        }
        catch (Exception ex)
        {
            log?.Invoke($"[link] can't listen for links: {ex.Message}");
            return null;
        }
    }

    /// <summary>A link that arrived from another copy, for the main thread.</summary>
    public bool TryTake(out DeepLink link) => _received.TryDequeue(out link!);

    private async Task ServeAsync(Action<string>? log)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, MaxInstances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try
                {
                    await pipe.WaitForConnectionAsync(_stop.Token);
                }
                catch
                {
                    await pipe.DisposeAsync();
                    throw;
                }

                // Talk to this client on its own; the loop goes straight back to listening.
                _ = TalkAsync(pipe, log);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Another copy already listening (it gets the links until it quits; then this one takes
                // over). Keep going, quietly after the first time.
                if (!_warned)
                {
                    log?.Invoke($"[link] pipe: {ex.Message}");
                    _warned = true;
                }

                try
                {
                    await Task.Delay(ex is IOException ? 2000 : 250, _stop.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>One client: hello, its link, OK or NO. A client that hangs up or sends junk is just dropped.</summary>
    private async Task TalkAsync(NamedPipeServerStream pipe, Action<string>? log)
    {
        await using (pipe)
        {
            try
            {
                using var talk = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                talk.CancelAfter(TimeSpan.FromSeconds(3));
                await WriteLineAsync(pipe, $"{Hello} {Environment.ProcessId}", talk.Token);
                var line = await ReadLineAsync(pipe, DeepLink.MaxLength + 2, talk.Token);
                var ok = DeepLink.TryParse(line, out var link);
                await WriteLineAsync(pipe, ok ? "OK" : "NO", talk.Token);
                if (ok)
                {
                    _received.Enqueue(link);
                }
                else
                {
                    log?.Invoke("[link] ignored an invalid link from another copy");
                }
            }
            catch (Exception)
            {
                // Hung up, too slow, or junk: nothing to do.
            }
        }
    }

    /// <summary>
    /// Hand a link to the copy that's already running. True when it took it (this copy should then quit);
    /// false when no copy is running or it didn't answer in time.
    /// </summary>
    public static bool TrySend(DeepLink link, string? pipeName = null, int timeoutMs = 1500)
    {
        // On the thread pool, never inline: Godot's main thread has a synchronization context, and blocking
        // it on awaits that want to resume there would deadlock.
        var name = pipeName ?? DefaultPipeName();
        using var cts = new CancellationTokenSource(timeoutMs);
        var send = Task.Run(() => SendAsync(link, name, cts.Token));
        try
        {
            if (send.Wait(timeoutMs + 500))
            {
                return send.Result;
            }
        }
        catch (Exception)
        {
            // Falls through to cancel.
        }

        // Given up: cancel before the using disposes the source. Disposing alone stops its timer, and a send
        // that started late would then run on with a token that never cancels and deliver the link after
        // this copy was told nobody took it, so both copies would open it.
        cts.Cancel();
        return false;
    }

    private static async Task<bool> SendAsync(DeepLink link, string pipeName, CancellationToken token)
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using (var connect = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                connect.CancelAfter(500);
                await pipe.ConnectAsync(connect.Token).ConfigureAwait(false);
            }

            var hello = await ReadLineAsync(pipe, 64, token).ConfigureAwait(false);
            if (hello == null || !hello.StartsWith(Hello + " ", StringComparison.Ordinal))
            {
                return false;
            }

            if (int.TryParse(hello[(Hello.Length + 1)..], out var pid) && pid > 0)
            {
                AllowForeground(pid);
            }

            await WriteLineAsync(pipe, link.ToString(), token).ConfigureAwait(false);
            return await ReadLineAsync(pipe, 8, token).ConfigureAwait(false) == "OK";
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static async Task WriteLineAsync(Stream s, string line, CancellationToken token)
    {
        var bytes = Encoding.ASCII.GetBytes(line + "\n");
        await s.WriteAsync(bytes, token).ConfigureAwait(false);
        await s.FlushAsync(token).ConfigureAwait(false);
    }

    /// <summary>One ASCII line, or null on end of stream. Throws when it runs past <paramref name="max"/> bytes.</summary>
    private static async Task<string?> ReadLineAsync(Stream s, int max, CancellationToken token)
    {
        var sb = new StringBuilder();
        var one = new byte[1];
        while (true)
        {
            var n = await s.ReadAsync(one, token).ConfigureAwait(false);
            if (n == 0)
            {
                return sb.Length > 0 ? sb.ToString() : null;
            }

            if (one[0] == (byte)'\n')
            {
                return sb.ToString();
            }

            if (sb.Length >= max)
            {
                throw new InvalidDataException("line too long");
            }

            sb.Append((char)one[0]);
        }
    }

    /// <summary>Lets the running copy bring its window to the front: Windows only lets the process the user just started do that.</summary>
    private static void AllowForeground(int pid)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            AllowSetForegroundWindow(pid);
        }
        catch (Exception)
        {
            // Not fatal: the window just flashes in the taskbar instead.
        }
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);

    public void Dispose()
    {
        _stop.Cancel();
    }
}
