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

public enum UpdateState
{
    /// <summary>A local build, or the check hasn't run: nothing to show.</summary>
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    /// <summary>Downloaded: its checksum and signature are being checked.</summary>
    Verifying,
    /// <summary>The installer is starting. The game quits once its window is up, so there's always something on screen.</summary>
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
    private readonly bool _managed;
    private readonly HttpClient _http;
    private readonly CancellationTokenSource _stop = new();
    private DateTime _lastCheck = DateTime.MinValue;

    /// <param name="managed">Something else (Steam) keeps this copy up to date: never check, never install.</param>
    public Updater(BuildInfo build, bool managed = false)
    {
        _build = build;
        _managed = managed;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Riffover/{build.Label}");
    }

    public volatile UpdateState State = UpdateState.Idle;

    /// <summary>The newer build, once found.</summary>
    public UpdateManifest? Latest { get; private set; }

    /// <summary>The oldest build the latest manifest still supports (0: every build). Read even when this build is current.</summary>
    public int MinimumBuild { get; private set; }

    /// <summary>0..1 while downloading.</summary>
    public float Progress => TotalBytes > 0 ? (float)Math.Min(1.0, ReceivedBytes / (double)TotalBytes) : 0;

    public long ReceivedBytes { get; private set; }

    /// <summary>The installer's size, or 0 until the download has begun.</summary>
    public long TotalBytes { get; private set; }

    private CancellationTokenSource? _cancel;

    public string Error { get; private set; } = "";

    /// <summary>Installed by the installer (its uninstaller sits next to the game), so it can update in place.</summary>
    public static bool CanInstallInPlace =>
        OS.HasFeature("windows") && !OS.HasFeature("editor")
        && File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", "unins000.exe"));

    public bool Enabled => !_managed && _build.IsDev && !OS.HasFeature("editor");

    /// <summary>Call every frame or so: starts a check at launch and every few hours after.</summary>
    public void Tick()
    {
        if (!Enabled || State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Verifying or UpdateState.Installing or UpdateState.Available)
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
        ReceivedBytes = TotalBytes = 0;
        Error = "";
        var cancel = _cancel = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        _ = Task.Run(async () =>
        {
            try
            {
                var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Riffover-update");
                Directory.CreateDirectory(dir);
                DeleteOldInstallers(dir);
                var file = System.IO.Path.Combine(dir, $"RiffoverSetup-dev.{Latest.Build}.exe");
                await DownloadAsync(asset, file, cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                State = UpdateState.Installing;
                // Slow the first time: Windows scans a new program before it lets it run, here and as it unpacks.
                using var installer = Process.Start(new ProcessStartInfo
                {
                    FileName = file,
                    Arguments = "/SP- /SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS",
                    UseShellExecute = true,
                });
                await InstallerWindow.WaitAsync(installer, file, _stop.Token);
                Callable.From(quit).CallDeferred();
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                State = UpdateState.Available;
            }
            catch (Exception ex) when (!_stop.IsCancellationRequested)
            {
                Error = ex.Message.TrimEnd('.');
                State = UpdateState.Failed;
                GD.PrintErr($"[update] install failed: {ex.Message}");
            }
        });
    }

    /// <summary>Stops a download. Does nothing once the installer is starting.</summary>
    public void Cancel()
    {
        if (State is UpdateState.Downloading or UpdateState.Verifying)
        {
            _cancel?.Cancel();
        }
    }

    /// <summary>For screenshots: a newer build, and how far its update got.</summary>
    public void Pretend(UpdateState state)
    {
        Latest = new UpdateManifest
        {
            Build = _build.Build + 32, Date = "2026-12-28", Notes = "A new build.",
            WhatsNew = new[] { new PatchNote { Build = _build.Build + 32, Date = "2026-12-28", Title = "Updates you can watch", Summary = "A look at the popover while an update is on its way.",
                Groups = new[] { new PatchArea { Area = "Updates", Items = new[] { "See the download, the check and the installer as they happen.", "Read what's in the build while you wait." } } } } },
        };
        TotalBytes = 64_000_000;
        ReceivedBytes = 27_000_000;
        Error = "the connection was lost";
        State = state;
    }

    /// <summary>Earlier updates' installers, about 60 MB each.</summary>
    private static void DeleteOldInstallers(string dir)
    {
        foreach (var old in Directory.GetFiles(dir, "RiffoverSetup-dev.*.exe"))
        {
            try
            {
                File.Delete(old);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still in use: the next update gets it.
            }
        }
    }

    private async Task DownloadAsync(UpdateAsset asset, string file, CancellationToken token)
    {
        // A connection that goes quiet gives up instead of leaving the bar where it is.
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(token);
        quiet.CancelAfter(QuietFor);
        try
        {
            await ReceiveAsync(asset, file, quiet);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new IOException("the download stopped coming");
        }

        State = UpdateState.Verifying;
        // Never run an installer that can't be checked: CI always publishes the hash.
        string hash;
        await using (var check = File.OpenRead(file))
        {
            hash = Convert.ToHexString(await SHA256.HashDataAsync(check, token));
        }

        if (asset.Sha256.Length == 0 || !hash.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(file);
            throw new InvalidDataException(asset.Sha256.Length == 0 ? "the new build came without a checksum" : "the download didn't match its checksum");
        }

        // A signed build is run only when Windows trusts its signature and it's Flagon's. The manifest can only ask
        // for the check, never name someone else; once this copy is itself signed, every update must be too.
        if (InstallerSignature.Required(asset.Signer, SelfSigned, Signer) is { } signer && InstallerSignature.Check(file, signer) is { } why)
        {
            File.Delete(file);
            throw new InvalidDataException($"the new build's signature didn't check out: {why}");
        }
    }

    private static readonly TimeSpan QuietFor = TimeSpan.FromSeconds(30);

    private async Task ReceiveAsync(UpdateAsset asset, string file, CancellationTokenSource quiet)
    {
        using var response = await _http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, quiet.Token);
        response.EnsureSuccessStatusCode();
        TotalBytes = response.Content.Headers.ContentLength ?? asset.Size;
        await using (var src = await response.Content.ReadAsStreamAsync(quiet.Token))
        await using (var dst = File.Create(file))
        {
            var buffer = new byte[1 << 16];
            int n;
            while ((n = await src.ReadAsync(buffer, quiet.Token)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n), quiet.Token);
                ReceivedBytes += n;
                quiet.CancelAfter(QuietFor);
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _http.Dispose();
    }
}
