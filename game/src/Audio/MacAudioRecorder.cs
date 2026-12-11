using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Riffover.Audio;

/// <summary>
/// Captures the music app's audio on macOS for AUTO CHART's listen, through <c>riffover-listen</c>: a small helper in the
/// app bundle (tools/macos-listen, built by the dev build on a Mac) that records with ScreenCaptureKit (macOS 13 or later)
/// and writes 48 kHz stereo float32 to its output. ScreenCaptureKit needs the player's OK once: System Settings → Privacy
/// &amp; Security → Screen &amp; System Audio Recording → Riffover. Nothing is written to disk.
///
/// Preferred: only the player's own audio (the helper captures that one app). Fallback: everything playing except
/// Riffover, as the other recorders fall back to the whole system mix.
/// </summary>
public sealed class MacAudioRecorder : IAudioRecorder
{
    private const int Rate = 48000;
    private const int Channels = 2;
    private const int FrameBytes = Channels * sizeof(float);
    private const string HelperName = "riffover-listen";

    private readonly object _lock = new();
    private MonoAccumulator? _audio;
    private Process? _helper;
    private Thread? _reader;
    private long _samples;
    private long _startTimestamp;
    private long _firstDataTimestamp;
    private volatile float _level;
    private volatile string? _error;

    /// <summary>The helper next to the game's executable (Riffover.app/Contents/MacOS), or null when this build has none.</summary>
    public static string? HelperPath
    {
        get
        {
            var dir = Path.GetDirectoryName(Environment.ProcessPath ?? "");
            var path = string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, HelperName);
            return path != null && File.Exists(path) ? path : null;
        }
    }

    public bool IsAvailable => HelperPath != null;
    public bool IsRecording { get; private set; }
    public string? LastError => _error;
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

    public bool Start(string appId)
    {
        Stop();
        var helper = HelperPath;
        if (helper == null)
        {
            _error = "This build can't listen to your music app (its listening helper is missing). Get the latest build from riffover.com/download.";
            return false;
        }

        var app = Bridge.PlayerApps.DisplayName(appId);
        if (app.Length == 0)
        {
            app = "the music app";
        }

        var psi = new ProcessStartInfo(helper)
        {
            RedirectStandardInput = true, // the helper stops when this closes, so it never outlives the game
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (!string.IsNullOrWhiteSpace(appId))
        {
            psi.ArgumentList.Add("--bundle");
            psi.ArgumentList.Add(appId);
        }

        if (Bridge.MacMediaBridge.ProcessOf(appId) is { } pid)
        {
            psi.ArgumentList.Add("--pid");
            psi.ArgumentList.Add(pid.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        lock (_lock)
        {
            _audio = new MonoAccumulator(SampleKind.Float32, Channels, Rate);
            IsRecording = true;
        }

        Interlocked.Exchange(ref _samples, 0);
        Interlocked.Exchange(ref _firstDataTimestamp, 0);
        _error = null;
        var ready = new ManualResetEventSlim();
        string? failure = null;
        try
        {
            _startTimestamp = Stopwatch.GetTimestamp();
            var process = Process.Start(psi) ?? throw new InvalidOperationException("the listening helper didn't start");
            _helper = process;
            process.ErrorDataReceived += (_, e) =>
            {
                var line = e.Data?.Trim();
                if (string.IsNullOrEmpty(line))
                {
                    return;
                }

                if (line.StartsWith("source app ", StringComparison.Ordinal))
                {
                    Source = $"{app} only";
                    Listening = app;
                }
                else if (line.StartsWith("source system", StringComparison.Ordinal))
                {
                    Source = $"whole system ({app}'s audio not found)";
                    Listening = "all sound";
                }
                else if (line == "started")
                {
                    ready.Set();
                }
                else if (line.StartsWith("error ", StringComparison.Ordinal))
                {
                    failure = ErrorText(line["error ".Length..]);
                    _error = failure;
                    ready.Set();
                }
            };
            process.BeginErrorReadLine();
            _reader = new Thread(() => Read(process.StandardOutput.BaseStream)) { IsBackground = true, Name = "AUTO CHART listen" };
            _reader.Start();

            // Capture starts within a second; the first time, macOS may ask about the permission instead.
            ready.Wait(TimeSpan.FromSeconds(5));
            if (failure != null || process.HasExited)
            {
                _error = failure ?? _error ?? "The listening helper stopped.";
                Stop();
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            _error = $"Couldn't listen to the music app: {ex.Message}";
            Stop();
            return false;
        }
    }

    /// <summary>What to tell the player about a helper error: the permission it needs, or the error as it came.</summary>
    public static string ErrorText(string error)
    {
        if (error.Contains("-3801", StringComparison.Ordinal) || error.Contains("declined", StringComparison.OrdinalIgnoreCase)
            || error.Contains("permission", StringComparison.OrdinalIgnoreCase) || error.Contains("not authorized", StringComparison.OrdinalIgnoreCase))
        {
            return "Riffover needs your OK to hear your music app: System Settings → Privacy & Security → Screen & System Audio Recording → turn on Riffover, then restart Riffover.";
        }

        if (error.Contains("macOS 13", StringComparison.Ordinal))
        {
            return "AUTO CHART on a Mac needs macOS 13 (Ventura) or later to hear your music app.";
        }

        return $"Couldn't listen to the music app: {error}";
    }

    /// <summary>Reads the helper's samples until it stops, keeping whole frames (a read can end mid-frame).</summary>
    private void Read(Stream stream)
    {
        var buffer = new byte[Rate * FrameBytes / 10]; // 100 ms
        var held = 0;
        try
        {
            while (true)
            {
                var n = stream.Read(buffer, held, buffer.Length - held);
                if (n <= 0)
                {
                    break;
                }

                var total = held + n;
                var whole = total - total % FrameBytes;
                Append(buffer.AsSpan(0, whole));
                held = total - whole;
                if (held > 0)
                {
                    Buffer.BlockCopy(buffer, whole, buffer, 0, held);
                }
            }
        }
        catch (Exception)
        {
            // The helper was stopped.
        }
    }

    private void Append(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return;
        }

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

    public void Stop()
    {
        lock (_lock)
        {
            IsRecording = false;
        }

        if (_helper is { } helper)
        {
            try
            {
                helper.StandardInput.Close(); // asks it to stop
                if (!helper.WaitForExit(1000))
                {
                    helper.Kill();
                }
            }
            catch (Exception)
            {
                // Already gone.
            }

            helper.Dispose();
            _helper = null;
        }

        _reader?.Join(1000);
        _reader = null;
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
