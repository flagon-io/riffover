using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

#if WINDOWS
using NAudio.CoreAudioApi;
using NAudio.Wave;
#endif

namespace Riffover.Audio;

/// <summary>
/// Captures the music app's audio during the learn pass, into memory (mono float samples) for
/// the chart generator. Nothing is written to disk.
/// </summary>
public interface IAudioRecorder : IDisposable
{
    bool IsAvailable { get; }
    bool IsRecording { get; }
    string? LastError { get; }

    /// <summary>What the current/last capture hears, for the debug line (e.g. "&lt;app&gt; only").</summary>
    string Source { get; }

    /// <summary>What the learn screen says it's listening to: the app's name, "all sound" (the whole system), or "" before a capture.</summary>
    string Listening { get; }

    /// <summary>Seconds of audio captured so far.</summary>
    double RecordedSeconds { get; }

    /// <summary>Peak level (0..1) of the most recent buffer, for the learn screen's meter.</summary>
    float Level { get; }

    /// <summary>
    /// Delay between Start() and the first captured buffer. Added to the song position
    /// sampled at Start() so chart times line up with the track.
    /// </summary>
    double StartLatencySec { get; }

    /// <summary>Starts capturing <paramref name="appId"/>'s audio (its media session app id).</summary>
    bool Start(string appId);

    /// <summary>Stops capturing. Safe to call when not recording. Keeps the audio for <see cref="TakeClip"/>.</summary>
    void Stop();

    /// <summary>The captured audio, handed over once (the recorder forgets it). Null if nothing was captured.</summary>
    LearnClip? TakeClip();
}

public static class AudioRecorderFactory
{
    public static IAudioRecorder Create()
    {
        if (!Riffover.Platform.Capabilities.SystemAudio)
        {
            return new NullAudioRecorder();
        }

#if WINDOWS
        if (Riffover.Platform.Capabilities.Actual == Riffover.Platform.OsKind.Windows)
        {
            return new WasapiLoopbackRecorder();
        }
#endif
        if (Riffover.Platform.Capabilities.Actual == Riffover.Platform.OsKind.Linux)
        {
            return PulseRecorder.LibraryPresent
                ? new PulseRecorder()
                : new NullAudioRecorder("Hearing your music app needs libpulse (PulseAudio, or PipeWire's pipewire-pulse), which isn't on this system.");
        }

        if (Riffover.Platform.Capabilities.Actual == Riffover.Platform.OsKind.MacOS)
        {
            if (!OperatingSystem.IsMacOSVersionAtLeast(13))
            {
                return new NullAudioRecorder(MacAudioRecorder.ErrorText("macOS 13"));
            }

            return MacAudioRecorder.HelperPath != null
                ? new MacAudioRecorder()
                : new NullAudioRecorder("This build can't listen to your music app (its listening helper is missing). Get the latest build from riffover.com/download.");
        }

        return new NullAudioRecorder();
    }
}

public sealed class NullAudioRecorder(string? why = null) : IAudioRecorder
{
    public bool IsAvailable => false;
    public bool IsRecording => false;
    public string? LastError => why ?? $"Hearing your music app is coming to {Riffover.Platform.Capabilities.OsName}.";
    public string Source => "none";
    public string Listening => "";
    public double RecordedSeconds => 0;
    public float Level => 0;
    public double StartLatencySec => 0;
    public bool Start(string appId) => false;
    public void Stop() { }
    public LearnClip? TakeClip() => null;
    public void Dispose() { }
}

#if WINDOWS
/// <summary>
/// Captures the now-playing app's audio for the learn pass.
///
/// Preferred: per-process loopback of that app's process tree (Windows 10 2004+), so another
/// app, a browser tab, Discord or game audio can't leak into the chart. Process loopback also
/// delivers silence continuously, so quiet intros don't create gaps. Many players (Electron
/// and Chromium-based ones especially) render audio from a child process, hence
/// IncludeTargetProcessTree on the app's oldest (main) process.
///
/// The process is found from the media session's app id: by exe name for desktop apps, and by
/// package app id for Store apps.
///
/// Fallback: loopback of the default output device (the whole system mix) when the app's
/// process can't be found or process loopback fails to activate.
/// The game aborts the learn pass on pause either way.
/// </summary>
public sealed class WasapiLoopbackRecorder : IAudioRecorder
{
    private readonly object _lock = new();
    private WasapiRecorder? _capture;
    private MonoAccumulator? _audio;
    private long _samples;
    private int _sampleRate;
    private long _startTimestamp;
    private long _firstDataTimestamp;

    public bool IsAvailable => true;
    public bool IsRecording { get; private set; }
    public string? LastError { get; private set; }
    public string Source { get; private set; } = "not started";
    public string Listening { get; private set; } = "";

    private volatile float _level;
    public float Level => _level;

    public double RecordedSeconds =>
        _sampleRate == 0 ? 0 : (double)Interlocked.Read(ref _samples) / _sampleRate;

    public double StartLatencySec
    {
        get
        {
            var first = Interlocked.Read(ref _firstDataTimestamp);
            return first == 0 ? 0 : (first - _startTimestamp) / (double)Stopwatch.Frequency;
        }
    }

