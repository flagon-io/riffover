using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Online;

/// <summary>One song server build from the dev release's latest.json ("songServer", by "&lt;os&gt;-&lt;arch&gt;").</summary>
public sealed record SongServerAsset(string Name, string Url, string Sha256, long Size);

public enum ShareState
{
    Off,
    /// <summary>The server is reading the songs folders (the first time can take a while; later starts are quick).</summary>
    Starting,
    Connecting,
    Sharing,
    /// <summary>Lost the relay; the server tries again by itself.</summary>
    Offline,
    /// <summary>The relay refused the sign-in: the game sends a fresh token.</summary>
    SignIn,
    /// <summary>Another PC on the same account shares now; this one stopped.</summary>
    Replaced,
    /// <summary>The server stopped by itself and couldn't be started again.</summary>
    Failed,
}

/// <summary>A JSON line the song server prints on stdout when the game runs it (packages/source/src/server.ts).</summary>
public sealed record ServerLine(int? Port = null, int? Songs = null, string? State = null, string? Code = null, string? Url = null, string? Name = null, string? Message = null);

/// <summary>
/// "Share my songs": Riffover's song server (packages/source), which the base game doesn't ship. Turning sharing on
/// asks first, then downloads the build for this OS from the dev release, checks its SHA-256 and keeps it in the
/// user folder. The game runs it with RIFFOVER_PARENT=game, listening only on this PC, with the player's songs
/// folders; it connects out to the rooms relay with the game's sign-in token (sent on stdin, refreshed as it ages)
/// and prints its state on stdout. It stops when stdin closes, so it never outlives the game. Engine-free.
/// </summary>
public sealed class SongServerHost : IDisposable
{
    public const string ManifestUrl = "https://github.com/flagon-io/riffover/releases/download/dev/latest.json";
    private const int MaxRestarts = 5;

    private readonly string _dir;
    private readonly HttpClient _http;
    private readonly Action<string> _log;
    private readonly object _lock = new();
    private Process? _process;
    private string[] _folders = Array.Empty<string>();
    private string? _token;
    private int _restarts;
    private bool _wanted;

    public SongServerHost(string dir, string userAgent, Action<string>? log = null)
    {
        _dir = dir;
        _log = log ?? (_ => { });
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
    }

    /// <summary>A build to run instead of the downloaded one (--song-server=&lt;path&gt;, for testing a local build).</summary>
    public string? Override { get; init; }

    /// <summary>"windows-x64", "darwin-arm64", "linux-x64" and so on: the key in latest.json.</summary>
    public static string PlatformKey
    {
        get
        {
            var os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "darwin" : "linux";
            var arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";
            return $"{os}-{arch}";
        }
    }

    public string ExePath => Override ?? Path.Combine(_dir, OperatingSystem.IsWindows() ? "riffover-song-server.exe" : "riffover-song-server");

    private string ShaPath => Path.Combine(_dir, "riffover-song-server.sha256");

    public bool Installed => File.Exists(ExePath);

    /// <summary>The installed build's SHA-256 (as checked when it was downloaded), or null.</summary>
    public string? InstalledSha => Override == null && File.Exists(ShaPath) ? File.ReadAllText(ShaPath).Trim() : null;

    public bool Running
    {
        get
        {
            lock (_lock)
            {
                return _process is { HasExited: false };
            }
        }
    }

    // What the server last said. Written from its output thread, read by the game every frame.
    public volatile ShareState State = ShareState.Off;
    public volatile string Code = "";
    public volatile string Url = "";
    public volatile string Name = "";
    public volatile string Message = "";
    public volatile int Songs = -1;

    /// <summary>Counts every change to the fields above, so the game notices one without comparing them all.</summary>
    public volatile int Version;

    /// <summary>The songs folders it was started with.</summary>
    public IReadOnlyList<string> Folders => _folders;

    public static SongServerAsset? ParseManifest(string json, string key)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("songServer", out var all) || all.ValueKind != JsonValueKind.Object
                || !all.TryGetProperty(key, out var a) || a.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string S(string k) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var size = a.TryGetProperty("size", out var z) && z.ValueKind == JsonValueKind.Number ? z.GetInt64() : 0;
            var url = S("url");
            var sha = S("sha256");
            // Only from Riffover's own releases, and never without a checksum.
            if (!url.StartsWith("https://github.com/flagon-io/riffover/releases/download/", StringComparison.Ordinal) || sha.Length != 64 || !sha.All(Uri.IsHexDigit))
            {
                return null;
            }

