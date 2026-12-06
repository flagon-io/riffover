using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Riffover.Bridge;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// STUDIO → YOUR CHARTS: every version of the songs you chart (<see cref="ChartVersions"/>). Charting again makes a new
/// version and keeps the old one; USE THIS ONE picks the version PLAY uses (the newest isn't always best), DELETE clears
/// out the ones you don't need, with the space each takes shown, and DELETE SONG (or Del / Select on the list) removes
/// the song and every version in one go. Both ask first, in the confirmation dialog (Main.Confirm.cs). Scores are kept
/// per version, and the song's best (on any version) says which version it was set on.
/// </summary>
public partial class Main
{
    /// <summary>YOUR CHARTS' list of songs is open.</summary>
    private bool _chartsList;

    /// <summary>The song whose versions page is open (its track key), or null.</summary>
    private string? _versionsKey;

    /// <summary>The version whose own page is open, or null.</summary>
    private int? _versionOpen;

    /// <summary>Each song folder's versions and the one in use, read once (the menus rebuild every frame).</summary>
    private readonly Dictionary<string, (IReadOnlyList<ChartVersion> List, int? InUse)> _versionInfo = new(StringComparer.OrdinalIgnoreCase);

    private (IReadOnlyList<ChartVersion> List, int? InUse) VersionsOf(string dir)
    {
        if (!_versionInfo.TryGetValue(dir, out var info))
        {
            var list = ChartVersions.List(dir);
            var hash = ChartVersions.CurrentHash(dir);
            info = (list, list.FirstOrDefault(v => v.Sha256 == hash)?.Number);
            _versionInfo[dir] = info;
        }

        return info;
    }

    private void VersionsChanged() => _versionInfo.Clear();

    /// <summary>Songs that can have versions: the library's own song folders (learned or downloaded), not imports.</summary>
    private static bool CanVersion(SongEntry song) => !song.Imported && Directory.Exists(song.Path);

    /// <summary>
    /// The chart PLAY uses came from Riffover's own charter (including charts from before charts recorded how they were
    /// made). Only those are offered AUTO CHART AGAIN: a hand-made, imported, recorded or edited chart is someone's work,
    /// and charting it by machine would be a step down, so the game never nudges toward it.
    /// </summary>
    private static bool AutoCharted(SongEntry? song) => song != null && (song.Provenance == null
        ? !song.Imported
        : HowMade(song.Provenance).How == VersionHow.AutoChart);

    /// <summary>How a song's current chart was made, from its provenance.</summary>
    private static (string How, string Charter) HowMade(Provenance? p) => p switch
    {
        { Generator.Id: TakeRecorder.GeneratorId } => (VersionHow.Take, ""),
        { Generator.Id: ChartEdit.GeneratorId } => (VersionHow.Edit, ""),
        { Origin: ChartOrigin.Generated } => (VersionHow.AutoChart, p.Generator?.Version ?? ""),
        _ => (VersionHow.HandMade, ""),
    };

    /// <summary>Keeps the song's current chart as a version (a no-op when it already is one). Before charting again, and on opening its versions.</summary>
    private void KeepCurrentVersion(SongEntry song)
    {
        if (!CanVersion(song))
        {
            return;
        }

        try
        {
            var (how, charter) = HowMade(song.Provenance);
            ChartVersions.SaveCurrent(song.Path, how, charter, song.LearnedAt);
        }
        catch (Exception ex)
        {
            Godot.GD.PrintErr($"[versions] couldn't keep the current chart of {song.TrackKey}: {ex.Message}");
        }

        VersionsChanged();
    }

    /// <summary>The version of the chart being played (scores are filed under it), or null when the song has no versions.</summary>
    private int? _playingVersion;

    /// <summary>A chart just made by AUTO CHART: kept as the song's newest version (it's also the one in use).</summary>
    private void KeepNewVersion(string songDir)
    {
        try
        {
            if (Directory.Exists(songDir))
            {
                ChartVersions.SaveCurrent(songDir, VersionHow.AutoChart, Charts.Learn.ChartGenerator.GeneratorVersion);
            }
        }
        catch (Exception ex)
        {
            Godot.GD.PrintErr($"[versions] couldn't keep the new chart in {songDir}: {ex.Message}");
        }

        VersionsChanged();
    }

