using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;
using Riffover.Online;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// STUDIO → PUBLISH: put one version of a song's chart on Explore, signed in (docs/creating-content.md#publish). Every
/// chart you make is a private version until you publish one; publishing a newer version later updates the same
/// listing. Chart only (notes and song.ini): no audio ever leaves this PC. AUTO CHART versions stay private (Explore
/// lists charts people made: a recorded take, an edit, a hand-made chart); the server refuses them too.
///
/// The page lives under YOUR CHARTS' song (<see cref="_versionsKey"/>), opened from the "what next" page, a song's
/// VERSIONS or one version's page. What's published is read from api.riffover.com/me/charts and kept on this PC
/// (<see cref="PublishedStore"/>), so VERSIONS marks the PUBLISHED one and PUBLISH says "UPDATE PUBLISHED · V3 → V5"
/// when a newer version is waiting, offline too. Riffover being unreachable never blocks anything: it says so.
/// </summary>
public partial class Main
{
    private ChartPublisher? _publisher;
    private PublishedStore? _publishedStore;

    /// <summary>The PUBLISH page is open (for <see cref="_versionsKey"/>).</summary>
    private bool _publishOpen;

    /// <summary>The version picked on the PUBLISH page, or null for the default (the one in use, or the newest publishable one).</summary>
    private int? _publishPick;

    /// <summary>Where the PUBLISH page was opened from: the versions page and version open then (both null from the "what next" page).</summary>
    private (string? Key, int? Version) _publishReturn;

    /// <summary>TAKE IT DOWN was pressed once: the next press takes the listing off Explore.</summary>
    private bool _unpublishArmed;

    private Task<PublishResult>? _publishTask;
    private (string Key, int Version, string Title) _publishing;
    private Task<IReadOnlyList<PublishedChart>?>? _publishListTask;
    private Task<PublishOutcome>? _unpublishTask;
    private (string Id, string Title) _unpublishing;
    private double _publishListAt = double.NegativeInfinity;

    /// <summary>The last call to Riffover about published charts didn't get through: the page says RIFFOVER UNREACHABLE.</summary>
    private bool _publishUnreachable;

    private PublishedStore PublishedCharts => _publishedStore ??= new PublishedStore(ProjectSettings.GlobalizePath(ShotRequested ? "user://shot-published.json" : "user://published.json"));

    private ChartPublisher Publisher => _publisher ??= new ChartPublisher(_account);

    /// <summary>The player's published chart for a song (signed in as the account that published it), or null.</summary>
    private PublishedChart? PublishedFor(string key) => _account.SignedIn ? PublishedCharts.For(_account.Username, key) : null;

    /// <summary>A song's published version number on this PC, and the newest version that could replace it.</summary>
    private (PublishedChart? Chart, int? Number, ChartVersion? Newer) PublishInfo(SongEntry song)
    {
        var chart = PublishedFor(song.TrackKey);
        if (chart == null || !CanVersion(song))
        {
            return (chart, chart?.Version, null);
        }

        var versions = VersionsOf(song.Path).List;
        return (chart, PublishState.PublishedNumber(chart, versions), PublishState.NewerThanPublished(chart, versions));
    }

    /// <summary>"PUBLISHED V3" / "V5 NEWER THAN PUBLISHED" / "" for a song's row in YOUR CHARTS.</summary>
    private string PublishBadge(SongEntry song)
    {
        var (chart, number, newer) = PublishInfo(song);
        if (chart == null)
        {
            return "";
        }

        return newer != null ? $"V{newer.Number} NEWER THAN PUBLISHED" : chart.Pending ? $"V{number} IN REVIEW" : chart.Rejected ? "NOT APPROVED" : $"PUBLISHED V{number}";
    }

    // --- Frame loop ---------------------------------------------------------------

