using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Explore;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// EXPLORE → ON THIS PC: everything Riffover keeps on this PC, biggest first, so clearing space is one list: free songs
/// you downloaded, songs and charts from your sources, and songs you charted (with every version of their chart). Each
/// shows what it takes on disk; PLAY, VERSIONS and DELETE (press twice) work with a mouse, a keyboard (Enter, Del) and a
/// guitar or controller (Green, Select). Songs in your own songs folders are never deleted from here (they're yours;
/// they aren't listed). Deleting from the setlist goes through the same <see cref="RemoveLocal"/>.
/// </summary>
public partial class Main
{
    private enum LocalKind
    {
        FreeSong,
        FromSource,
        Charted,
    }

    /// <summary>Folder sizes, read once per library scan (the screen rebuilds every frame).</summary>
    private readonly Dictionary<string, long> _diskSize = new(StringComparer.OrdinalIgnoreCase);

    private long DirSize(string path)
    {
        if (_diskSize.TryGetValue(path, out var size))
        {
            return size;
        }

        try
        {
            size = Directory.Exists(path)
                ? new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
                : File.Exists(path) ? new FileInfo(path).Length : 0;
        }
        catch (Exception)
        {
            size = 0;
        }

        _diskSize[path] = size;
        return size;
    }

    /// <summary>A song Riffover keeps (and may delete): in its own charts folder or a source's packages, never the player's songs folders.</summary>
    private static bool KeptByRiffover(SongEntry s) => ChartLibrary.IsOwn(s.Path) || IsUnder(s.Path, ExploreDir);

    private (LocalKind Kind, string From, CatalogSong? Free, InstallRecord? Record) LocalOf(SongEntry s)
    {
        if (CatalogSongFor(s.TrackKey) is { } free)
        {
            return (LocalKind.FreeSong, "Riffover's free songs", free, null);
        }

        var full = Path.GetFullPath(s.Path);
        if (_installs.All.FirstOrDefault(r => r.Path.Length > 0 && (Path.GetFullPath(r.Path) == full || IsUnder(s.Path, r.Path))) is { } rec)
        {
            return (LocalKind.FromSource, rec.SourceName, null, rec);
        }

        return (LocalKind.Charted, "You, in STUDIO", null, null);
    }

    /// <summary>What a kept song takes: its folder (chart, versions, and audio when it came with any) plus a free song's audio folder.</summary>
    private long LocalSize(SongEntry s)
    {
        var size = DirSize(s.Path);
        if (CatalogSongFor(s.TrackKey) is { } free)
        {
            size += DirSize(Path.Combine(_catalog.SongsDir, free.Id));
        }

        return size;
    }

    /// <summary>ON THIS PC's list: everything Riffover keeps, matching the search, biggest first.</summary>
    private List<SongEntry> OnThisPcSongs =>
        ExploreTab != TabYours
            ? new List<SongEntry>()
            : _library.Where(s => KeptByRiffover(s) && MatchesQuery(s.Title, s.Artist)).OrderByDescending(LocalSize).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ToList();

    private static string KindLabel(LocalKind kind) => kind switch
    {
        LocalKind.FreeSong => "FREE SONG",
        LocalKind.FromSource => "FROM A SOURCE",
        _ => "YOUR CHART",
    };

    private ExploreRow OnThisPcRow(SongEntry s)
    {
        var (kind, from, _, rec) = LocalOf(s);
        var versions = CanVersion(s) ? VersionsOf(s.Path).List.Count : 0;
        var by = versions > 1 ? $"{from}  ·  {versions} versions" : from;
        var state = UpdateForInstall(rec) != null ? "UPDATE AVAILABLE" : KindLabel(kind);
        return new ExploreRow(s.Title, s.Artist, by, PartTags(s), state, ChartVersions.FormatBytes(LocalSize(s)));
    }