    /// <summary>The version of a song PLAY would use now, for filing scores; null when it has no versions.</summary>
    private int? VersionInUse(SongEntry song) => CanVersion(song) ? VersionsOf(song.Path).InUse : null;

    private SongEntry? SongByKey(string key) => _library.FirstOrDefault(s => s.TrackKey == key);

    private void OpenChartsList()
    {
        _chartsList = true;
        _menuSel.Remove(Phase.Studio);
    }

    private void OpenVersions(string key)
    {
        if (SongByKey(key) is { } song)
        {
            KeepCurrentVersion(song);
        }

        _versionsKey = key;
        _versionOpen = null;
        _menuSel.Remove(Phase.Studio);
    }

    private void OpenVersion(int number)
    {
        _versionOpen = number;
        _menuSel.Remove(Phase.Studio);
    }

    /// <summary>Back on YOUR CHARTS' pages: a version → its song's versions → the list (or where versions were opened from).</summary>
    private bool VersionsBack()
    {
        if (ClosePublish())
        {
            return true;
        }

        if (_versionOpen is { } open)
        {
            _versionOpen = null;
            _menuSel[Phase.Studio] = $"v:{open}";
            return true;
        }

        if (_versionsKey is { } key)
        {
            _versionsKey = null;
            _menuSel[Phase.Studio] = _chartsList ? $"song:{key}" : "versions";
            return true;
        }

        if (_chartsList)
        {
            _chartsList = false;
            _menuSel[Phase.Studio] = "charts";
            return true;
        }

        return false;
    }

    /// <summary>YOUR CHARTS: the songs you've charted, newest first, each with how many versions it has.</summary>
    private List<MenuEntry> ChartsListMenu()
    {
        var list = new List<MenuEntry>();
        foreach (var song in _library.Where(CanVersion).OrderByDescending(s => s.LearnedAt))
        {
            var (versions, _) = VersionsOf(song.Path);
            var count = Math.Max(1, versions.Count); // the chart it has now counts, kept or not yet
            var key = song.TrackKey;
            var countText = count == 1 ? "1 VERSION" : $"{count} VERSIONS";
            var published = PublishBadge(song); // "PUBLISHED V3", or "V5 NEWER THAN PUBLISHED" when an update is waiting
            list.Add(new MenuEntry($"song:{key}", new MenuItem(song.Title.ToUpperInvariant(), Badge: published.Length > 0 ? published : countText,
                Hint: $"{song.Artist}. {countText[0]}{countText[1..].ToLowerInvariant()}{(versions.Count > 0 ? $", {ChartVersions.FormatBytes(versions.Sum(v => v.Bytes))} on disk" : "")}. Pick the version you play, delete the ones you don't need, or publish one. Del (Select) deletes the whole song."),
                () => OpenVersions(key)));
        }

        if (list.Count == 0)
        {
            list.Add(new MenuEntry("none", new MenuItem("NO CHARTS YET", Hint: "Chart a song in CREATE and it shows up here, with every version you make.", Enabled: false)));
        }

        list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
        return list;
    }

    /// <summary>A song's versions, newest first (the one PLAY uses is marked IN USE), and AUTO CHART AGAIN for a new one.</summary>
    private List<MenuEntry> VersionsMenu(string key, MediaSnapshot snap)
    {
        if (_publishOpen)
        {
            return PublishMenu(key);
        }

        var list = new List<MenuEntry>();
        if (SongByKey(key) is not { } song || !CanVersion(song))
        {
            list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
            return list;
        }

        var (versions, inUse) = VersionsOf(song.Path);
        var (_, publishedNumber, _) = PublishInfo(song);
        foreach (var v in versions)
        {
            var number = v.Number;
            var badge = number == inUse ? number == publishedNumber ? "IN USE · PUBLISHED" : "IN USE" : number == publishedNumber ? "PUBLISHED" : "";
            list.Add(new MenuEntry($"v:{number}", new MenuItem($"VERSION {number}", Badge: badge, Hint: DescribeVersion(key, v)),
                () => OpenVersion(number)));
        }

        if (AutoCharted(song))
        {
            list.Add(AutoChartAgainEntry(song, snap)); // a hand-made chart isn't pushed toward a machine-made one
        }

        list.Add(RecordEntry(snap, song, "record", "RECORD OVER IT"));
        list.Add(EditEntry(song, snap, "edit", "EDIT"));
        list.Add(PublishEntry(key));
        list.Add(DeleteSongEntry(song));
        list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
        return list;
    }