    /// <summary>Finishes publishing calls, and reads what's published when STUDIO is open (every five minutes at most). Never waits.</summary>
    private void TickPublish()
    {
        if (_publishTask is { IsCompleted: true } publish)
        {
            _publishTask = null;
            FinishPublish(publish.IsCompletedSuccessfully ? publish.Result : new PublishResult(PublishOutcome.Unreachable));
        }

        if (_unpublishTask is { IsCompleted: true } unpublish)
        {
            _unpublishTask = null;
            FinishUnpublish(unpublish.IsCompletedSuccessfully ? unpublish.Result : PublishOutcome.Unreachable);
        }

        if (_publishListTask is { IsCompleted: true } listed)
        {
            _publishListTask = null;
            var list = listed.IsCompletedSuccessfully ? listed.Result : null;
            _publishUnreachable = list == null && _account.SignedIn;
            if (list != null && _account.SignedIn)
            {
                PublishedCharts.Replace(_account.Username, list);
            }
        }

        if (_shot == null && _phase == Phase.Studio && _account.SignedIn && _publishListTask == null && _publishTask == null && Now - _publishListAt > 300)
        {
            _publishListAt = Now;
            _publishListTask = Task.Run(() => Publisher.ListAsync(_accountCts.Token));
        }
    }

    /// <summary>
    /// PUBLISH for a song's menus ("what next", VERSIONS, a version's page): "UPDATE PUBLISHED · V3 → V5" when a newer
    /// version than the published one is waiting. Opens the PUBLISH page, on <paramref name="version"/> when given.
    /// </summary>
    private MenuEntry PublishEntry(string key, int? version = null)
    {
        if (SongByKey(key) is not { } song || !CanVersion(song))
        {
            return new MenuEntry("publish", new MenuItem("PUBLISH", Hint: "Adding it to your setlist…", Enabled: false));
        }

        var (chart, number, newer) = PublishInfo(song);
        var any = Publishable(VersionsOf(song.Path).List).Count > 0;
        if (chart != null && newer != null && !chart.Rejected)
        {
            return new MenuEntry("publish", new MenuItem($"UPDATE PUBLISHED · V{number} → V{newer.Number}", Badge: chart.Pending ? $"V{number} IN REVIEW" : $"V{number} ON EXPLORE",
                Hint: $"Explore has version {number} of “{Short(song.Title)}”; version {newer.Number} is newer. Publish it and the same listing updates: players who got version {number} see UPDATE AVAILABLE."),
                () => OpenPublish(key, version ?? newer.Number));
        }

        var badge = chart == null ? "" : chart.Rejected ? "NOT APPROVED" : chart.Pending ? $"V{number} IN REVIEW" : $"PUBLISHED V{number}";
        var hint = chart != null
            ? $"Version {number} is {(chart.Pending ? "waiting for review" : chart.Rejected ? "not approved" : "on Explore")}. Open PUBLISH to see it, publish another version or take it down."
            : !_account.SignedIn ? "Signed in, put a version of this chart on EXPLORE with your name on it (the chart only, never the audio). Every version stays private until you do."
            : any ? "Put a version of this chart on EXPLORE with your name on it: the chart only, never the audio. Every version stays private until you do, and publishing a newer one later updates the same listing."
            : NothingToPublish;
        return new MenuEntry("publish", new MenuItem("PUBLISH", Badge: badge, Hint: hint), () => OpenPublish(key, version));
    }

    /// <summary>PUBLISH on one version's page: publish this one, update the listing to it, or say it's the one published.</summary>
    private MenuEntry PublishVersionEntry(SongEntry song, ChartVersion version)
    {
        var (chart, number, _) = PublishInfo(song);
        var n = version.Number;
        if (PublishRequest.WhyNot(version) is { Length: > 0 } why)
        {
            return new MenuEntry("publish", new MenuItem("PUBLISH THIS ONE", Enabled: false,
                Hint: $"{why}. Explore lists charts you made in STUDIO: a recorded take, or your edit of your own chart."));
        }

        if (chart != null && !chart.Rejected && (chart.VersionSha256 == version.Sha256 || number == n))
        {
            return new MenuEntry("publish", new MenuItem("PUBLISHED", Badge: chart.Pending ? "IN REVIEW" : "ON EXPLORE",
                Hint: $"This is the version on Explore{(chart.Pending ? ", waiting for review" : "")}. Open PUBLISH to see it or take it down."), () => OpenPublish(song.TrackKey, n));
        }

        return chart != null && !chart.Rejected
            ? new MenuEntry("publish", new MenuItem($"UPDATE PUBLISHED · V{number} → V{n}",
                Hint: $"Explore's listing changes to version {n}, and players who got version {number} see UPDATE AVAILABLE. {PublishTerms}"), () => OpenPublish(song.TrackKey, n))
            : new MenuEntry("publish", new MenuItem("PUBLISH THIS ONE",
                Hint: $"Put version {n} on Explore with your name on it, after a quick review. {PublishTerms}"), () => OpenPublish(song.TrackKey, n));
    }