            return new SongServerAsset(S("name"), url, sha.ToLowerInvariant(), size);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The build for this OS from the dev release, or null when there isn't one (yet).</summary>
    public async Task<SongServerAsset?> FetchAssetAsync(CancellationToken ct) =>
        ParseManifest(await _http.GetStringAsync(ManifestUrl, ct), PlatformKey);

    /// <summary>Downloads a build, checks it, and puts it in place. Throws when it fails; nothing half-done is left behind.</summary>
    public async Task InstallAsync(SongServerAsset asset, Action<float> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(_dir);
        var part = ExePath + ".part";
        try
        {
            using (var response = await _http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? asset.Size;
                await using var src = await response.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(part);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[1 << 16];
                long read = 0;
                int n;
                while ((n = await src.ReadAsync(buffer, ct)) > 0)
                {
                    sha.AppendData(buffer, 0, n);
                    await dst.WriteAsync(buffer.AsMemory(0, n), ct);
                    read += n;
                    progress(total > 0 ? (float)Math.Min(1.0, read / (double)total) : 0);
                }

                var hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                if (hash != asset.Sha256)
                {
                    throw new InvalidDataException("the download didn't match its checksum");
                }
            }

            Stop();
            File.Move(part, ExePath, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(ExePath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
            }

            await File.WriteAllTextAsync(ShaPath, asset.Sha256, ct);
        }
        finally
        {
            if (File.Exists(part))
            {
                File.Delete(part);
            }
        }
    }

    /// <summary>Deletes the downloaded server (Settings → REMOVE THE SONG SERVER). Stops it first.</summary>
    public void Uninstall()
    {
        Stop();
        if (Override != null)
        {
            return;
        }

        foreach (var f in new[] { ExePath, ShaPath })
        {
            if (File.Exists(f))
            {
                File.Delete(f);
            }
        }
    }

    /// <summary>Starts sharing these folders (restarting if it runs with others). The token can come later.</summary>
    public void Start(IEnumerable<string> folders, string? token)
    {
        lock (_lock)
        {
            _folders = folders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            _token = token;
            _wanted = true;
            _restarts = 0;
            StopProcess();
            Launch();
        }
    }

    /// <summary>A fresh sign-in token (sent as it's refreshed; the server uses it for its next connection).</summary>
    public void SendToken(string token)
    {
        lock (_lock)
        {
            _token = token;
            Write(new { token });
        }
    }

    /// <summary>Read the songs folders again now (after a song is added), instead of at the next five-minute rescan.</summary>
    public void Rescan()
    {
        lock (_lock)
        {
            Write(new { rescan = true });
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            _wanted = false;
            StopProcess();
            Set(ShareState.Off, message: "");
        }
    }

    private void Launch()
    {
        if (!File.Exists(ExePath) || _folders.Length == 0)
        {
            Set(ShareState.Failed, message: _folders.Length == 0 ? "No songs folders to share." : "The song server isn't downloaded.");
            return;
        }

        var data = Path.Combine(_dir, "data");
        Directory.CreateDirectory(data);
        var info = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _dir,
        };
        // Only this PC can reach it directly; friends come through the relay.
        foreach (var a in new[] { "--share", "--host", "127.0.0.1", "--port", "0", "--data", data })
        {
            info.ArgumentList.Add(a);
        }

        foreach (var f in _folders)
        {
            info.ArgumentList.Add(f);
        }

        info.Environment["RIFFOVER_PARENT"] = "game";
        Process p;
        try
        {
            p = Process.Start(info) ?? throw new InvalidOperationException("it didn't start");
        }
        catch (Exception ex)
        {
            _log($"[share] couldn't start the song server: {ex.Message}");
            Set(ShareState.Failed, message: $"The song server didn't start ({ex.Message}).");
            return;
        }

        _process = p;
        Set(ShareState.Starting, message: "", songs: -1);
        _log($"[share] song server started ({_folders.Length} folder(s))");
        if (_token is { Length: > 0 } t)
        {
            Write(new { token = t });
        }

        var stderr = new Queue<string>();
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { Length: > 0 } l)
            {
                _log($"[share] {l}");
                lock (stderr)
                {
                    stderr.Enqueue(l);
                    if (stderr.Count > 5)
                    {
                        stderr.Dequeue();
                    }
                }
            }
        };
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data is { } l && TryParseLine(l, out var m))
            {
                Apply(m);
            }
        };
        p.EnableRaisingEvents = true;
        p.Exited += (_, _) =>
        {
            lock (_lock)
            {
                if (!ReferenceEquals(_process, p) || !_wanted)
                {
                    return;
                }

                _process = null;
                string last;
                lock (stderr)
                {
                    last = stderr.LastOrDefault() ?? "";
                }

                _log($"[share] song server stopped by itself (exit {SafeExit(p)})");
                if (++_restarts > MaxRestarts)
                {
                    Set(ShareState.Failed, message: last.Length > 0 ? $"The song server keeps stopping: {last}" : "The song server keeps stopping.");
                    return;
                }

                Set(ShareState.Offline, message: "The song server stopped. Starting it again.");
                var delay = TimeSpan.FromSeconds(Math.Min(60, 2 << _restarts));
                _ = Task.Delay(delay).ContinueWith(_ =>
                {
                    lock (_lock)
                    {
                        if (_wanted && _process == null)
                        {
                            Launch();
                        }
                    }
                });
            }
        };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
    }

    private static string SafeExit(Process p)
    {
        try
        {
            return p.ExitCode.ToString();
        }
        catch (InvalidOperationException)
        {
            return "?";
        }
    }

    private void StopProcess()
    {
        var p = _process;
        _process = null;
        if (p == null)
        {
            return;
        }

        try
        {
            // Closing stdin asks it to stop; it closes its connections and exits.
            p.StandardInput.Close();
            if (!p.WaitForExit(3000))
            {
                p.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            // Already gone.
        }
        finally
        {
            p.Dispose();
        }
    }

    private void Write(object message)
    {
        try
        {
            if (_process is { HasExited: false } p)
            {
                p.StandardInput.WriteLine(JsonSerializer.Serialize(message));
                p.StandardInput.Flush();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            // It's stopping; Exited takes it from here.
        }
    }

    public static bool TryParseLine(string line, out ServerLine message)
    {
        message = new ServerLine();
        if (line.Length == 0 || line[0] != '{')
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var r = doc.RootElement;
            if (r.TryGetProperty("listening", out var l) && l.ValueKind == JsonValueKind.Object)
            {
                message = new ServerLine(Port: Int(l, "port"), Songs: Int(l, "songs"));
                return true;
            }

            if (r.TryGetProperty("songs", out _) && Int(r, "songs") is { } n)
            {
                message = new ServerLine(Songs: n);
                return true;
            }

            if (r.TryGetProperty("share", out var s) && s.ValueKind == JsonValueKind.Object && Str(s, "state") is { } state)
            {
                message = new ServerLine(State: state, Code: Str(s, "code"), Url: Str(s, "url"), Name: Str(s, "name"), Message: Str(s, "message"));
                return true;
            }
        }
        catch (JsonException)
        {
            // A log line that happens to start with {.
        }

        return false;
    }

    private void Apply(ServerLine m)
    {
        if (m.Songs is { } songs)
        {
            Songs = songs;
        }

        switch (m.State)
        {
            case "connecting":
                // Reconnecting quietly keeps showing "offline" until it's back.
                if (State is ShareState.Starting or ShareState.SignIn)
                {
                    Set(ShareState.Connecting);
                }

                break;
            case "sharing":
                _restarts = 0;
                Code = m.Code ?? "";
                Url = m.Url ?? "";
                Name = m.Name ?? "";
                Set(ShareState.Sharing, message: "");
                break;
            case "offline":
                Set(ShareState.Offline, message: m.Message ?? "");
                break;
            case "sign-in":
                // Before the game's token arrives, the server says it needs one: that's expected, not a refusal.
                if (_token is { Length: > 0 })
                {
                    Set(ShareState.SignIn, message: m.Message ?? "");
                }

                break;
            case "replaced":
                Set(ShareState.Replaced, message: m.Message ?? "");
                break;
        }

        if (m.Port != null && State == ShareState.Starting)
        {
            Set(ShareState.Connecting);
        }

        Version++;
    }

    /// <summary>Screenshots: shows a share as if it were running. Nothing starts and nothing goes over the network.</summary>
    public void ShowSample(string code, string name, int songs)
    {
        Code = code;
        Name = name;
        Songs = songs;
        Set(ShareState.Sharing, message: "");
    }

    private void Set(ShareState state, string? message = null, int? songs = null)
    {
        State = state;
        if (message != null)
        {
            Message = message;
        }

        if (songs != null)
        {
            Songs = songs.Value;
        }

        Version++;
    }

    private static int? Int(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private static string? Str(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public void Dispose()
    {
        Stop();
        _http.Dispose();
    }
}