    /// <summary>DELETE SONG on a song's versions page: the song and every version of it, in one go, after asking.</summary>
    private MenuEntry DeleteSongEntry(SongEntry song)
    {
        var count = Math.Max(1, VersionsOf(song.Path).List.Count);
        var what = count == 1 ? "Its chart goes" : $"All {count} versions go";
        return new MenuEntry("deletesong", new MenuItem("DELETE SONG", ChartVersions.FormatBytes(LocalSize(song)),
            $"{what} from this PC in one go{(LocalOf(song).Kind == LocalKind.FreeSong ? ", with its music" : "")}. Your scores stay. Riffover asks first."),
            () => AskDeleteSong(song));
    }

    /// <summary>Asks, then deletes the song and every version (<see cref="RemoveLocal"/>), and goes back to YOUR CHARTS.</summary>
    private void AskDeleteSong(SongEntry song) =>
        AskFirst(DeletePlanFor(song).Question("Studio  ·  delete song"), () => DeleteSong(song));

    private void DeleteSong(SongEntry song)
    {
        _publishOpen = false;
        _versionOpen = null;
        _versionsKey = null;
        _studioMade = null;
        _chartsList = true;
        _menuSel.Remove(Phase.Studio);
        RemoveLocal(song);
    }

    /// <summary>
    /// Del on the keyboard, Select on a guitar or pad, in STUDIO: on YOUR CHARTS it deletes the selected song, on a song's
    /// versions page that song (after asking). False elsewhere in STUDIO, where it does nothing.
    /// </summary>
    private bool StudioDeleteSelected()
    {
        if (_publishOpen || _versionOpen != null || _rec != null || _edit != null)
        {
            return false;
        }

        var key = _versionsKey ?? (_chartsList && _menuSel.GetValueOrDefault(Phase.Studio) is { } sel && sel.StartsWith("song:", StringComparison.Ordinal) ? sel["song:".Length..] : null);
        if (key == null || SongByKey(key) is not { } song || !CanVersion(song))
        {
            return false;
        }

        AskDeleteSong(song);
        return true;
    }

    /// <summary>STUDIO's prompts: on YOUR CHARTS and a song's versions, Del (Select) deletes the song.</summary>
    private Prompt[] StudioPrompts(bool guitar)
    {
        var list = guitar
            ? new List<Prompt> { new("strum", "Choose"), new("green", "Select") }
            : new List<Prompt> { new("↑↓", "Choose"), new("Enter", "Select") };
        var deletable = !_publishOpen && _versionOpen == null && _rec == null && _edit == null
            && (_versionsKey != null || (_chartsList && _menuSel.GetValueOrDefault(Phase.Studio)?.StartsWith("song:", StringComparison.Ordinal) == true));
        if (deletable)
        {
            list.Add(guitar ? new("select", "Delete song") : new("Del", "Delete song"));
        }

        list.Add(guitar ? new("red", "Back") : new("Esc", "Back"));
        return list.ToArray();
    }

    /// <summary>
    /// AUTO CHART AGAIN from a song's versions: Riffover charts what the music app plays, so it's ready once that song is
    /// playing (the row updates by itself) and says so until then. The new chart is another version; the one in use is kept.
    /// </summary>
    private MenuEntry AutoChartAgainEntry(SongEntry song, MediaSnapshot snap)
    {
        if (!HasMusicApp)
        {
            return OwnAudioAutoChartEntry(song);
        }

        if (snap.HasTrack && KeyOf(snap) == song.TrackKey)
        {
            return snap.TimelineOk
                ? RelearnEntry(snap) with { Id = "again" }
                : new MenuEntry("again", new MenuItem("AUTO CHART AGAIN", Hint: $"{NoTimelineTitle(snap)}. {NoTimelineHint}", Enabled: false));
        }

        return new MenuEntry("again", new MenuItem("AUTO CHART AGAIN", "PLAY IT FIRST",
            $"Riffover charts what your music app plays: play “{Short(song.Title)}” there and this starts a new version right here. The one you have is kept, with its scores.",
            Enabled: false));
    }