    // --- Opening and closing ---------------------------------------------------------

    /// <summary>Opens PUBLISH for a song, on a version (or the default one).</summary>
    private void OpenPublish(string key, int? version = null)
    {
        if (SongByKey(key) is not { } song || !CanVersion(song))
        {
            return;
        }

        KeepCurrentVersion(song);
        _publishReturn = (_versionsKey, _versionOpen);
        _versionsKey = key;
        _publishOpen = true;
        _publishPick = version;
        _unpublishArmed = false;
        _menuSel.Remove(Phase.Studio);
        _publishListAt = double.NegativeInfinity; // read what's published again, now
    }

    /// <summary>Back from PUBLISH to where it was opened from. True when it was open.</summary>
    private bool ClosePublish()
    {
        if (!_publishOpen)
        {
            return false;
        }

        if (_unpublishArmed)
        {
            _unpublishArmed = false;
            return true;
        }

        _publishOpen = false;
        (_versionsKey, _versionOpen) = _publishReturn;
        _menuSel[Phase.Studio] = "publish";
        return true;
    }

    // --- The page ----------------------------------------------------------------------

    /// <summary>The versions PUBLISH can send, newest first.</summary>
    private static List<ChartVersion> Publishable(IReadOnlyList<ChartVersion> versions) => versions.Where(v => PublishRequest.WhyNot(v).Length == 0).ToList();

    /// <summary>The version PUBLISH would send: the one picked, else the one in use when it's publishable, else the newest publishable one.</summary>
    private ChartVersion? PublishTarget(SongEntry song)
    {
        var (versions, inUse) = VersionsOf(song.Path);
        var ok = Publishable(versions);
        return ok.FirstOrDefault(v => v.Number == _publishPick) ?? ok.FirstOrDefault(v => v.Number == inUse) ?? ok.FirstOrDefault();
    }

    /// <summary>Why a song has no version PUBLISH can send.</summary>
    private const string NothingToPublish =
        "Explore lists charts you made: RECORD OVER IT and keep a take, or EDIT IT and save, then publish that version. AUTO CHART versions stay private, and a chart that came with a download is someone else's to share.";

    /// <summary>The short note every publish shows: what goes up, what never does.</summary>
    private const string PublishTerms =
        "Only the chart goes up (notes and song.ini), never audio.";

