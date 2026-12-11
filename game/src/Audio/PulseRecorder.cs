using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Riffover.Audio;

/// <summary>
/// Captures the music app's audio on Linux for AUTO CHART's listen, through libpulse: the sound client library on
/// PulseAudio desktops and on PipeWire ones (pipewire-pulse speaks the same protocol), so one implementation covers both.
///
/// Preferred: only the player's own stream (a record stream on its sink input, <c>pa_stream_set_monitor_stream</c>), so
/// other apps, notifications and the game can't leak into the chart. The stream is the one whose process is the
/// player's (the process that owns its MPRIS name, or one of its children: browsers play from a child) or, failing that,
/// whose app name or binary matches the player's. Fallback: everything the default output plays (its monitor), as the
/// Windows recorder falls back to the whole system mix.
///
/// libpulse calls back on its own thread; samples go into a <see cref="MonoAccumulator"/> under a lock. Nothing is
/// written to disk.
/// </summary>
public sealed class PulseRecorder : IAudioRecorder
{
    private const int Rate = 44100;
    private const int Channels = 2;

    private readonly object _lock = new();
    private MonoAccumulator? _audio;
    private IntPtr _loop, _context, _stream;
    private long _samples;
    private long _startTimestamp;
    private long _firstDataTimestamp;
    private volatile float _level;

    // libpulse keeps these function pointers: the delegates live as long as the recorder.
    private readonly Pa.ContextNotify _onContext;
    private readonly Pa.StreamNotify _onStreamState;
    private readonly Pa.StreamRequest _onRead;
    private readonly Pa.SinkInputInfoCb _onSinkInput;
    private readonly List<SinkInput> _found = new();

    public PulseRecorder()
    {
        _onContext = (_, _) => Pa.pa_threaded_mainloop_signal(_loop, 0);
        _onStreamState = (_, _) => Pa.pa_threaded_mainloop_signal(_loop, 0);
        _onRead = OnRead;
        _onSinkInput = OnSinkInput;
    }

    /// <summary>Whether libpulse is on this system at all.</summary>
    public static bool LibraryPresent
    {
        get
        {
            try
            {
                return NativeLibrary.TryLoad("libpulse.so.0", out var h) && FreeTrue(h);
            }
            catch (Exception)
            {
                return false;
            }

            static bool FreeTrue(IntPtr h)
            {
                NativeLibrary.Free(h);
                return true;
            }
        }
    }

    public bool IsAvailable => LibraryPresent;
    public bool IsRecording { get; private set; }
    public string? LastError { get; private set; }
    public string Source { get; private set; } = "not started";
    public string Listening { get; private set; } = "";
    public float Level => _level;
    public double RecordedSeconds => (double)Interlocked.Read(ref _samples) / Rate;

    public double StartLatencySec
    {
        get
        {
            var first = Interlocked.Read(ref _firstDataTimestamp);
            return first == 0 ? 0 : (first - _startTimestamp) / (double)Stopwatch.Frequency;
        }
    }

    /// <summary>One stream playing on the sound server: its index, and who's playing it.</summary>
    public sealed record SinkInput(uint Index, int Pid, string AppName, string Binary, string AppId, bool Corked);

    public bool Start(string appId)
    {
        Stop();
        try
        {
            Connect();
            var app = Bridge.PlayerApps.DisplayName(appId);
            if (app.Length == 0)
            {
                app = "the music app";
            }

            var target = FindStream(appId);
            Source = target != null ? $"{app} only" : $"whole system ({app}'s sound stream not found)";
            Listening = target != null ? app : "all sound";
            OpenStream(target?.Index);
            LastError = null;
            return true;
        }
        catch (Exception ex)
        {
            LastError = $"Couldn't listen to the music app: {ex.Message}";
            Stop();
            return false;
        }
    }

    /// <summary>The player's own stream, by its process (or a child), else by name. Null when there's none to single out.</summary>
    private SinkInput? FindStream(string appId)
    {
        var inputs = ListSinkInputs();
        var pids = Bridge.MprisMediaBridge.ProcessOf(appId) is { } pid ? ProcessTree(pid) : new HashSet<int>();
        var identity = Bridge.PlayerApps.DisplayName(appId);
        return Pick(inputs, pids, appId, identity);
    }

