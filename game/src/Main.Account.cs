using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;
using Riffover.Online;
using Riffover.Platform;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// The riffover.com account: Settings → ACCOUNT (sign in with a code, the device flow), recording each run
/// as a replay, and uploading replays in the background (docs/accounts-and-scores.md). None of it is needed
/// to play: replays are saved on this PC whether anyone is signed in or not, uploads wait for a sign-in and
/// a connection, and every failure only changes the small status line.
/// </summary>
public partial class Main
{
    private AccountClient _account = null!;
    private ReplayQueue _replayQueue = null!;
    private ReplayUploader _uploader = null!;
    private readonly CancellationTokenSource _accountCts = new();

    /// <summary>The run being played, recorded next to each judge call. Null when not recording (shots, nothing loaded).</summary>
    private ReplayRecorder? _replayRec;

    // Sign-in in progress: the task that asks for a code and then polls, and the code once it's there.
    private CancellationTokenSource? _signInCts;
    private Task<SignInOutcome>? _signInTask;
    private volatile DeviceAuthorization? _signInAuth;
    private DeviceAuthorization? _signInShown;
    private bool[,]? _signInQr;

    private Task? _uploadTask;
    private double _uploadCheckAt;
    private volatile bool _remoteSignOut;
    private string _accountStatus = "";
    private double _accountStatusAt = double.NegativeInfinity;

    private static bool ShotRequested => OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--shot=", StringComparison.Ordinal));

