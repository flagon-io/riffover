using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

namespace Riffover.Update;

/// <summary>What CI publishes next to each development build (latest.json on the "dev" release).</summary>
public sealed record UpdateManifest
{
    [JsonPropertyName("channel")] public string Channel { get; init; } = "";
    [JsonPropertyName("version")] public string Version { get; init; } = "";
    [JsonPropertyName("build")] public int Build { get; init; }
    [JsonPropertyName("commit")] public string Commit { get; init; } = "";
    [JsonPropertyName("date")] public string Date { get; init; } = "";
    [JsonPropertyName("installer")] public UpdateAsset? Installer { get; init; }

    /// <summary>What's in this build, in a sentence or two (the dev build's notes), or "".</summary>
    [JsonPropertyName("notes")] public string Notes { get; init; } = "";

    /// <summary>Builds older than this are no longer supported: they keep working, but are told to update. 0: all are.</summary>
    [JsonPropertyName("minimumBuild")] public int MinimumBuild { get; init; }
}

public sealed record UpdateAsset
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("url")] public string Url { get; init; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; init; } = "";
    [JsonPropertyName("size")] public long Size { get; init; }

    /// <summary>Who signed it ("Flagon, Inc."), once builds are signed: the updater then also checks the signature. "" for unsigned builds.</summary>
    [JsonPropertyName("signer")] public string Signer { get; init; } = "";
}

public enum UpdateState
{
    /// <summary>A local build, or the check hasn't run: nothing to show.</summary>
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    /// <summary>The installer is running; the game is about to quit.</summary>
    Installing,
    Failed,
}

/// <summary>
/// Development builds update themselves: check the dev release's manifest, and when there's a newer
/// build, download its installer, check its SHA-256, run it silently and quit. The installer
/// replaces the game and starts it again. Songs, scores and settings live in the user folder, which
/// installs never touch.
///
/// Only builds installed by the installer update in place; the portable zip (and local builds) are
/// pointed at the download page instead. The check is one GET to GitHub, and nothing is sent.
/// </summary>
public sealed class Updater : IDisposable
{
    public const string ManifestUrl = "https://github.com/flagon-io/riffover/releases/download/dev/latest.json";
    public const string DownloadPage = "https://www.riffover.com/download";

    /// <summary>Who signs Riffover's Windows builds, once they're signed.</summary>
    public const string Signer = "Flagon, Inc.";

    /// <summary>This copy is signed by <see cref="Signer"/> (checked once, on Windows exported builds).</summary>
    private static bool SelfSigned => _selfSigned ??= OS.HasFeature("windows") && !OS.HasFeature("editor")
        && InstallerSignature.Check(OS.GetExecutablePath(), Signer) == null;

    private static bool? _selfSigned;
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(4);

    private readonly BuildInfo _build;
    private readonly HttpClient _http;
    private readonly CancellationTokenSource _stop = new();
    private DateTime _lastCheck = DateTime.MinValue;

    public Updater(BuildInfo build)
    {
        _build = build;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Riffover/{build.Label}");
    }

    public volatile UpdateState State = UpdateState.Idle;

    /// <summary>The newer build, once found.</summary>
    public UpdateManifest? Latest { get; private set; }

    /// <summary>The oldest build the latest manifest still supports (0: every build). Read even when this build is current.</summary>
    public int MinimumBuild { get; private set; }

    /// <summary>0..1 while downloading.</summary>
    public float Progress { get; private set; }

    public string Error { get; private set; } = "";

    /// <summary>Installed by the installer (its uninstaller sits next to the game), so it can update in place.</summary>
    public static bool CanInstallInPlace =>
        OS.HasFeature("windows") && !OS.HasFeature("editor")
        && File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", "unins000.exe"));

    public bool Enabled => _build.IsDev && !OS.HasFeature("editor");