    /// <summary>
    /// Which stream is the player's: one from its processes, else one whose app name, binary or app id matches its MPRIS id
    /// or name ("spotify" and "Spotify", "firefox" and "Firefox"). A playing stream before a paused one. Null for none.
    /// </summary>
    public static SinkInput? Pick(IReadOnlyList<SinkInput> inputs, IReadOnlySet<int> pids, string appId, string identity)
    {
        bool NameMatch(SinkInput s)
        {
            foreach (var want in new[] { appId, identity }.Where(w => w.Length >= 3))
            {
                foreach (var have in new[] { s.AppName, s.Binary, s.AppId })
                {
                    if (have.Length > 0 && (have.Equals(want, StringComparison.OrdinalIgnoreCase)
                        || have.Contains(want, StringComparison.OrdinalIgnoreCase) || want.Contains(have, StringComparison.OrdinalIgnoreCase) && have.Length >= 4))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        var byPid = inputs.Where(s => s.Pid > 0 && pids.Contains(s.Pid)).OrderBy(s => s.Corked).FirstOrDefault();
        return byPid ?? inputs.Where(NameMatch).OrderBy(s => s.Corked).FirstOrDefault();
    }

    /// <summary>A process and its descendants, from /proc.</summary>
    private static HashSet<int> ProcessTree(int root)
    {
        var parents = new Dictionary<int, int>();
        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/proc"))
            {
                if (!int.TryParse(Path.GetFileName(dir), out var pid))
                {
                    continue;
                }

                try
                {
                    // "pid (comm) state ppid ...": comm may hold spaces and parentheses, so read after the last ')'.
                    var stat = File.ReadAllText(Path.Combine(dir, "stat"));
                    var fields = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
                    parents[pid] = int.Parse(fields[1], System.Globalization.CultureInfo.InvariantCulture);
                }
                catch (Exception)
                {
                    // Gone, or not ours to read.
                }
            }
        }
        catch (Exception)
        {
            // No /proc: just the process itself.
        }

        var tree = new HashSet<int> { root };
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var (pid, ppid) in parents)
            {
                if (tree.Contains(ppid) && tree.Add(pid))
                {
                    grew = true;
                }
            }
        }

        return tree;
    }

    // ---- libpulse ---------------------------------------------------------------------------------------------------

    private void Connect()
    {
        _loop = Pa.pa_threaded_mainloop_new();
        if (_loop == IntPtr.Zero)
        {
            throw new InvalidOperationException("libpulse couldn't start");
        }

        _context = Pa.pa_context_new(Pa.pa_threaded_mainloop_get_api(_loop), "Riffover");
        Pa.pa_context_set_state_callback(_context, _onContext, IntPtr.Zero);
        if (Pa.pa_context_connect(_context, null, 0, IntPtr.Zero) < 0 || Pa.pa_threaded_mainloop_start(_loop) < 0)
        {
            throw new InvalidOperationException(ContextError("no sound server"));
        }

        Pa.pa_threaded_mainloop_lock(_loop);
        try
        {
            while (true)
            {
                var state = Pa.pa_context_get_state(_context);
                if (state == Pa.ContextReady)
                {
                    break;
                }

                if (state is Pa.ContextFailed or Pa.ContextTerminated)
                {
                    throw new InvalidOperationException(ContextError("couldn't connect to the sound server"));
                }

                Pa.pa_threaded_mainloop_wait(_loop);
            }
        }
        finally
        {
            Pa.pa_threaded_mainloop_unlock(_loop);
        }
    }

    private List<SinkInput> ListSinkInputs()
    {
        Pa.pa_threaded_mainloop_lock(_loop);
        try
        {
            _found.Clear();
            var op = Pa.pa_context_get_sink_input_info_list(_context, _onSinkInput, IntPtr.Zero);
            if (op == IntPtr.Zero)
            {
                return new List<SinkInput>();
            }

            while (Pa.pa_operation_get_state(op) == Pa.OperationRunning)
            {
                Pa.pa_threaded_mainloop_wait(_loop);
            }

            Pa.pa_operation_unref(op);
            return _found.ToList();
        }
        finally
        {
            Pa.pa_threaded_mainloop_unlock(_loop);
        }
    }

