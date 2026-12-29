using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Riffover.Catalog;
using Riffover.Explore;
using Riffover.Game;
using Riffover.Online;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Sharing songs with friends (docs/song-server.md), both ways:
///
///  - SHARE MY SONGS (Settings → SONGS &amp; MUSIC): runs Riffover's song server on this PC with the player's songs
///    folders. The base game doesn't include it: turning sharing on asks first, then downloads it (checked against
///    its SHA-256). It connects out to Riffover's relay with the player's sign-in, so nobody sets up their network;
///    people who follow the player see the songs in EXPLORE automatically, and anyone can add their share code.
///    It runs only while the game does.
///  - Friends' songs: people the player follows who share show on Settings → EXPLORE SOURCES, online or when they
///    were last seen, and their songs show in EXPLORE while their PC is on. A share code typed in ADD A SOURCE adds
///    anyone's share, followed or not, guests included.
/// </summary>
public partial class Main
{
    private SongServerHost _songServer = null!;
    private readonly System.Net.Http.HttpClient _shareHttp = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly CancellationTokenSource _shareCts = new();

    /// <summary>Looking for the build to download (the confirm opens when it's known).</summary>
    private Task<SongServerAsset?>? _shareAssetTask;

    private Task? _shareInstallTask;
    private float _shareProgress = -1;
    private double _shareTokenAt = double.NegativeInfinity;
    private int _shareVersionSeen;
    private ShareState _shareShown = ShareState.Off;

    private const double ShareTokenEverySec = 10 * 60;

    private void InitShare()
    {
        var dir = ProjectSettings.GlobalizePath("user://song-server");
        // Testing a local build: --song-server=<path to riffover-song-server> (not in exported builds).
        var local = !OS.HasFeature("template") && AllCmdlineArgs().FirstOrDefault(a => a.StartsWith("--song-server=", StringComparison.Ordinal)) is { } arg
            ? arg["--song-server=".Length..]
            : null;
        _songServer = new SongServerHost(dir, $"Riffover/{ThisBuild.Label}", msg => GD.Print(msg)) { Override = local };
        if (_settings.ShareSongs && !ShotRequested)
        {
            ResumeSharing();
        }
    }

    private void DisposeShare()
    {
        _shareCts.Cancel();
        _songServer?.Dispose();
        _shareHttp.Dispose();
    }

    /// <summary>Starts the server when sharing is on and everything it needs is there; quietly waits otherwise.</summary>
    private void ResumeSharing()
    {
        if (!_settings.ShareSongs || !_account.SignedIn || !_songServer.Installed || ShareFolders().Count == 0 || _songServer.Running)
        {
            return;
        }

        _songServer.Start(ShareFolders(), null);
        _shareTokenAt = double.NegativeInfinity; // the token follows as soon as it's read
    }