    public bool Start(string appId)
    {
        Stop();
        lock (_lock)
        {
            _audio = null;
        }

        try
        {
            _capture = CreateCapture(appId, out var source);
            Source = source;
            Listening = source.EndsWith(" only", StringComparison.Ordinal) ? source[..^" only".Length] : "all sound";
            var format = _capture.WaveFormat;
            var audio = new MonoAccumulator(KindOf(format), format.Channels, format.SampleRate);
            lock (_lock)
            {
                _audio = audio;
                IsRecording = true;
            }

            _sampleRate = format.SampleRate;
            _samples = 0;
            _firstDataTimestamp = 0;
            _capture.DataAvailable += OnDataAvailable;
            _capture.RecordingStopped += OnRecordingStopped;
            _startTimestamp = Stopwatch.GetTimestamp();
            _capture.StartRecording();
            LastError = null;
            return true;
        }
        catch (Exception ex)
        {
            LastError = $"Loopback capture failed: {ex.Message}";
            Stop();
            lock (_lock)
            {
                _audio = null;
            }

            return false;
        }
    }

    private static SampleKind KindOf(WaveFormat format)
    {
        var isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
            || (format is WaveFormatExtensible ext && ext.SubFormat == AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        return (isFloat, format.BitsPerSample) switch
        {
            (true, 32) => SampleKind.Float32,
            (false, 16) => SampleKind.Pcm16,
            (false, 24) => SampleKind.Pcm24,
            (false, 32) => SampleKind.Pcm32,
            _ => throw new NotSupportedException($"Unsupported capture format: {format}"),
        };
    }

    private static WasapiRecorder CreateCapture(string appId, out string source)
    {
        var app = Bridge.PlayerApps.DisplayName(appId);
        if (app.Length == 0)
        {
            app = "the music app";
        }

        var pid = FindAppProcessId(appId);
        if (pid != null)
        {
            try
            {
                // Activation is async (ActivateAudioInterfaceAsync); run it off the main thread
                // so the completion callback never needs the caller's COM apartment.
                var recorder = Task.Run(() => new WasapiRecorderBuilder()
                    .WithProcessLoopback(pid.Value, ProcessLoopbackMode.IncludeTargetProcessTree)
                    .BuildAsync()).GetAwaiter().GetResult();
                source = $"{app} only";
                return recorder;
            }
            catch (Exception ex)
            {
                source = $"whole system ({app}-only capture failed: {ex.Message})";
                return new WasapiRecorderBuilder().WithLoopbackCapture().Build();
            }
        }

        source = $"whole system ({app} process not found)";
        return new WasapiRecorderBuilder().WithLoopbackCapture().Build();
    }

    /// <summary>
    /// The app's main process: its oldest process by exe name, or for Store apps, the oldest
    /// process whose package app id matches. Audio usually comes from its children.
    /// </summary>
    private static uint? FindAppProcessId(string appId)
    {
        foreach (var name in Bridge.PlayerApps.ProcessNames(appId))
        {
            var pid = Oldest(Process.GetProcessesByName(name), _ => true);
            if (pid != null)
            {
                return pid;
            }
        }

        return appId.Contains('!')
            ? Oldest(Process.GetProcesses(), p => string.Equals(AppUserModelIdOf(p.Id), appId, StringComparison.OrdinalIgnoreCase))
            : null;
    }

    private static uint? Oldest(Process[] processes, Func<Process, bool> match)
    {
        try
        {
            return processes
                .Select(p =>
                {
                    try
                    {
                        return match(p) ? (Id: (uint?)p.Id, Started: p.StartTime) : (Id: null, Started: DateTime.MaxValue);
                    }
                    catch (Exception)
                    {
                        return (Id: (uint?)null, Started: DateTime.MaxValue);
                    }
                })
                .Where(p => p.Id != null)
                .OrderBy(p => p.Started)
                .Select(p => p.Id)
                .FirstOrDefault();
        }
        finally
        {
            foreach (var p in processes)
            {
                p.Dispose();
            }
        }
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const int ErrorInsufficientBuffer = 122;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref uint length, char[]? id);

    /// <summary>A packaged process's app id ("Publisher.App_hash!Entry"), or null.</summary>
    private static string? AppUserModelIdOf(int processId)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            uint length = 0;
            if (GetApplicationUserModelId(handle, ref length, null) != ErrorInsufficientBuffer || length == 0)
            {
                return null;
            }

            var buffer = new char[length];
            return GetApplicationUserModelId(handle, ref length, buffer) == 0 ? new string(buffer, 0, (int)length - 1) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private void OnDataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        if (buffer.IsEmpty)
        {
            return;
        }

        lock (_lock)
        {
            if (_audio == null || !IsRecording)
            {
                return;
            }

            if (_firstDataTimestamp == 0)
            {
                Interlocked.Exchange(ref _firstDataTimestamp, Stopwatch.GetTimestamp());
            }

            _audio.Append(buffer);
            _level = _audio.LastPeak;
            Interlocked.Exchange(ref _samples, _audio.Count);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception != null)
        {
            LastError = e.Exception.Message;
        }
    }

    public void Stop()
    {
        var capture = _capture;
        _capture = null;

        // Stop accepting buffers first so any in flight after this point are dropped.
        lock (_lock)
        {
            IsRecording = false;
        }

        if (capture != null)
        {
            capture.DataAvailable -= OnDataAvailable;
            capture.RecordingStopped -= OnRecordingStopped;
            try
            {
                capture.StopRecording();
            }
            catch (Exception)
            {
                // Device may already be gone.
            }

            capture.Dispose();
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
}
#endif