    private void OnSinkInput(IntPtr context, IntPtr info, int eol, IntPtr userdata)
    {
        if (eol != 0 || info == IntPtr.Zero)
        {
            Pa.pa_threaded_mainloop_signal(_loop, 0);
            return;
        }

        var props = Marshal.ReadIntPtr(info, Pa.SinkInputProplist);
        string Prop(string key) => props == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(Pa.pa_proplist_gets(props, key)) ?? "";
        _found.Add(new SinkInput(
            Index: (uint)Marshal.ReadInt32(info, Pa.SinkInputIndex),
            Pid: int.TryParse(Prop("application.process.id"), out var pid) ? pid : 0,
            AppName: Prop("application.name"),
            Binary: Prop("application.process.binary"),
            AppId: Prop("pipewire.access.portal.app_id") is { Length: > 0 } portal ? portal : Prop("application.id"),
            Corked: Marshal.ReadInt32(info, Pa.SinkInputCorked) != 0));
    }

    private void OpenStream(uint? sinkInput)
    {
        lock (_lock)
        {
            _audio = new MonoAccumulator(SampleKind.Float32, Channels, Rate);
            IsRecording = true;
        }

        Interlocked.Exchange(ref _samples, 0);
        Interlocked.Exchange(ref _firstDataTimestamp, 0);
        Pa.pa_threaded_mainloop_lock(_loop);
        try
        {
            var spec = new Pa.SampleSpec { Format = Pa.SampleFloat32Le, Rate = Rate, Channels = Channels };
            _stream = Pa.pa_stream_new(_context, "AUTO CHART listen", ref spec, IntPtr.Zero);
            if (_stream == IntPtr.Zero)
            {
                throw new InvalidOperationException(ContextError("couldn't open a recording stream"));
            }

            if (sinkInput is { } index && Pa.pa_stream_set_monitor_stream(_stream, index) < 0)
            {
                throw new InvalidOperationException(ContextError("couldn't follow the player's stream"));
            }

            Pa.pa_stream_set_state_callback(_stream, _onStreamState, IntPtr.Zero);
            Pa.pa_stream_set_read_callback(_stream, _onRead, IntPtr.Zero);
            var fragment = (uint)(Rate * Channels * sizeof(float) / 40); // 25 ms pieces
            var attr = new Pa.BufferAttr { MaxLength = uint.MaxValue, TLength = uint.MaxValue, PreBuf = uint.MaxValue, MinReq = uint.MaxValue, FragSize = fragment };
            // A monitor stream records from the sink its input plays on (no device needed); otherwise the default output's monitor.
            var device = sinkInput != null ? null : "@DEFAULT_MONITOR@";
            _startTimestamp = Stopwatch.GetTimestamp();
            if (Pa.pa_stream_connect_record(_stream, device, ref attr, Pa.StreamAdjustLatency | Pa.StreamDontMove) < 0)
            {
                throw new InvalidOperationException(ContextError("couldn't start recording"));
            }

            while (true)
            {
                var state = Pa.pa_stream_get_state(_stream);
                if (state == Pa.StreamReady)
                {
                    break;
                }

                if (state is Pa.StreamFailed or Pa.StreamTerminated)
                {
                    throw new InvalidOperationException(ContextError("the recording stream failed"));
                }

                Pa.pa_threaded_mainloop_wait(_loop);
            }
        }
        finally
        {
            Pa.pa_threaded_mainloop_unlock(_loop);
        }
    }