    private void InitAccount()
    {
        // Every API response is read for riffover.com telling an old build to update (ServerSupport, Main.Update.cs).
        var http = new System.Net.Http.HttpClient(new ServerSupportHandler(new System.Net.Http.HttpClientHandler())) { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Riffover/{ThisBuild.Label}");

        // Screenshots never touch the real sign-in or the network.
        ITokenStore store = ShotRequested ? new MemoryTokenStore() : TokenStores.Create(ProjectSettings.GlobalizePath("user://account.bin"));
        SetAccount(new AccountClient(http, AccountClient.DefaultApiBase, store));
        _replayQueue = new ReplayQueue(ProjectSettings.GlobalizePath(ShotRequested ? "user://shot-replays" : "user://replays"));
        _uploader = new ReplayUploader(_replayQueue, _account);
        GD.Print($"[account] {(_account.SignedIn ? "signed in" : "not signed in")}, {_replayQueue.PendingCount} replay(s) waiting, api {_account.ApiBase}"
            + (_account.Persistent ? "" : " (sign-in kept for this session only)"));
    }

    private void SetAccount(AccountClient account)
    {
        _account = account;
        _account.SignedOutRemotely += () => _remoteSignOut = true;
        if (_uploader != null)
        {
            _uploader = new ReplayUploader(_replayQueue, _account);
        }
    }

    private void DisposeAccount()
    {
        _accountCts.Cancel();
        _signInCts?.Cancel();
    }

    /// <summary>The website for this API: riffover.com for api.riffover.com, the same host for a local copy (…/api stripped).</summary>
    private string SiteBase
    {
        get
        {
            if (!Uri.TryCreate(_account.ApiBase, UriKind.Absolute, out var api))
            {
                return "https://riffover.com";
            }

            var host = api.Host.StartsWith("api.", StringComparison.Ordinal) ? api.Host[4..] : api.Host;
            var port = api.IsDefaultPort ? "" : $":{api.Port}";
            return $"{api.Scheme}://{host}{port}";
        }
    }

    // --- Frame loop -------------------------------------------------------------

    private void TickAccount()
    {
        var now = Now;
        if (_remoteSignOut)
        {
            _remoteSignOut = false;
            Toast("Signed out from riffover.com", "Keep playing: your scores wait on this PC until you sign in again.");
            GD.Print("[account] signed out from the website");
        }

        // A code arrived: open the sign-in page with it filled in, and draw its QR code.
        if (_signInAuth is { } auth && !ReferenceEquals(auth, _signInShown))
        {
            ShowSignInCode(auth, openBrowser: true);
        }

        if (_signInTask is { IsCompleted: true } done)
        {
            FinishSignIn(done);
        }

        // Upload when it's quiet: never during a song, at most every few seconds.
        if (_shot == null && now >= _uploadCheckAt && _phase is not (Phase.Playing or Phase.Intro or Phase.Paused))
        {
            _uploadCheckAt = now + 5;
            if (_uploadTask is null or { IsCompleted: true } && _uploader.Due)
            {
                var ct = _accountCts.Token;
                _uploadTask = Task.Run(async () =>
                {
                    var before = _uploader.LastResult;
                    await _uploader.TickAsync(ct);
                    if (_uploader.LastResult.Length > 0 && _uploader.LastResult != before)
                    {
                        GD.Print($"[replay] {_uploader.LastResult}");
                    }
                }, ct);
            }
        }

        if (_shot == null)
        {
            TickRatings();
        }
    }

    /// <summary>The status line, recomputed once a second (it counts files on disk).</summary>
    private string AccountStatus
    {
        get
        {
            if (Now - _accountStatusAt >= 1 || _accountStatus.Length == 0)
            {
                _accountStatus = _uploader.Status;
                _accountStatusAt = Now;
            }

            return _accountStatus;
        }
    }

    // --- Signing in ------------------------------------------------------------

    private static string DevicePlatform => OS.GetName() switch
    {
        "macOS" => "macos",
        "Linux" or "FreeBSD" => "linux",
        _ => "windows",
    };

    private void BeginSignIn()
    {
        if (_signInTask != null || _account.SignedIn)
        {
            return;
        }

        _signInCts = new CancellationTokenSource();
        var ct = _signInCts.Token;
        var account = _account;
        var device = $"Riffover on {OS.GetName()}";
        _signInTask = Task.Run(async () =>
        {
            var auth = await account.StartAsync(device, DevicePlatform, ct);
            _signInAuth = auth;
            return await account.PollAsync(auth, ct);
        }, ct);
        GD.Print("[account] sign-in started");
    }

    private void ShowSignInCode(DeviceAuthorization auth, bool openBrowser)
    {
        _signInShown = auth;
        try
        {
            _signInQr = QrCode.Encode(auth.VerificationUriComplete).Modules;
        }
        catch (ArgumentException)
        {
            _signInQr = null; // too long for the encoder: the code and the address still work
        }

        if (_devSignIn)
        {
            // --sign-in (builds run from source): the code goes to the log for whoever approves it; no browser opens.
            GD.Print($"[account] sign-in code {auth.UserCode} at {auth.VerificationUri}");
            return;
        }

        if (openBrowser)
        {
            OS.ShellOpen(auth.VerificationUriComplete);
        }
    }

    private void CancelSignIn()
    {
        _signInCts?.Cancel();
        ClearSignIn();
        _menuSel[Phase.Settings] = "signin";
    }

    private void ClearSignIn()
    {
        _signInCts = null;
        _signInTask = null;
        _signInAuth = null;
        _signInShown = null;
        _signInQr = null;
    }

    private void FinishSignIn(Task<SignInOutcome> task)
    {
        var outcome = task.IsCompletedSuccessfully ? task.Result : task.IsCanceled ? SignInOutcome.Cancelled : SignInOutcome.Failed;
        var error = task.Exception?.GetBaseException();
        ClearSignIn();
        GD.Print($"[account] sign-in {outcome}{(error != null ? $": {error.GetType().Name}" : "")}");
        switch (outcome)
        {
            case SignInOutcome.SignedIn:
                _uploader.SignedOutRemotely = false;
                _uploader.Wake();
                _uploadCheckAt = 0;
                Toast($"Signed in as {_account.DisplayName}", "Your scores upload to riffover.com in the background.");
                _menuSel[Phase.Settings] = "profile";
                break;
            case SignInOutcome.Denied:
                Toast("Sign-in turned down", "Nothing was linked. Choose SIGN IN to try again.");
                break;
            case SignInOutcome.Expired:
                Toast("The code ran out", "Choose SIGN IN for a new one.");
                break;
            case SignInOutcome.Failed when error is HttpRequestException or TaskCanceledException:
                Toast("Couldn't reach riffover.com", "Try again in a bit. Playing never needs it.");
                break;
            case SignInOutcome.Failed:
                Toast("Sign-in didn't work", "Choose SIGN IN to try again.");
                break;
        }
    }

    private void SignOut()
    {
        var account = _account;
        _ = Task.Run(() => account.SignOutAsync(CancellationToken.None));
        _uploader.SignedOutRemotely = false;
        _menuSel[Phase.Settings] = "signin";
        Toast("Signed out", "Scores you play stay on this PC until you sign in again.");
        GD.Print("[account] signed out");
    }

    // --- Settings → ACCOUNT ------------------------------------------------------

    /// <summary>Whether the ACCOUNT page was opened from the main menu's SIGN IN, so Back goes there.</summary>
    private bool _accountFromMenu;

    private void EnterAccountPage()
    {
        _accountFromMenu = false;
        _phase = Phase.Settings;
        _settingsPage = SettingsPage.Account;
        _menuSel.Remove(Phase.Settings);
    }

    /// <summary>The main menu's SIGN IN: the ACCOUNT page, with signing in already started.</summary>
    private void SignInFromMenu()
    {
        EnterAccountPage();
        _accountFromMenu = true;
        BeginSignIn();
    }

    private void AccountBack()
    {
        _crowd.MenuBack();
        if (_signInTask != null)
        {
            CancelSignIn();
            if (!_accountFromMenu)
            {
                return; // back on the ACCOUNT page; from the main menu, one Back goes all the way home
            }
        }

        if (_accountFromMenu)
        {
            _accountFromMenu = false;
            _settingsPage = SettingsPage.Main;
            _phase = Phase.Menu;
            _menuSel[Phase.Menu] = _account.SignedIn ? "setlist" : "signin";
            return;
        }

        _settingsPage = SettingsPage.Main;
        _menuSel[Phase.Settings] = "account";
    }

    /// <summary>The ACCOUNT row on the main settings page.</summary>
    private MenuEntry AccountEntry() => new("account", new MenuItem("ACCOUNT", _account.SignedIn ? _account.DisplayName.ToUpperInvariant() : "NOT SIGNED IN",
        "Your riffover.com account, for leaderboards and your profile. Playing never needs it: scores are saved on this PC either way."), EnterAccountPage);

    /// <summary>The settings menu with ACCOUNT added before SOURCES.</summary>
    private List<MenuEntry> WithAccountEntry(List<MenuEntry> entries)
    {
        var at = entries.FindIndex(e => e.Id == "sources");
        entries.Insert(at >= 0 ? at : Math.Max(0, entries.Count - 1), AccountEntry());
        return entries;
    }

    private List<MenuEntry> AccountMenu()
    {
        var list = new List<MenuEntry>();
        if (_account.SignedIn)
        {
            var who = _account.Username.Length > 0 ? $"@{_account.Username}" : "";
            list.Add(new MenuEntry("name", new MenuItem("SIGNED IN", _account.DisplayName.ToUpperInvariant(),
                $"Signed in as {_account.DisplayName}{(who.Length > 0 ? $" ({who})" : "")}. Scores you play upload to riffover.com in the background and go on the boards once the site has checked them."
                + (_account.Persistent || _shot != null ? "" : " This build keeps the sign-in until the game closes."))));
            list.Add(new MenuEntry("profile", new MenuItem("VIEW PROFILE", "", "Opens your profile on riffover.com in your browser.", Enabled: _account.Username.Length > 0),
                () => OS.ShellOpen($"{SiteBase}/u/{Uri.EscapeDataString(_account.Username)}")));
            list.Add(new MenuEntry("signout", new MenuItem("SIGN OUT", "", "Signs this game out of riffover.com. Scores you play stay on this PC and upload when you sign in again."),
                SignOut));
        }
        else if (_signInShown is { } auth)
        {
            var page = auth.VerificationUri.Replace("https://", "").Replace("http://", "");
            list.Add(new MenuEntry("code", new MenuItem("YOUR CODE", auth.UserCode,
                $"Opened in your browser: sign in at {page} and confirm this code. Waiting…"),
                () => OS.ShellOpen(auth.VerificationUriComplete)));
            list.Add(new MenuEntry("cancel", new MenuItem("CANCEL", "", "Stop signing in. Nothing is linked."), CancelSignIn));
        }
        else
        {
            var starting = _signInTask != null;
            list.Add(new MenuEntry("signin", new MenuItem("SIGN IN", starting ? "CONNECTING…" : "",
                "Link this game to your riffover.com account so your scores go on the leaderboards. Opens riffover.com/link with a code to confirm; no password is typed here."),
                BeginSignIn));
            if (starting)
            {
                list.Add(new MenuEntry("cancel", new MenuItem("CANCEL", "", "Stop signing in."), CancelSignIn));
            }
        }

        var status = AccountStatus;
        list.Add(new MenuEntry("status", new MenuItem("SCORES", status.StartsWith("SCORES: ", StringComparison.Ordinal) ? status["SCORES: ".Length..] : status,
            "Every run is saved on this PC as a replay. When you're signed in they upload by themselves, one at a time, whenever riffover.com can be reached. Choose this to try now."),
            () =>
            {
                _uploader.Wake();
                _uploadCheckAt = 0;
            }));
        list.Add(new MenuEntry("back", new MenuItem("BACK"), AccountBack));
        return list;
    }

    // --- Recording ----------------------------------------------------------------

    private static readonly Regex OfficialId = new("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Where the chart came from, as the scores API names it: official:&lt;catalog id&gt;, community:&lt;listing
    /// id&gt;, imported (a songs-folder chart) or learned (charted by this game). The server only ranks
    /// charts it can check, so this decides which board a run lands on.
    /// </summary>
    internal static string ReplaySource(Chart chart)
    {
        var p = chart.Provenance;
        if (p?.ListingId is { Length: > 0 } listing)
        {
            if (listing.StartsWith(DeepLink.CommunityPrefix, StringComparison.Ordinal))
            {
                var id = listing[DeepLink.CommunityPrefix.Length..];
                return Guid.TryParseExact(id, "D", out _) ? $"community:{id.ToLowerInvariant()}" : "learned";
            }

            return OfficialId.IsMatch(listing) ? $"official:{listing}" : "learned";
        }

        return p?.ImportedFrom != null ? "imported" : "learned";
    }

    /// <summary>Called right after the judge loads a run (not a resume): start a fresh recording of it.</summary>
    private void StartReplay(Chart chart, double playableFrom)
    {
        _replayRec = null;
        _lastReplay = null;
        if (_shot != null || Rewatching || _lobby.Watching || AccountPlay.Seat.OnVocals)
        {
            return; // a sung run keeps its score on this PC: replays are notes struck, judged again by the server
        }

        try
        {
            _replayRec = new ReplayRecorder(new Replay
            {
                Game = ThisBuild.Label,
                Title = _songSnap.Title,
                Artist = _songSnap.Artist,
                Source = ReplaySource(chart),
                Chart = JudgeChart.From(chart, AccountPlay.Part.Instrument, AccountPlay.Part.Difficulty),
                Leniency = _settings.Leniency,
                NoFail = NoFail,
                OffsetMs = (int)Math.Round(_settings.AudioOffsetMs),
                PlayableFrom = Replay.Micros(playableFrom),
            });
        }
        catch (Exception e)
        {
            // Recording is a bonus: a chart it can't describe still plays.
            GD.PushWarning($"[replay] not recording this run: {e.Message}");
        }
    }

    /// <summary>
    /// Close the recording and save it to replays/pending for the uploader. Runs with no input or no notes
    /// aren't worth a file. Local scores (scores.json) are kept as before, separately.
    /// </summary>
    private void FinishReplay(string outcome, double endedAt)
    {
        var rec = _replayRec;
        _replayRec = null;
        if (rec == null || rec.Replay.Events.Count == 0 || rec.Replay.Chart.Notes.Length == 0)
        {
            return;
        }

        if (!_run.Uploads(_lobby, _lobby.AccountSeat))
        {
            GD.Print($"[replay] not saved: {(_run.Modified ? "played with modifiers" : "the difficulty changed mid-song, so this run is unranked")}");
            return; // the server judges a replay at one difficulty; a mixed run is never queued
        }

        var judge = AccountPlay.Judge;
        var pct = (int)Math.Round(judge.Accuracy * 100);
        var replay = rec.Finish(endedAt, outcome, judge.Score, pct, judge.MaxStreak);
        _lastReplay = replay; // to watch from the results (Main.Replays.cs)
        try
        {
            _replayQueue.Save(replay);
            _uploader.Wake();
            _accountStatusAt = double.NegativeInfinity;
            GD.Print($"[replay] saved {replay.Id}: {outcome}, {replay.Events.Count} inputs, {replay.Source}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[replay] couldn't save: {e.Message}");
        }
    }
}