    private List<MenuEntry> PublishMenu(string key)
    {
        var list = new List<MenuEntry>();
        if (SongByKey(key) is not { } song || !CanVersion(song))
        {
            list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
            return list;
        }

        var (versions, _) = VersionsOf(song.Path);
        var ok = Publishable(versions);
        var target = PublishTarget(song);
        var (published, publishedNumber, _) = PublishInfo(song);
        var busy = _publishTask != null && _publishing.Key == key;
        if (!_account.SignedIn)
        {
            list.Add(new MenuEntry("signin", new MenuItem("SIGN IN TO PUBLISH",
                Hint: $"Your chart goes on Explore under your name, so sign in first: with a code, no password typed here. {PublishTerms}"),
                SignInFromMenu));
        }
        else if (target == null)
        {
            list.Add(new MenuEntry("publish", new MenuItem("NOTHING TO PUBLISH YET", Enabled: false, Hint: NothingToPublish)));
        }
        else if (busy)
        {
            list.Add(new MenuEntry("publish", new MenuItem("PUBLISHING…", Enabled: false, Hint: $"Sending version {_publishing.Version} to riffover.com. You can leave this page; it carries on.")));
        }
        else if (published != null && publishedNumber == target.Number && published.VersionSha256 == target.Sha256 && !published.Rejected)
        {
            list.Add(new MenuEntry("publish", new MenuItem($"VERSION {target.Number} IS PUBLISHED", Enabled: false,
                Hint: published.Pending
                    ? $"Version {target.Number} is waiting for a quick review; it's on Explore once it's approved. Make a newer version and PUBLISH updates the same listing."
                    : $"Explore has version {target.Number}. Make a newer version (RECORD OVER IT or EDIT IT) and PUBLISH updates the same listing: players who got it see UPDATE AVAILABLE.")));
        }
        else
        {
            var update = published != null && !published.Rejected;
            var label = update ? $"UPDATE PUBLISHED · V{publishedNumber} → V{target.Number}" : $"PUBLISH VERSION {target.Number}";
            var hint = update
                ? $"Explore's listing of “{Short(song.Title)}” changes to version {target.Number} ({VersionHow.Label(target.How).ToLowerInvariant()}), and players who got version {publishedNumber} see UPDATE AVAILABLE. {PublishTerms}"
                : published?.Rejected == true
                    ? $"Version {publishedNumber} wasn't approved{(published.RejectReason is { Length: > 0 } why ? $": “{why}”" : "")}. Publishing version {target.Number} sends it for review again. {PublishTerms}"
                    : $"Version {target.Number} ({VersionHow.Label(target.How).ToLowerInvariant()}) goes on Explore with your name on it, after a quick review. Publish a newer version later and it updates the same listing. {PublishTerms}";
            var version = target;
            list.Add(new MenuEntry("publish", new MenuItem(label, Hint: hint), () => StartPublish(song, version)));
        }

        if (ok.Count > 1)
        {
            list.Add(new MenuEntry("pick", new MenuItem("PICK ANOTHER VERSION", Badge: target != null ? $"V{target.Number} · {VersionHow.Label(target.How)}" : "",
                Hint: $"Choose which version to publish: {string.Join(", ", ok.Select(v => $"version {v.Number} ({VersionHow.Label(v.How).ToLowerInvariant()})"))}. Takes and edits only: AUTO CHART versions stay private."),
                () =>
                {
                    var at = target == null ? -1 : ok.FindIndex(v => v.Number == target.Number);
                    _publishPick = ok[(at + 1) % ok.Count].Number;
                    _crowd.MenuMove();
                }));
        }

        if (published != null)
        {
            var url = published.Url;
            list.Add(new MenuEntry("view", new MenuItem("SEE IT ON RIFFOVER.COM", Hint: "Opens the listing in your browser: what Explore shows, its review status and its version."),
                () => OS.ShellOpen(url)));
            var chart = published;
            list.Add(_unpublishTask != null
                ? new MenuEntry("takedown", new MenuItem("TAKING IT DOWN…", Enabled: false))
                : new MenuEntry("takedown", new MenuItem(_unpublishArmed ? "PRESS AGAIN TO TAKE IT DOWN" : "TAKE IT DOWN",
                    Hint: "Removes the listing from Explore for good. Your versions stay on this PC, and players who got it keep their copy. You can publish again any time (it starts a new listing and a new review)."),
                    () => TakeDown(song, chart)));
        }

        list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
        return list;
    }

    private void StartPublish(SongEntry song, ChartVersion version)
    {
        if (_publishTask != null)
        {
            return;
        }

        var request = PublishRequest.From(version, song.TrackKey, song.Title, song.Artist, song.DurationSec, out var error);
        if (request == null)
        {
            _crowd.MenuBack();
            Toast("Can't publish that version", error + ".");
            return;
        }

        _crowd.MenuConfirm();
        _publishing = (song.TrackKey, version.Number, song.Title);
        GD.Print($"[publish] sending {song.TrackKey} version {version.Number} ({version.How}, {request.Chart.Length} bytes)");
        _publishTask = Task.Run(() => Publisher.PublishAsync(request, _accountCts.Token));
    }