    private List<string> ShareFolders() => _settings.SongFolders.Where(System.IO.Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private void TickShare()
    {
        if (ShotRequested)
        {
            return; // screenshots set what they show by hand
        }

        TickFollowing();
        if (_shareAssetTask is { IsCompleted: true } asset)
        {
            _shareAssetTask = null;
            AskToDownload(asset);
        }

        if (_shareInstallTask is { IsCompleted: true } install)
        {
            _shareInstallTask = null;
            _shareProgress = -1;
            if (install.IsCompletedSuccessfully)
            {
                StartSharing();
            }
            else
            {
                var why = install.Exception?.GetBaseException().Message ?? "it didn't finish";
                GD.PrintErr($"[share] download failed: {why}");
                Toast("Couldn't download the song server", $"{why}. Nothing was installed; turn SHARE MY SONGS on to try again.");
            }
        }

        if (!_settings.ShareSongs)
        {
            return;
        }

        // Signed out (here or on the website): stop, and pick up again after signing in.
        if (!_account.SignedIn)
        {
            if (_songServer.Running)
            {
                _songServer.Stop();
            }

            return;
        }

        if (!_songServer.Running && _songServer.State is ShareState.Off)
        {
            ResumeSharing();
        }

        // Songs folders added or removed: start again with the new list.
        if (_songServer.Running && !ShareFolders().SequenceEqual(_songServer.Folders, StringComparer.OrdinalIgnoreCase))
        {
            _songServer.Start(ShareFolders(), null);
            _shareTokenAt = double.NegativeInfinity;
        }

        if (_songServer.Running && Now - _shareTokenAt > ShareTokenEverySec)
        {
            _shareTokenAt = Now;
            var account = _account;
            _ = Task.Run(async () =>
            {
                if (await account.AccessTokenAsync(_shareCts.Token) is { } token)
                {
                    _songServer.SendToken(token);
                }
            });
        }

        if (_songServer.Version != _shareVersionSeen)
        {
            _shareVersionSeen = _songServer.Version;
            AnnounceShare();
        }
    }

    /// <summary>A toast when sharing starts, stops by itself or needs the player.</summary>
    private void AnnounceShare()
    {
        var state = _songServer.State;
        if (state == _shareShown)
        {
            return;
        }

        var before = _shareShown;
        _shareShown = state;
        switch (state)
        {
            case ShareState.Sharing when before != ShareState.Offline:
                Toast("Sharing your songs", $"Code {SongShare.Display(_songServer.Code)}. People who follow you see them in EXPLORE; anyone can add your code.");
                break;
            case ShareState.Sharing:
                Toast("Sharing again", "Back online: friends can reach your songs.");
                break;
            case ShareState.Replaced:
                Toast("Another PC is sharing your songs", "Your account's songs come from there now, so this PC stopped. Turn SHARE MY SONGS off and on to share from here.");
                break;
            case ShareState.SignIn:
                Toast("Sharing needs you to sign in again", "Riffover didn't take this PC's sign-in. Sign in on the ACCOUNT page.");
                break;
            case ShareState.Failed:
                Toast("Sharing stopped", _songServer.Message);
                break;
        }
    }

    // --- Settings → SONGS & MUSIC ------------------------------------------------------

    private const string ShareRights = "Only share songs you have the rights to share.";

    /// <summary>SHARE MY SONGS, and while sharing, the code to give friends; while off, removing the downloaded server.</summary>
    private IEnumerable<MenuEntry> ShareEntries()
    {
        var (value, hint) = ShareRow();
        yield return new MenuEntry("share", new MenuItem("SHARE MY SONGS", value, hint, Adjustable: true), ToggleShare, _ => ToggleShare());
        if (_settings.ShareSongs && _songServer.Code.Length > 0)
        {
            var code = SongShare.Display(_songServer.Code);
            yield return new MenuEntry("sharecode", new MenuItem("YOUR SHARE CODE", code,
                $"Enter copies {code}. Friends add it in Settings → SONGS & MUSIC → EXPLORE SOURCES → ADD A SOURCE (no account needed). Change it, or choose who sees your songs, at riffover.com/settings/sharing."),
                CopyShareCode);
        }

        if (!_settings.ShareSongs && _songServer.Installed && _songServer.Override == null && _shareInstallTask == null)
        {
            yield return new MenuEntry("shareremove", new MenuItem("REMOVE THE SONG SERVER", "",
                "Deletes the song server the game downloaded for sharing. Your songs aren't touched; turning SHARE MY SONGS on downloads it again."),
                () => AskFirst(new ConfirmQuestion("REMOVE THE SONG SERVER?", "The game deletes the song server it downloaded for SHARE MY SONGS. Your songs stay where they are.",
                    "REMOVE", "Turning SHARE MY SONGS on downloads it again.", "Share my songs"), RemoveSongServer));
        }
    }

    private (string Value, string Hint) ShareRow()
    {
        const string how = "Shares the songs in your songs folders through Riffover, so friends need no setup: people who follow you see them in EXPLORE, and anyone can add your code. It runs only while the game does. ";
        if (_shareAssetTask != null)
        {
            return ("CHECKING…", how + ShareRights);
        }

        if (_shareInstallTask != null)
        {
            return ($"DOWNLOADING {Math.Max(0, _shareProgress) * 100:0}%", "Downloading Riffover's song server. It's checked before it runs. " + ShareRights);
        }

        if (!_settings.ShareSongs)
        {
            return ("OFF", how + (_songServer.Installed ? "" : "Turning it on downloads Riffover's song server first (the game asks). ") + ShareRights);
        }

        if (!_account.SignedIn)
        {
            return ("SIGN IN", "Sharing goes through your Riffover account. Sign in on the ACCOUNT page and it starts. " + ShareRights);
        }

        if (ShareFolders().Count == 0 && _songServer.State != ShareState.Sharing)
        {
            return ("NO SONGS FOLDER", "Add a songs folder (Settings → SONGS & MUSIC → SONGS FOLDER) and its songs are shared. " + ShareRights);
        }

        var songs = _songServer.Songs >= 0 ? $" · {_songServer.Songs} SONG{(_songServer.Songs == 1 ? "" : "S")}" : "";
        return _songServer.State switch
        {
            ShareState.Sharing => ($"ON{songs}", $"Sharing as “{_songServer.Name}”, code {SongShare.Display(_songServer.Code)}. Enter turns it off. " + ShareRights),
            ShareState.Starting => ("STARTING…", "Reading your songs folders. The first time takes a little while; after that it's quick. " + ShareRights),
            ShareState.Connecting => ($"CONNECTING…{songs}", "Connecting to Riffover. " + ShareRights),
            ShareState.Offline => ($"OFFLINE · RETRYING{songs}", $"{_songServer.Message} Friends see your songs as offline until it's back. " + ShareRights),
            ShareState.SignIn => ("SIGN IN AGAIN", "Riffover didn't take this PC's sign-in. Sign out and in again on the ACCOUNT page. " + ShareRights),
            ShareState.Replaced => ("SHARING FROM ANOTHER PC", "Another PC signed in to your account is sharing, so this one stopped. Enter twice (off, then on) shares from here instead."),
            ShareState.Failed => ("STOPPED", $"{_songServer.Message} Enter twice (off, then on) tries again."),
            _ => ("ON", how + ShareRights),
        };
    }

    private void ToggleShare()
    {
        if (_shareAssetTask != null || _shareInstallTask != null)
        {
            return;
        }

        if (_settings.ShareSongs)
        {
            _crowd.MenuBack();
            _settings.ShareSongs = false;
            _settings.Save();
            _songServer.Stop();
            _shareShown = ShareState.Off;
            Toast("Stopped sharing", "Friends see your songs as offline. Turn it on again any time.");
            return;
        }

        if (!_account.SignedIn)
        {
            _crowd.MenuBack();
            Toast("Sign in to share your songs", "Sharing goes through your Riffover account, so friends need no setup. Sign in on the ACCOUNT page.");
            return;
        }

        if (ShareFolders().Count == 0)
        {
            _crowd.MenuBack();
            Toast("Add a songs folder first", "SHARE MY SONGS shares the songs in your songs folders.");
            return;
        }

        _crowd.MenuConfirm();
        if (_songServer.Installed)
        {
            StartSharing();
            return;
        }

        // Find the build first, so the question can say how big it is.
        _shareAssetTask = _songServer.FetchAssetAsync(_shareCts.Token);
    }

    private void AskToDownload(Task<SongServerAsset?> found)
    {
        if (!found.IsCompletedSuccessfully)
        {
            Toast("Couldn't reach the download", "Check your connection and turn SHARE MY SONGS on again.");
            return;
        }

        if (found.Result is not { } asset)
        {
            Toast("Sharing isn't ready for this build yet", "The song server for this computer isn't out yet. It comes with an upcoming dev build.");
            return;
        }

        var size = asset.Size > 0 ? $"a {SongInstall.FormatSize(asset.Size)} download" : "a download";
        AskFirst(new ConfirmQuestion("DOWNLOAD THE SONG SERVER?",
                $"Sharing runs Riffover's song server on this PC: {size}, checked before it runs. It shares the songs in your songs folders through Riffover with people who follow you and anyone you give your code to. {ShareRights}",
                "DOWNLOAD AND SHARE", "It runs only while the game does. Turn it off here any time.", "Share my songs"),
            () =>
            {
                _shareProgress = 0;
                _shareInstallTask = _songServer.InstallAsync(asset, p => _shareProgress = p, _shareCts.Token);
            });
    }

    private void StartSharing()
    {
        _settings.ShareSongs = true;
        _settings.Save();
        _shareShown = ShareState.Off;
        _songServer.Start(ShareFolders(), null);
        _shareTokenAt = double.NegativeInfinity;
        Toast("Starting to share…", "Reading your songs folders, then connecting to Riffover.");
    }

    private void CopyShareCode()
    {
        _crowd.MenuConfirm();
        var code = SongShare.Display(_songServer.Code);
        DisplayServer.ClipboardSet(code);
        Toast($"Copied {code}", "Friends add it in Settings → SONGS & MUSIC → EXPLORE SOURCES → ADD A SOURCE.");
    }

    private void RemoveSongServer()
    {
        try
        {
            _songServer.Uninstall();
            Toast("Removed the song server", "Turning SHARE MY SONGS on downloads it again.");
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            Toast("Couldn't remove the song server", ex.Message);
        }
    }

    // --- People you follow who share ---------------------------------------------------

    private IReadOnlyList<FollowedShare> _following = Array.Empty<FollowedShare>();
    private Dictionary<string, ShareStatus> _followingStatus = new();
    private Task<(IReadOnlyList<FollowedShare>, Dictionary<string, ShareStatus>)>? _followingTask;
    private double _followingAt = double.NegativeInfinity;
    private bool _followingLoaded;

    /// <summary>Asked every minute while EXPLORE or its sources are open, every five otherwise (half an hour when they follow nobody); only when signed in with someone at the game.</summary>
    private void TickFollowing()
    {
        if (_followingTask is { IsCompleted: true } done)
        {
            _followingTask = null;
            if (done.IsCompletedSuccessfully)
            {
                var (people, status) = done.Result;
                var before = FollowedSources().Select(s => s.Url).ToList();
                _following = people;
                _followingStatus = status;
                _followingLoaded = true;
                if (!FollowedSources().Select(s => s.Url).SequenceEqual(before))
                {
                    _hub.SetSources(EffectiveSources());
                    _hub.RefreshBrowse();
                    _rowsAt = -1;
                }
            }
            else if (done.Exception?.GetBaseException() is { } error && error is not OperationCanceledException)
            {
                // Reading Exception observes it: a refused or offline check isn't a crash. What's shown stays, and the next check tries again.
                GD.PrintErr($"[shares] couldn't read who you follow: {error.Message}");
            }
        }

        if (!_account.SignedIn)
        {
            if (_following.Count > 0)
            {
                _following = Array.Empty<FollowedShare>();
                _followingStatus = new();
                _hub.SetSources(EffectiveSources());
                _rowsAt = -1;
            }

            _followingLoaded = false;
            return;
        }

        var browsing = _phase == Phase.Explore || (_phase == Phase.Settings && _settingsPage == SettingsPage.Sources);
        if (_followingTask != null || ShotRequested || Away || Now - _followingAt < (browsing ? 60 : FriendsPossible ? 300 : 1800))
        {
            return;
        }

        _followingAt = Now;
        var account = _account;
        var http = _shareHttp;
        var ct = _shareCts.Token;
        _followingTask = Task.Run(async () =>
        {
            using var res = await account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Get, $"{account.ApiBase}/me/following/shares"), ct)
                ?? throw new HttpRequestException("signed out");
            res.EnsureSuccessStatusCode();
            var people = SongShare.ParseFollowing(await res.Content.ReadAsStringAsync(ct));
            // What the relay knows about each, without asking their PCs.
            var answers = await Task.WhenAll(people.Take(50).Select(async p =>
            {
                try
                {
                    return SongShare.ParseStatus(await http.GetStringAsync($"{p.Url}/status", ct));
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    return null;
                }
            }));
            return (people, answers.Where(a => a != null).ToDictionary(a => a!.Code, a => a!));
        });
    }

    private void RefreshFollowingSoon() => _followingAt = double.NegativeInfinity;

    /// <summary>Followed shares to ask in EXPLORE: on right now, not hidden, and not already one of the player's own sources.</summary>
    private IEnumerable<SourceConfig> FollowedSources() =>
        _following
            .Where(p => _followingStatus.TryGetValue(p.Code, out var s) && s.Online && !_settings.HiddenShares.Contains(p.Code) && p.Code != _songServer.Code)
            .Where(p => _settings.Sources.All(x => x.Url != p.Url))
            .Select(p => new SourceConfig { Url = p.Url, Name = p.Name, Enabled = true, Local = !p.Url.StartsWith("https://", StringComparison.Ordinal), FollowedFrom = p.Username });

    /// <summary>Settings → EXPLORE SOURCES: the people you follow who share, online or when they were last on.</summary>
    private IEnumerable<MenuEntry> FollowingEntries()
    {
        if (!_account.SignedIn)
        {
            yield return new MenuEntry("following", new MenuItem("PEOPLE YOU FOLLOW", "SIGN IN",
                "Sign in, and the songs of people you follow on riffover.com who share show here and in EXPLORE, with no codes needed."), EnterAccountPage);
            yield break;
        }

        // Never-online shares are codes nobody uses yet: nothing to show.
        var shown = _following.Where(p => _followingStatus.TryGetValue(p.Code, out var s) && !s.NeverSeen && p.Code != _songServer.Code).ToList();
        if (shown.Count == 0)
        {
            yield return new MenuEntry("following", new MenuItem("PEOPLE YOU FOLLOW", _followingLoaded ? "NONE SHARING" : "CHECKING…",
                "When someone you follow on riffover.com turns on SHARE MY SONGS, they show here and their songs show in EXPLORE. Or add anyone's share code below."), () => { });
            yield break;
        }

        foreach (var p in shown.OrderByDescending(p => _followingStatus[p.Code].Online).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            var s = _followingStatus[p.Code];
            var hidden = _settings.HiddenShares.Contains(p.Code);
            var state = hidden ? "HIDDEN"
                : s.Online ? $"ONLINE · {s.Songs} SONG{(s.Songs == 1 ? "" : "S")}"
                : $"OFFLINE · {SongShare.Seen(s.LastSeen, DateTime.UtcNow)}";
            var code = p.Code;
            yield return new MenuEntry("follow:" + code, new MenuItem(p.Name.ToUpperInvariant(), state,
                $"@{p.Username}{(p.Friend ? ", a friend" : ", who you follow")}. {(s.Online ? "Their songs show in EXPLORE while their PC is on." : "Their songs show in EXPLORE when their PC is on again.")} Enter {(hidden ? "shows them again" : "hides them from EXPLORE")}."),
                () => ToggleHiddenShare(code, p.Name));
        }
    }

    private void ToggleHiddenShare(string code, string name)
    {
        _crowd.MenuConfirm();
        if (!_settings.HiddenShares.Remove(code))
        {
            _settings.HiddenShares.Add(code);
            Toast($"Hid {name}", "Their songs won't show in EXPLORE. Enter shows them again.");
        }
        else
        {
            Toast($"Showing {name}", "Their songs show in EXPLORE while their PC is on.");
        }

        _settings.Save();
        _hub.SetSources(EffectiveSources());
        _hub.RefreshBrowse();
        _rowsAt = -1;
    }

    // --- Adding a share by its code ----------------------------------------------------

    /// <summary>A share code typed in ADD A SOURCE, as the share's address; null when the text isn't a code.</summary>
    private string? ShareUrlFromCode(string text, out string code)
    {
        if (!SongShare.TryCode(text, out code) || text.Contains('.'))
        {
            return null;
        }

        return SongShare.UrlOf(code);
    }

    /// <summary>Adding a share whose PC is away: it can still be added (it shows when it's back), unless it's never been on.</summary>
    private bool OfferOfflineShare(SourceConfig config, Exception? error)
    {
        if (error?.GetBaseException() is not SourceException { Offline: true } off || !SongShare.IsShareUrl(config.Url, out var code))
        {
            return false;
        }

        if (off.ShareName == null)
        {
            Toast($"No one is sharing with {SongShare.Display(code)} yet", "Check the code with your friend: it works once they turn on SHARE MY SONGS.");
            return true;
        }

        var seen = SongShare.Seen(off.LastSeen, DateTime.UtcNow).ToLowerInvariant();
        config.Name = off.ShareName;
        var manifest = new SourceManifest(off.ShareName, $"A friend's songs, offline right now ({seen}). They show in EXPLORE when their PC is on.", "", "", "",
            Array.Empty<string>(), Array.Empty<string>());
        _addConfirm = (config, manifest, false);
        _menuSel[Phase.Settings] = "confirm";
        Toast($"Add {off.ShareName}?", $"Offline right now ({seen}). Press Enter to add it anyway, or Esc.");
        return true;
    }
}