    private void OnRead(IntPtr stream, UIntPtr length, IntPtr userdata)
    {
        while ((ulong)Pa.pa_stream_readable_size(stream) is > 0 and < ulong.MaxValue)
        {
            if (Pa.pa_stream_peek(stream, out var data, out var bytes) < 0)
            {
                return;
            }

            var n = (int)bytes;
            if (n == 0)
            {
                return; // nothing queued
            }

            if (data != IntPtr.Zero)
            {
                unsafe
                {
                    Append(new ReadOnlySpan<byte>((void*)data, n));
                }
            }
            else
            {
                AppendSilence(n); // a hole in the stream: keep time with silence
            }

            Pa.pa_stream_drop(stream);
        }
    }

    private void Append(ReadOnlySpan<byte> bytes)
    {
        lock (_lock)
        {
            if (_audio == null || !IsRecording)
            {
                return;
            }

            if (Interlocked.Read(ref _firstDataTimestamp) == 0)
            {
                Interlocked.Exchange(ref _firstDataTimestamp, Stopwatch.GetTimestamp());
            }

            _audio.Append(bytes);
            _level = _audio.LastPeak;
            Interlocked.Exchange(ref _samples, _audio.Count);
        }
    }

    private void AppendSilence(int bytes)
    {
        var zeros = new byte[Math.Min(bytes, 1 << 20)];
        for (var left = bytes; left > 0; left -= zeros.Length)
        {
            Append(zeros.AsSpan(0, Math.Min(left, zeros.Length)));
        }
    }

    private string ContextError(string what)
    {
        if (_context == IntPtr.Zero)
        {
            return what;
        }

        var text = Marshal.PtrToStringUTF8(Pa.pa_strerror(Pa.pa_context_errno(_context)));
        return string.IsNullOrEmpty(text) ? what : $"{what} ({text})";
    }

    public void Stop()
    {
        lock (_lock)
        {
            IsRecording = false;
        }

        if (_loop != IntPtr.Zero)
        {
            Pa.pa_threaded_mainloop_lock(_loop);
            if (_stream != IntPtr.Zero)
            {
                Pa.pa_stream_set_read_callback(_stream, null, IntPtr.Zero);
                Pa.pa_stream_set_state_callback(_stream, null, IntPtr.Zero);
                Pa.pa_stream_disconnect(_stream);
                Pa.pa_stream_unref(_stream);
                _stream = IntPtr.Zero;
            }

            if (_context != IntPtr.Zero)
            {
                Pa.pa_context_set_state_callback(_context, null, IntPtr.Zero);
                Pa.pa_context_disconnect(_context);
                Pa.pa_context_unref(_context);
                _context = IntPtr.Zero;
            }

            Pa.pa_threaded_mainloop_unlock(_loop);
            Pa.pa_threaded_mainloop_stop(_loop);
            Pa.pa_threaded_mainloop_free(_loop);
            _loop = IntPtr.Zero;
        }

        _level = 0;
    }

    public LearnClip? TakeClip()
    {
        lock (_lock)
        {
            var audio = _audio;
            _audio = null;
            return audio is { Count: > 0 } ? audio.ToClip() : null;
        }
    }

    public void Dispose()
    {
        Stop();
        lock (_lock)
        {
            _audio = null;
        }
    }

    /// <summary>The parts of libpulse's C API the recorder uses (pulse/thread-mainloop.h, context.h, introspect.h, stream.h).</summary>
    private static class Pa
    {
        private const string Lib = "libpulse.so.0";

        public const int ContextReady = 4, ContextFailed = 5, ContextTerminated = 6;
        public const int StreamReady = 2, StreamFailed = 3, StreamTerminated = 4;
        public const int OperationRunning = 0;
        public const int SampleFloat32Le = 5;
        public const int StreamDontMove = 0x0200, StreamAdjustLatency = 0x2000;

        // pa_sink_input_info on 64-bit Linux: index (0), name, owner_module, client, sink, sample_spec (28, 12 bytes),
        // channel_map (40, 132), volume (172, 132), buffer_usec (304), sink_usec, resample_method, driver, mute (336),
        // proplist (344), corked (352).
        public const int SinkInputIndex = 0, SinkInputProplist = 344, SinkInputCorked = 352;