    /// <summary>Call every frame or so: starts a check at launch and every few hours after.</summary>
    public void Tick()
    {
        if (!Enabled || State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing or UpdateState.Available)
        {
            return;
        }

        if (DateTime.UtcNow - _lastCheck < CheckEvery)
        {
            return;
        }

        _lastCheck = DateTime.UtcNow;
        State = UpdateState.Checking;
        _ = Task.Run(CheckAsync);
    }

    private async Task CheckAsync()
    {
        try
        {
            var json = await _http.GetStringAsync(ManifestUrl, _stop.Token);
            var m = JsonSerializer.Deserialize<UpdateManifest>(json);
            MinimumBuild = m?.MinimumBuild ?? 0;
            if (m is { Build: > 0 } && m.Build > _build.Build && m.Installer is { Url.Length: > 0 })
            {
                Latest = m;
                State = UpdateState.Available;
                GD.Print($"[update] build {m.Build} is out (this is {_build.Build})");
            }
            else
            {
                State = UpdateState.UpToDate;
            }
        }
        catch (Exception ex) when (!_stop.IsCancellationRequested)
        {
            // Offline, or the release is being replaced: try again at the next check.
            GD.Print($"[update] check failed: {ex.Message}");
            State = UpdateState.UpToDate;
        }
    }

    /// <summary>Download the newer installer, verify it, run it silently, then quit via <paramref name="quit"/>.</summary>
    public void Install(Action quit)
    {
        if (State != UpdateState.Available && State != UpdateState.Failed || Latest?.Installer is not { } asset)
        {
            return;
        }

        State = UpdateState.Downloading;
        Progress = 0;
        Error = "";
        _ = Task.Run(async () =>
        {
            try
            {
                var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Riffover-update");
                Directory.CreateDirectory(dir);
                var file = System.IO.Path.Combine(dir, $"RiffoverSetup-dev.{Latest.Build}.exe");
                await DownloadAsync(asset, file);
                State = UpdateState.Installing;
                Process.Start(new ProcessStartInfo
                {
                    FileName = file,
                    Arguments = "/SP- /SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS",
                    UseShellExecute = true,
                });
                Callable.From(quit).CallDeferred();
            }
            catch (Exception ex) when (!_stop.IsCancellationRequested)
            {
                Error = ex.Message;
                State = UpdateState.Failed;
                GD.PrintErr($"[update] install failed: {ex.Message}");
            }
        });
    }

    private async Task DownloadAsync(UpdateAsset asset, string file)
    {
        using var response = await _http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, _stop.Token);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? asset.Size;
        await using (var src = await response.Content.ReadAsStreamAsync(_stop.Token))
        await using (var dst = File.Create(file))
        {
            var buffer = new byte[1 << 16];
            long read = 0;
            int n;
            while ((n = await src.ReadAsync(buffer, _stop.Token)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n), _stop.Token);
                read += n;
                Progress = total > 0 ? (float)Math.Min(1.0, read / (double)total) : 0;
            }
        }

        // Never run an installer that can't be checked: CI always publishes the hash.
        string hash;
        await using (var check = File.OpenRead(file))
        {
            hash = Convert.ToHexString(await SHA256.HashDataAsync(check, _stop.Token));
        }

        if (asset.Sha256.Length == 0 || !hash.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(file);
            throw new InvalidDataException(asset.Sha256.Length == 0 ? "the new build came without a checksum" : "the download didn't match its checksum");
        }

        // A signed build is run only when Windows trusts its signature and it's the signer CI named. Once this copy is
        // itself signed by Flagon, every update must be too, whatever the manifest says (a manifest can't opt out).
        var signer = asset.Signer.Length > 0 ? asset.Signer : SelfSigned ? Signer : "";
        if (signer.Length > 0 && InstallerSignature.Check(file, signer) is { } why)
        {
            File.Delete(file);
            throw new InvalidDataException($"the new build's signature didn't check out: {why}");
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _http.Dispose();
    }
}