    private ExploreDetail OnThisPcDetail(SongEntry s, IReadOnlyList<SongEntry> all)
    {
        var (kind, from, free, rec) = LocalOf(s);
        var size = LocalSize(s);
        var versions = CanVersion(s) ? VersionsOf(s.Path).List : Array.Empty<ChartVersion>();
        var versionsSize = versions.Sum(v => v.Bytes);
        var facts = new List<(string, string)>
        {
            ("WHAT", kind switch { LocalKind.FreeSong => "Free song, music included", LocalKind.FromSource => rec?.Kind == "folder" ? "Song package" : "Chart", _ => "A song you charted" }),
            ("FROM", from),
            ("ON DISK", ChartVersions.FormatBytes(size)),
            ("VERSIONS", versions.Count switch { 0 => "1", 1 => "1", var n => $"{n} ({ChartVersions.FormatBytes(versionsSize)})" }),
            ("ADDED", s.LearnedAt.ToLocalTime().ToString("MMM d, yyyy")),
            ("BEST", _scores.Top(s.TrackKey) is { } top ? $"{top.Best.Score:N0} · {top.Best.AccuracyPct}% {Chart.DisplayName(top.Difficulty)}" : "Not played yet"),
        };
        var newer = UpdateForInstall(rec);
        if (newer != null && rec != null)
        {
            facts.Insert(2, ("UPDATE", $"A newer chart from {from}{(ExploreInstaller.VersionStep(rec, newer.Result) is { Length: > 0 } step ? $" ({step})" : "")}"));
        }

        var armed = _exploreDeleteArmed == s.TrackKey;
        var total = all.Sum(LocalSize);
        var what = kind switch
        {
            LocalKind.FreeSong => "Deleting removes the song and its music; download it again any time from CATALOG.",
            LocalKind.FromSource => $"Deleting removes it; get it again any time from {from}.",
            _ => "Deleting removes its chart and every version of it; chart it again any time in STUDIO.",
        };
        return new ExploreDetail(s.Title, s.Artist, $"{KindLabel(kind)}  ·  {ChartVersions.FormatBytes(size)}", facts.ToArray(),
            new[] { $"{what} Your scores stay.", $"In all, Riffover keeps {ChartVersions.FormatBytes(total)} on this PC in {all.Count} {(all.Count == 1 ? "song" : "songs")}." }, "")
        {
            Eyebrow = "On this PC",
            Actions = new[]
            {
                ("PLAY", true),
                newer != null && rec != null ? (UpdateLabel(rec, newer), OfferBusy(newer) == null) : (versions.Count > 1 ? $"VERSIONS · {versions.Count}" : "1 VERSION", versions.Count > 1),
                (armed ? "PRESS AGAIN TO DELETE" : $"DELETE · {ChartVersions.FormatBytes(size)}", true),
            },
            Footer = $"Riffover keeps {ChartVersions.FormatBytes(total)} on this PC in {all.Count} {(all.Count == 1 ? "song" : "songs")}. Songs in your own songs folders aren't listed and are never deleted from here.",
        };
    }

    private void OnThisPcAction(int action)
    {
        var songs = OnThisPcSongs;
        if (_exploreIndex >= songs.Count)
        {
            return;
        }

        var s = songs[_exploreIndex];
        switch (action)
        {
            case ExploreActionPrimary:
                _crowd.MenuConfirm();
                EnterPartSelect(s, Phase.Explore);
                break;
            case ExploreActionChart when LocalOf(s).Record is { } rec && UpdateForInstall(rec) is { } newer:
                UpdateInstall(rec, newer);
                break;
            case ExploreActionChart when CanVersion(s) && VersionsOf(s.Path).List.Count > 1:
                _crowd.MenuConfirm();
                EnterStudioMenu();
                OpenChartsList();
                OpenVersions(s.TrackKey);
                break;
            case ExploreActionDelete:
                if (_exploreDeleteArmed != s.TrackKey)
                {
                    _exploreDeleteArmed = s.TrackKey;
                    _crowd.MenuBack();
                    return;
                }

                _exploreDeleteArmed = "";
                _exploreFocus = -1;
                RemoveLocal(s);
                _exploreIndex = Math.Clamp(_exploreIndex, 0, Math.Max(0, songs.Count - 2));
                break;
        }
    }