        [StructLayout(LayoutKind.Sequential)]
        public struct SampleSpec
        {
            public int Format;
            public uint Rate;
            public byte Channels;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BufferAttr
        {
            public uint MaxLength, TLength, PreBuf, MinReq, FragSize;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void ContextNotify(IntPtr context, IntPtr userdata);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void StreamNotify(IntPtr stream, IntPtr userdata);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void StreamRequest(IntPtr stream, UIntPtr nbytes, IntPtr userdata);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void SinkInputInfoCb(IntPtr context, IntPtr info, int eol, IntPtr userdata);

        [DllImport(Lib)] public static extern IntPtr pa_threaded_mainloop_new();
        [DllImport(Lib)] public static extern int pa_threaded_mainloop_start(IntPtr m);
        [DllImport(Lib)] public static extern void pa_threaded_mainloop_stop(IntPtr m);
        [DllImport(Lib)] public static extern void pa_threaded_mainloop_free(IntPtr m);
        [DllImport(Lib)] public static extern void pa_threaded_mainloop_lock(IntPtr m);
        [DllImport(Lib)] public static extern void pa_threaded_mainloop_unlock(IntPtr m);
        [DllImport(Lib)] public static extern void pa_threaded_mainloop_wait(IntPtr m);
        [DllImport(Lib)] public static extern void pa_threaded_mainloop_signal(IntPtr m, int waitForAccept);
        [DllImport(Lib)] public static extern IntPtr pa_threaded_mainloop_get_api(IntPtr m);

        [DllImport(Lib)] public static extern IntPtr pa_context_new(IntPtr api, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport(Lib)] public static extern void pa_context_set_state_callback(IntPtr c, ContextNotify? cb, IntPtr userdata);
        [DllImport(Lib)] public static extern int pa_context_connect(IntPtr c, [MarshalAs(UnmanagedType.LPUTF8Str)] string? server, int flags, IntPtr api);
        [DllImport(Lib)] public static extern int pa_context_get_state(IntPtr c);
        [DllImport(Lib)] public static extern void pa_context_disconnect(IntPtr c);
        [DllImport(Lib)] public static extern void pa_context_unref(IntPtr c);
        [DllImport(Lib)] public static extern int pa_context_errno(IntPtr c);
        [DllImport(Lib)] public static extern IntPtr pa_strerror(int error);
        [DllImport(Lib)] public static extern IntPtr pa_context_get_sink_input_info_list(IntPtr c, SinkInputInfoCb cb, IntPtr userdata);
        [DllImport(Lib)] public static extern int pa_operation_get_state(IntPtr o);
        [DllImport(Lib)] public static extern void pa_operation_unref(IntPtr o);
        [DllImport(Lib)] public static extern IntPtr pa_proplist_gets(IntPtr p, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);

        [DllImport(Lib)] public static extern IntPtr pa_stream_new(IntPtr c, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, ref SampleSpec ss, IntPtr map);
        [DllImport(Lib)] public static extern int pa_stream_set_monitor_stream(IntPtr s, uint sinkInputIndex);
        [DllImport(Lib)] public static extern void pa_stream_set_state_callback(IntPtr s, StreamNotify? cb, IntPtr userdata);
        [DllImport(Lib)] public static extern void pa_stream_set_read_callback(IntPtr s, StreamRequest? cb, IntPtr userdata);
        [DllImport(Lib)] public static extern int pa_stream_connect_record(IntPtr s, [MarshalAs(UnmanagedType.LPUTF8Str)] string? dev, ref BufferAttr attr, int flags);
        [DllImport(Lib)] public static extern int pa_stream_get_state(IntPtr s);
        [DllImport(Lib)] public static extern UIntPtr pa_stream_readable_size(IntPtr s);
        [DllImport(Lib)] public static extern int pa_stream_peek(IntPtr s, out IntPtr data, out UIntPtr nbytes);
        [DllImport(Lib)] public static extern int pa_stream_drop(IntPtr s);
        [DllImport(Lib)] public static extern int pa_stream_disconnect(IntPtr s);
        [DllImport(Lib)] public static extern void pa_stream_unref(IntPtr s);
    }
}