    /// <summary>
    /// AUTO CHART AGAIN where the game can't hear the music app yet: a free song charts again from its own audio (as F5 does
    /// in the setlist); anything else is coming soon.
    /// </summary>
    private MenuEntry OwnAudioAutoChartEntry(SongEntry? song)
    {
        if (song != null && CatalogSongFor(song.TrackKey) is { } downloaded)
        {
            return new MenuEntry("again", new MenuItem("AUTO CHART AGAIN",
                Hint: $"Chart “{Short(song.Title)}” once more from its own audio, with Riffover's charter. The new chart is another version; the one you have is kept, with its scores."),
                () => GenerateLocalChart(downloaded));
        }

        return SoonEntry("again", "AUTO CHART AGAIN");
    }

    /// <summary>One version: use it, delete it.</summary>
    private List<MenuEntry> VersionMenu(string key, int number)
    {
        if (_publishOpen)
        {
            return PublishMenu(key);
        }

        var list = new List<MenuEntry>();
        var song = SongByKey(key);
        var (versions, inUse) = song != null ? VersionsOf(song.Path) : (Array.Empty<ChartVersion>(), null);
        if (song == null || versions.FirstOrDefault(v => v.Number == number) is not { } version)
        {
            list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
            return list;
        }

        var using_ = number == inUse;
        var size = ChartVersions.FormatBytes(version.Bytes);
        var next = SongDelete.NextInUse(versions.Select(v => v.Number).ToList(), number); // newest other version
        list.Add(using_
            ? new MenuEntry("use", new MenuItem("IN USE", Hint: $"PLAY uses version {number}. To switch, open another version and choose USE THIS ONE.", Enabled: false))
            : new MenuEntry("use", new MenuItem("USE THIS ONE", Hint: $"PLAY uses version {number} from now on. Every version keeps its own scores, and the version in use now stays here."),
                () => UseVersion(song, number)));

        var hint = next == null
            ? $"It's the only version, so deleting it removes the song from this PC. Riffover asks first."
            : using_
                ? $"PLAY switches to version {next}, then this one and its scores are deleted (frees {size}). Riffover asks first."
                : $"Deletes version {number} and its scores (frees {size}). Your best on the song stays. Riffover asks first.";
        list.Add(PublishVersionEntry(song, version));
        list.Add(new MenuEntry("delete", new MenuItem(next == null ? "DELETE THE SONG" : "DELETE", next == null ? ChartVersions.FormatBytes(LocalSize(song)) : size, hint), () => AskDeleteVersion(song, number)));
        list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
        return list;
    }

    private void UseVersion(SongEntry song, int number)
    {
        if (!ChartVersions.Use(song.Path, number, out var error))
        {
            Toast("Couldn't switch versions", error);
            return;
        }

        _crowd.MenuConfirm();
        VersionsChanged();
        _libraryDirty = true;
        Toast($"Using version {number}", $"PLAY uses it for “{Short(song.Title)}” now.");
    }

    /// <summary>DELETE on a version's page asks first (<see cref="SongDelete.Version"/> says what goes), then deletes it.</summary>
    private void AskDeleteVersion(SongEntry song, int number)
    {
        var (versions, inUse) = VersionsOf(song.Path);
        var (published, publishedNumber, _) = PublishInfo(song);
        var bytes = versions.FirstOrDefault(v => v.Number == number)?.Bytes ?? 0;
        var whole = DeletePlanFor(song);
        var facts = new SongDeleteFacts(song.Title, SongOrigin.Charted, versions.Count, LocalSize(song),
            PublishedVersion: published is { Rejected: false } ? publishedNumber : null, PublishPending: published?.Pending == true);
        var plan = SongDelete.Version(versions.Select(v => v.Number).ToList(), number, inUse, bytes, facts);
        if (SongDelete.NextInUse(versions.Select(v => v.Number).ToList(), number) == null)
        {
            plan = whole with { Body = $"It's the only version, so the song goes too. {whole.Body}" }; // the song's own words (music, source)
        }

        AskFirst(plan.Question($"Studio  ·  version {number}"), () => DeleteVersion(song, number));
    }