    private void FinishPublish(PublishResult r)
    {
        var (key, number, title) = _publishing;
        GD.Print($"[publish] {key} version {number}: {r.Outcome} {r.Message}");
        switch (r.Outcome)
        {
            case PublishOutcome.Ok when r.Chart != null:
                _publishUnreachable = false;
                PublishedCharts.Put(_account.Username, r.Chart);
                Toast(!r.Changed ? $"Version {number} is already published"
                        : r.Chart.Approved ? $"Explore has version {number} now" : $"Published version {number}",
                    !r.Changed ? $"Nothing to send: Explore's listing of “{Short(title)}” is that version."
                    : r.Chart.Approved ? $"“{Short(title)}” is updated{(r.PreviousVersion is { } was ? $" from version {was}" : "")}. Players who got it see UPDATE AVAILABLE."
                    : r.Created ? $"“{Short(title)}” is on Explore once it's approved (a quick review). Settings → Uploads on riffover.com shows where it is."
                    : $"“{Short(title)}” is waiting for review with version {number}.");
                break;
            case PublishOutcome.SignedOut:
                Toast("Sign in to publish", "Your riffover.com account signed this game out. Sign in again from Settings → ACCOUNT.");
                break;
            case PublishOutcome.Refused:
                Toast("Riffover didn't publish it", r.Message);
                break;
            default:
                _publishUnreachable = true;
                Toast("RIFFOVER UNREACHABLE", $"Version {number} wasn't sent. Your versions are safe on this PC; publish again when riffover.com can be reached.");
                break;
        }
    }

    private void TakeDown(SongEntry song, PublishedChart chart)
    {
        if (!_unpublishArmed)
        {
            _unpublishArmed = true;
            _crowd.MenuBack();
            return;
        }

        _unpublishArmed = false;
        _crowd.MenuBack();
        _unpublishing = (chart.Id, song.Title);
        var id = chart.Id;
        _unpublishTask = Task.Run(() => Publisher.UnpublishAsync(id, _accountCts.Token));
    }

    private void FinishUnpublish(PublishOutcome outcome)
    {
        var (id, title) = _unpublishing;
        if (outcome == PublishOutcome.Ok)
        {
            PublishedCharts.Remove(id);
            Toast($"Took “{Short(title)}” off Explore", "Your versions stay on this PC. Publish again any time.");
            return;
        }

        _publishUnreachable = outcome == PublishOutcome.Unreachable;
        Toast(outcome == PublishOutcome.Unreachable ? "RIFFOVER UNREACHABLE" : "Couldn't take it down", "It's still on Explore. Try again in a moment.");
    }

    /// <summary>The side card on the PUBLISH page, or null when it isn't open.</summary>
    private StudioCard? PublishCard()
    {
        if (!_publishOpen || _versionsKey is not { } key || SongByKey(key) is not { } song)
        {
            return null;
        }

        var target = CanVersion(song) ? PublishTarget(song) : null;
        var (published, number, newer) = PublishInfo(song);
        var sub = target != null ? $"VERSION {target.Number}  ·  {VersionHow.Label(target.How)}" : "NO VERSION TO PUBLISH";
        var (status, good) =
            !_account.SignedIn ? ("NOT SIGNED IN", false)
            : _publishTask != null && _publishing.Key == key ? ("PUBLISHING…", true)
            : _publishUnreachable ? ("RIFFOVER UNREACHABLE", false)
            : published == null ? ("NOT PUBLISHED", false)
            : published.Rejected ? ($"V{number} NOT APPROVED", false)
            : published.Pending ? ($"V{number} WAITING FOR REVIEW", true)
            : newer != null ? ($"ON EXPLORE · V{number} · V{newer.Number} IS NEWER", true)
            : ($"ON EXPLORE · V{number}", true);
        var hint = _publishUnreachable && _account.SignedIn
            ? "Riffover can't be reached right now, so this shows what was published when it last could. Everything here keeps working; publishing waits until it's back."
            : "Every version stays private on this PC until you publish one. Publishing a newer version updates the same Explore listing, never a second one.";
        return new StudioCard("PUBLISH", song.Title, sub, status, good, hint);
    }
}