    /// <summary>
    /// Deletes a song Riffover keeps: a free song (chart and music), something from a source (its package or chart), or a
    /// song you charted (its folder, every version included). Scores stay. Never touches the player's songs folders.
    /// </summary>
    private void RemoveLocal(SongEntry s)
    {
        if (!KeptByRiffover(s))
        {
            return;
        }

        var size = LocalSize(s);
        var (kind, from, free, rec) = LocalOf(s);
        switch (kind)
        {
            case LocalKind.FreeSong:
                ChartLibrary.Delete(s.Path);
                _catalog.Uninstall(free!.Id);
                break;
            case LocalKind.FromSource:
                if (IsUnder(rec!.Path, PackagesDir))
                {
                    TryDeleteDir(rec.Path);
                    StartImportScan(manual: false);
                }
                else if (ChartLibrary.IsOwn(rec.Path))
                {
                    ChartLibrary.Delete(rec.Path);
                }

                _installs.Remove(rec.InstallId);
                _matchCache.Clear();
                break;
            default:
                ChartLibrary.Delete(s.Path);
                break;
        }

        _crowd.MenuBack();
        Toast($"Deleted “{Short(s.Title)}”", $"Freed {ChartVersions.FormatBytes(size)}. Your scores stay, for if you get it again{(kind == LocalKind.FromSource ? $" from {from}" : "")}.");
        RefreshLibrary();
    }
    /// <summary>What Delete (Select on a guitar or controller) does on the selected EXPLORE item now, or null when nothing can be deleted.</summary>
    private string? ExploreDeletePrompt()
    {
        string? key;
        if (OnCatalogTab)
        {
            key = SelectedFreeSong is { } free && _catalog.Installed.ContainsKey(free.Id) ? free.Id : null;
        }
        else if (ExploreTab == TabYours)
        {
            key = OnThisPcSongs is var list && _exploreIndex < list.Count ? list[_exploreIndex].TrackKey : null;
        }
        else
        {
            key = SelectedEntry?.Item is { } item && Chosen(item) is var o && OfferInstalled(o) ? o.Key : null;
        }

        return key == null ? null : _exploreDeleteArmed == key ? "Press again to delete" : "Delete";
    }

    private static Prompt P(string key, string label) => new(key, label);

    /// <summary>"DELETE · 12 MB" → "Delete", for the footer.</summary>
    private static string ActionPrompt(string label)
    {
        var name = label.Split(" · ")[0].Trim();
        return name.Length == 0 ? "" : name[0] + name[1..].ToLowerInvariant();
    }

    /// <summary>EXPLORE's footer: in the list, Enter opens the item's buttons; on them, it says what Enter presses. Delete shows only when the selected item can be deleted, and asks for the second press.</summary>
    private Prompt[] ExplorePrompts(bool guitar)
    {
        var delete = ExploreDeletePrompt();
        var detail = SelectedExploreDetail();
        var focus = ExploreFocusIn(detail?.Actions);
        if (focus >= 0)
        {
            var press = ActionPrompt(detail!.Actions![focus].Label);
            var on = guitar
                ? new List<Prompt> { P("strum", "Choose button"), P("green", press) }
                : new List<Prompt> { P("◀▶", "Choose button"), P("Enter", press) };
            if (delete != null && !press.Contains("delete", StringComparison.OrdinalIgnoreCase))
            {
                on.Add(guitar ? P("select", delete) : P("Del", delete));
            }

            on.Add(guitar ? P("red", "Back to list") : P("Esc", "Back to list"));
            return on.ToArray();
        }

        var filter = $"Filter: {ExploreFilterNames[(int)_exploreFilter].ToLowerInvariant()}";
        var open = detail?.Actions is [("SEARCH", _)] ? "Search" : "Open";
        var list = guitar
            ? new List<Prompt> { P("strum", "Choose"), P("green", open), P("yellow/blue", "Row"), P("orange", filter) }
            : new List<Prompt> { P("↑↓", "Choose"), P("Enter", open), P("◀▶", "Row"), P("Tab", filter) };
        if (delete != null)
        {
            list.Add(guitar ? P("select", delete) : P("Del", delete));
        }

        if (ExploreTab != TabYours && delete == null)
        {
            list.Add(guitar ? P("start", "Source") : P("F5", "Source"));
        }

        if (!guitar && delete == null)
        {
            list.Add(P("F4", "Add sources"));
        }

        list.Add(guitar ? P("red", "Back") : P("Esc", "Back"));
        return list.ToArray();
    }
}