    /// <summary>
    /// Deletes a version. The version in use can go too (PLAY switches to the newest other one first); deleting the only
    /// version deletes the song, like DELETE SONG and EXPLORE → ON THIS PC.
    /// </summary>
    private void DeleteVersion(SongEntry song, int number)
    {
        var (versions, inUse) = VersionsOf(song.Path);
        var next = SongDelete.NextInUse(versions.Select(v => v.Number).ToList(), number);
        if (next == null)
        {
            DeleteSong(song);
            return;
        }

        var bytes = versions.FirstOrDefault(v => v.Number == number)?.Bytes ?? 0;
        if (number == inUse)
        {
            if (!ChartVersions.Use(song.Path, next.Value, out var useError))
            {
                Toast("Couldn't delete that version", useError);
                return;
            }

            _libraryDirty = true;
        }

        if (!ChartVersions.Delete(song.Path, number, out var error))
        {
            VersionsChanged();
            Toast("Couldn't delete that version", error);
            return;
        }

        _crowd.MenuBack();
        _scores.ForgetVersion(song.TrackKey, number);
        VersionsChanged();
        _versionOpen = null;
        _menuSel.Remove(Phase.Studio);
        Toast($"Deleted version {number}", number == inUse ? $"Freed {ChartVersions.FormatBytes(bytes)}. PLAY uses version {next} now." : $"Freed {ChartVersions.FormatBytes(bytes)}.");
    }

    /// <summary>"AUTO CHART (charter 1.4.0), Dec 5, 9 KB. Best: 182,400 · 96% Expert." for a version's row.</summary>
    private string DescribeVersion(string key, ChartVersion v)
    {
        var how = VersionHow.Label(v.How).ToLowerInvariant();
        var charter = v.Charter.Length > 0 ? $" (charter {v.Charter})" : "";
        var best = _scores.TopVersion(key, v.Number) is { } top
            ? $"Best: {top.Best.Score:N0} · {top.Best.AccuracyPct}% {Chart.DisplayName(top.Difficulty)}."
            : "Not played yet.";
        return $"{char.ToUpperInvariant(how[0])}{how[1..]}{charter}, {v.CreatedAt.ToLocalTime():MMM d, h:mm tt}, {ChartVersions.FormatBytes(v.Bytes)}. {best}";
    }

    /// <summary>The side card on YOUR CHARTS' pages, or null when none of them is open.</summary>
    private StudioCard? VersionsCard()
    {
        if (PublishCard() is { } publishing)
        {
            return publishing;
        }

        if (_versionsKey is not { } key || SongByKey(key) is not { } song)
        {
            return _chartsList
                ? new StudioCard("STUDIO", "YOUR CHARTS", "Every chart you make, and every version of it", "KEPT ON THIS PC", true,
                    "Every song you've charted, each with all its versions. Pick the one PLAY uses, and delete the ones you don't need.")
                : null;
        }

        var (versions, inUse) = VersionsOf(song.Path);
        var total = ChartVersions.FormatBytes(versions.Sum(v => v.Bytes));
        var songTop = _scores.Top(key);
        var songBest = songTop is { } top
            ? $"Your best on the song: {top.Best.Score:N0} · {top.Best.AccuracyPct}% {Chart.DisplayName(top.Difficulty)}{(top.Best.Version is { } v ? $", on version {v}" : "")}."
            : "Not played yet.";
        if (_versionOpen is { } number && versions.FirstOrDefault(x => x.Number == number) is { } version)
        {
            return new StudioCard($"VERSION {number}", song.Title, $"{VersionHow.Label(version.How)}  ·  {version.CreatedAt.ToLocalTime():MMM d, h:mm tt}",
                number == inUse ? "IN USE" : "KEPT", number == inUse, songTop != null ? $"{DescribeVersion(key, version)} {songBest}" : DescribeVersion(key, version));
        }

        return new StudioCard("VERSIONS", song.Title, $"{versions.Count} {(versions.Count == 1 ? "version" : "versions")}  ·  {total} on disk",
            inUse is { } n ? $"VERSION {n} IN USE" : "IN USE: NOT KEPT", inUse != null, songBest);
    }
}
