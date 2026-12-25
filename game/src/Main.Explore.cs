using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Bridge;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Explore;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// EXPLORE (Phase.Explore in code): songs and charts from the player's sources (Main.Explore.cs), browse
/// first, because players often hold a guitar and can't type.
///
/// Tabs, switched with ◀ ▶ (yellow/blue):
/// - the sources' browse rows, merged (NEW, FREE (CC), HAND-MADE, GENERATED, GUITAR…): open on the first;
/// - SEARCH, while there's a search: typing is the fallback, with suggestions from the sources after two
///   letters (pick one to search for it), then results from every source;
/// - FOR THIS SONG, from GET CHART in STUDIO: every chart the sources have for what's playing;
/// - CATALOG: Riffover's free song catalog as downloaded, with its own actions (switch chart, delete);
/// - ON THIS PC: your own charts, as they'd be listed if shared.
/// Orange (Tab on a keyboard) cycles a filter: all, songs with music, charts only, Creative Commons, guitar, drums.
///
/// Every result shows its source and license (openly licensed ones get the "free to download and keep"
/// badge); the same song from several sources shows once, and F5 (Start) switches between them. Enter
/// gets it (nothing downloads before that), then plays it; Delete (Select) removes it.
/// </summary>
public partial class Main
{
    private const string TabSearch = "search";
    private const string TabMatch = "match";
    private const string TabCatalog = "catalog";
    private const string TabYours = "yours";
    private const string RowPrefix = "row:";

    /// <summary>Tabs on screen at once; the strip scrolls with the selection.</summary>
    private const int ExploreTabsShown = 6;

    // Detail-card buttons (also F5 / Delete, Start / Select).
    private const int ExploreActionPrimary = 0;
    private const int ExploreActionChart = 1;
    private const int ExploreActionDelete = 2;

    private enum ExploreFilter
    {
        All,
        Songs,
        Charts,
        Free,
        Guitar,
        Drums,
    }

    private static readonly string[] ExploreFilterNames = { "ALL", "SONGS WITH MUSIC", "CHARTS ONLY", "CREATIVE COMMONS", "GUITAR", "DRUMS" };

    private const int ExploreVisibleRows = Hud.ExploreVisible;

    /// <summary>The tab by id; "" follows the first tab until the player picks one (rows can arrive late).</summary>
    private string _exploreTabId = "";
    private string _exploreTabBeforeSearch = "";
    private int _exploreIndex;
    private int _exploreTop;
    private string _exploreQuery = "";

    /// <summary>
    /// Which of the selected item's buttons has focus, or -1 while choosing in the list. EXPLORE is for finding and
    /// managing songs, so Enter / Green (or clicking the selected row) opens the item's buttons; it never plays straight away.
    /// </summary>
    private int _exploreFocus = -1;
    private ExploreFilter _exploreFilter = ExploreFilter.All;

    /// <summary>Which source each merged song uses (by item key), when the player switched it.</summary>
    private readonly Dictionary<string, int> _offerChoice = new();

    /// <summary>GET CHART with several matches: the song playing and its charts.</summary>
    private (MediaSnapshot Snap, IReadOnlyList<Offer> Offers)? _exploreMatch;

    // Search, sent to the sources a moment after typing stops.
    private string _searchSent = "";
    private string _suggestSent = "";
    private double _queryChangedAt;

    /// <summary>A line of the list: a merged song, or (in SEARCH) a suggestion to search for.</summary>
    private sealed record ExploreEntry(ExploreItem? Item, string? Suggestion);

    private void EnterExplore()
    {
        DeactivateLocal();
        _phase = Phase.Explore;
        _exploreTabId = "";
        _exploreIndex = 0;
        _exploreTop = 0;
        _exploreFocus = -1;
        _exploreQuery = "";
        _exploreMatch = null;
        _catalog.Refresh();
        _hub.RefreshBrowse();
        CheckExploreUpdatesSoon();
    }

    private bool MatchesQuery(string title, string artist)
    {
        var words = _exploreQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase) || artist.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    // --- Tabs --------------------------------------------------------------------------

    private static string RowLabel(BrowseRow r) => r.Id switch
    {
        "new" => "NEW",
        "free" => "FREE (CC)",
        "authored" => "HAND-MADE",
        "generated" => "GENERATED",
        "part-guitar" => "GUITAR",
        "part-bass" => "BASS",
        "part-drums" => "DRUMS",
        "part-vocals" => "VOCALS",
        _ => SourceProtocol.Clip(r.Title.ToUpperInvariant(), 16),
    };

    private List<(string Id, string Title)> ExploreTabList()
    {
        var tabs = new List<(string, string)>();
        if (_exploreMatch != null)
        {
            tabs.Add((TabMatch, "FOR THIS SONG"));
        }

        if (_exploreQuery.Length > 0)
        {
            tabs.Add((TabSearch, "SEARCH"));
        }

        tabs.AddRange(BrowseRows.Take(SourceProtocol.MaxRows).Select(r => (RowPrefix + r.Id, RowLabel(r))));
        tabs.Add((TabCatalog, "CATALOG"));
        tabs.Add((TabYours, "ON THIS PC"));
        return tabs;
    }

    /// <summary>The current tab's id (the first tab when none is picked or the picked one went away).</summary>
    private string ExploreTab
    {
        get
        {
            var tabs = ExploreTabList();
            return tabs.Any(t => t.Id == _exploreTabId) ? _exploreTabId : tabs[0].Id;
        }
    }

    private bool OnCatalogTab => ExploreTab == TabCatalog;

    private void ExploreSetTab(string id)
    {
        if (id == ExploreTab)
        {
            return;
        }

        _exploreTabId = id;
        _exploreIndex = 0;
        _exploreTop = 0;
        _exploreFocus = -1;
        _crowd.MenuMove();
    }

    /// <summary>◀ ▶: the next or previous tab.</summary>
    private void ExploreStepTab(int dir)
    {
        var tabs = ExploreTabList();
        var i = tabs.FindIndex(t => t.Id == ExploreTab);
        ExploreSetTab(tabs[Math.Clamp(i + dir, 0, tabs.Count - 1)].Id);
    }

    private void CycleExploreFilter()
    {
        _exploreFilter = (ExploreFilter)(((int)_exploreFilter + 1) % ExploreFilterNames.Length);
        _exploreIndex = 0;
        _exploreTop = 0;
        _exploreFocus = -1;
        _crowd.MenuMove();
        Toast($"Filter: {ExploreFilterNames[(int)_exploreFilter].ToLowerInvariant()}", _controls.LastInputWasGuitar ? "Orange changes it." : "Tab changes it.");
    }

    private bool PassesFilter(ExploreItem item) => item.Offers.Any(o => _exploreFilter switch
    {
        ExploreFilter.Songs => o.Result.Kind != ResultKind.ChartOnly,
        ExploreFilter.Charts => o.Result.Kind == ResultKind.ChartOnly,
        ExploreFilter.Free => o.Result.FreeToKeep,
        ExploreFilter.Guitar => o.Result.Song.Parts?.ContainsKey("guitar") == true,
        ExploreFilter.Drums => o.Result.Song.Parts?.ContainsKey("drums") == true,
        _ => true,
    });

    // --- Lists -------------------------------------------------------------------------

    /// <summary>CATALOG: the free song catalog plus anything installed, filtered by the search.</summary>
    private List<CatalogSong> FreeSongs =>
        ExploreTab != TabCatalog
            ? new List<CatalogSong>()
            : _catalog.AllSongs().Where(s => MatchesQuery(s.Title, s.Artist))
                .OrderBy(s => s.Artist, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The source tabs' lines: a browse row, search suggestions and results, or GET CHART's matches.</summary>
    private List<ExploreEntry> ExploreEntries
    {
        get
        {
            var tab = ExploreTab;
            if (tab == TabMatch && _exploreMatch is { } m)
            {
                // Every chart separately here (no merging): the player is picking between them.
                return m.Offers.Select(o => new ExploreEntry(new ExploreItem(o.Key, new[] { o }), null)).ToList();
            }

            if (tab == TabSearch)
            {
                var list = new List<ExploreEntry>();
                if (_suggestSent.Length >= 2)
                {
                    list.AddRange(_hub.Suggestions(_suggestSent).Where(s => !s.Equals(_exploreQuery.Trim(), StringComparison.OrdinalIgnoreCase)).Take(4)
                        .Select(s => new ExploreEntry(null, s)));
                }

                if (_hub.SearchResults(_searchSent) is { } results)
                {
                    list.AddRange(results.Items.Where(PassesFilter).Select(i => new ExploreEntry(i, null)));
                }

                return list;
            }

            if (tab.StartsWith(RowPrefix, StringComparison.Ordinal))
            {
                var row = BrowseRows.FirstOrDefault(r => RowPrefix + r.Id == tab);
                return row == null ? new List<ExploreEntry>() : row.Items.Where(PassesFilter).Select(i => new ExploreEntry(i, null)).ToList();
            }

            return new List<ExploreEntry>();
        }
    }

    private int ExploreCount => ExploreTab switch
    {
        TabCatalog => FreeSongs.Count,
        TabYours => OnThisPcSongs.Count,
        _ => ExploreEntries.Count,
    };

    private CatalogSong? SelectedFreeSong => FreeSongs is var list && _exploreIndex < list.Count ? list[_exploreIndex] : null;

    private ExploreEntry? SelectedEntry => ExploreEntries is var list && _exploreIndex < list.Count ? list[_exploreIndex] : null;

    /// <summary>The offer a merged song uses now: the player's pick, else the first (Riffover's own first).</summary>
    private Offer Chosen(ExploreItem item) =>
        item.Offers[Math.Clamp(_offerChoice.GetValueOrDefault(item.Key), 0, item.Offers.Count - 1)];

    private void ExploreSetQuery(string q)
    {
        if (q.Length > 0 && _exploreQuery.Length == 0)
        {
            _exploreTabBeforeSearch = ExploreTab;
            _exploreTabId = TabSearch;
        }
        else if (q.Length == 0 && _exploreQuery.Length > 0 && ExploreTab == TabSearch)
        {
            _exploreTabId = _exploreTabBeforeSearch;
        }

        _exploreQuery = q;
        _queryChangedAt = Now;
        _exploreIndex = 0;
        _exploreTop = 0;
        _exploreFocus = -1;
    }

    /// <summary>Per frame in EXPLORE: suggestions a moment after typing (two letters on), the search a moment later.</summary>
    private void TickExploreSearch()
    {
        if (_phase != Phase.Explore)
        {
            return;
        }

        var q = _exploreQuery.Trim();
        if (q.Length >= 2 && q != _suggestSent && Now - _queryChangedAt > 0.15)
        {
            _suggestSent = q;
            _hub.Suggest(q);
        }

        if (q.Length > 0 && q != _searchSent && Now - _queryChangedAt > 0.4)
        {
            _searchSent = q;
            _hub.Search(q);
        }
    }

    /// <summary>Mouse wheel over the list: scroll a row, keeping the selection on screen.</summary>
    private void ExploreScroll(int dir)
    {
        var count = ExploreCount;
        _exploreTop = Math.Clamp(_exploreTop + dir, 0, Math.Max(0, count - ExploreVisibleRows));
        _exploreIndex = Math.Clamp(_exploreIndex, _exploreTop, Math.Max(_exploreTop, Math.Min(count - 1, _exploreTop + ExploreVisibleRows - 1)));
    }

    private void ExploreNav(int delta)
    {
        var count = ExploreCount;
        if (count == 0)
        {
            return;
        }

        var next = Math.Clamp(_exploreIndex + delta, 0, count - 1);
        if (next != _exploreIndex)
        {
            _exploreIndex = next;
            _exploreFocus = -1;
            _crowd.MenuMove();
        }

        if (_exploreIndex < _exploreTop)
        {
            _exploreTop = _exploreIndex;
        }
        else if (_exploreIndex >= _exploreTop + ExploreVisibleRows)
        {
            _exploreTop = _exploreIndex - ExploreVisibleRows + 1;
        }
    }

    /// <summary>
    /// Enter / Green: in the list, opens the selected item's buttons (a suggestion searches instead); on a button, presses it.
    /// </summary>
    private void ExploreConfirm()
    {
        var tab = ExploreTab;
        if (tab != TabCatalog && tab != TabYours && SelectedEntry is { Suggestion: { } suggestion })
        {
            _crowd.MenuConfirm();
            ExploreSetQuery(suggestion);
            _queryChangedAt = Now - 1; // search right away: it was picked, not typed
            return;
        }

        var actions = SelectedExploreDetail()?.Actions;
        var focus = ExploreFocusIn(actions);
        if (_exploreFocus < 0 || focus < 0)
        {
            _exploreFocus = ExploreFirstEnabled(actions);
            if (_exploreFocus >= 0)
            {
                _crowd.MenuConfirm();
            }

            return;
        }

        _exploreFocus = focus;
        ExploreAction(focus);
    }

    /// <summary>Leaves the buttons for the list (Esc / Red).</summary>
    private void ExploreUnfocus()
    {
        _exploreFocus = -1;
        _crowd.MenuBack();
    }

    /// <summary>◀ ▶ (or ↑↓, strum) on the buttons: the next enabled one that way.</summary>
    private void ExploreFocusStep(int dir)
    {
        var actions = SelectedExploreDetail()?.Actions;
        var at = ExploreFocusIn(actions);
        if (actions == null || at < 0)
        {
            _exploreFocus = -1;
            return;
        }

        for (var i = at + Math.Sign(dir); i >= 0 && i < actions.Length; i += Math.Sign(dir))
        {
            if (actions[i].Enabled)
            {
                _exploreFocus = i;
                _crowd.MenuMove();
                return;
            }
        }
    }

    private static int ExploreFirstEnabled((string Label, bool Enabled)[]? actions) =>
        actions == null ? -1 : Array.FindIndex(actions, a => a.Enabled);

    /// <summary>The focused button, kept on an enabled one when the buttons change (e.g. DOWNLOAD becomes PLAY); -1 in the list.</summary>
    private int ExploreFocusIn((string Label, bool Enabled)[]? actions)
    {
        if (_exploreFocus < 0 || actions == null)
        {
            return -1;
        }

        return _exploreFocus < actions.Length && actions[_exploreFocus].Enabled ? _exploreFocus : ExploreFirstEnabled(actions);
    }

    /// <summary>The selected item's detail (with its buttons), or null when the list is empty.</summary>
    private ExploreDetail? SelectedExploreDetail()
    {
        var tab = ExploreTab;
        if (tab == TabCatalog)
        {
            var free = FreeSongs;
            return _exploreIndex < free.Count ? FreeDetail(free[_exploreIndex]) : null;
        }

        if (tab == TabYours)
        {
            var songs = OnThisPcSongs;
            return _exploreIndex < songs.Count ? OnThisPcDetail(songs[_exploreIndex], songs) : null;
        }

        var entries = ExploreEntries;
        return _exploreIndex < entries.Count
            ? entries[_exploreIndex].Item is { } sel ? SourceDetail(sel, tab == TabMatch) : SuggestionDetail(entries[_exploreIndex].Suggestion!)
            : null;
    }

    /// <summary>A source result's buttons: get / play, switch source, delete.</summary>
    private void SourceAction(int action)
    {
        if (SelectedEntry?.Item is not { } item)
        {
            return;
        }

        var o = Chosen(item);
        var installed = OfferInstalled(o);
        var busy = OfferBusy(o) != null;
        switch (action)
        {
            case ExploreActionPrimary when busy:
                if (CatalogIdFor(o) is { } cid)
                {
                    _crowd.MenuBack();
                    Toast($"Downloading “{Short(o.Result.Title)}”", "Press Delete (or Select) to cancel.");
                }

                break;
            case ExploreActionPrimary when installed && UpdateForOffer(o) is { } newer && _installs.Get(ExploreInstaller.InstallIdOf(o)) is { } current:
                UpdateInstall(current, newer);
                break;
            case ExploreActionPrimary when installed:
                if (LibraryEntryForOffer(o) is not { } entry)
                {
                    RefreshLibrary();
                    entry = LibraryEntryForOffer(o);
                }

                if (entry == null)
                {
                    _crowd.MenuBack();
                    Toast($"“{Short(o.Result.Title)}” isn't in your setlist yet", "It's still being read. Try again in a moment.");
                    return;
                }

                _crowd.MenuConfirm();
                EnterPartSelect(entry, Phase.Explore);
                break;
            case ExploreActionPrimary:
                InstallOffer(o, ExploreTab == TabMatch ? _exploreMatch?.Snap : null);
                break;
            case ExploreActionChart when item.Offers.Count > 1:
                _offerChoice[item.Key] = (_offerChoice.GetValueOrDefault(item.Key) + 1) % item.Offers.Count;
                _crowd.MenuMove();
                break;
            case ExploreActionDelete when busy:
                if (CatalogIdFor(o) is { } downloading)
                {
                    _crowd.MenuBack();
                    _catalog.Cancel(downloading);
                }

                break;
            case ExploreActionDelete when installed:
                var offerQuestion = LibraryEntryForOffer(o) is { } offerEntry
                    ? DeletePlanFor(offerEntry).Question(o.SourceName)
                    : new ConfirmQuestion($"DELETE {ConfirmQuestion.Quote(o.Result.Title)}?",
                        $"It goes from this PC. Your scores stay; get it again any time from {o.SourceName}.", "DELETE", SongDelete.CantUndo, o.SourceName);
                AskFirst(offerQuestion, () =>
                {
                    _exploreFocus = -1; // deleted: back to the list, not onto GET
                    UninstallOffer(o);
                    _crowd.MenuBack();
                    Toast($"Deleted “{Short(o.Result.Title)}”", "Your scores stay, for if you get it again.");
                });
                break;
        }
    }

    /// <summary>A detail button (or F5 / Delete): on CATALOG the free song's actions, on source tabs the result's.</summary>
    private void ExploreAction(int action)
    {
        if (!OnCatalogTab)
        {
            if (SelectedEntry is { Suggestion: not null } && action == ExploreActionPrimary)
            {
                ExploreConfirm();
            }
            else if (ExploreTab == TabYours)
            {
                OnThisPcAction(action);
            }
            else
            {
                SourceAction(action);
            }

            return;
        }

        if (SelectedFreeSong is not { } song)
        {
            return;
        }

        var installed = _catalog.Installed.ContainsKey(song.Id);
        var busy = _catalog.DownloadingId == song.Id || _catalog.IsQueued(song.Id);
        switch (action)
        {
            case ExploreActionPrimary when busy:
                _crowd.MenuBack();
                Toast($"Downloading “{Short(song.Title)}”", "Press Delete (or Select) to cancel.");
                break;
            case ExploreActionPrimary when installed:
                if (LibraryEntryFor(song) is not { } entry)
                {
                    RefreshLibrary();
                    entry = LibraryEntryFor(song);
                }

                if (entry == null)
                {
                    _crowd.MenuBack();
                    Toast($"Couldn't load “{Short(song.Title)}”", "Its chart is missing. Delete the song and download it again.");
                    return;
                }

                _crowd.MenuConfirm();
                EnterPartSelect(entry, Phase.Explore);
                break;
            case ExploreActionPrimary:
                if (_catalog.Download(song))
                {
                    _crowd.MenuConfirm();
                    Toast($"Downloading “{Short(song.Title)}”", $"{SongInstall.FormatSize(song.TotalSize)}. It goes in your setlist when it's done.");
                }
                else
                {
                    _crowd.MenuBack();
                    Toast("Can't download right now", "The song list couldn't be reached. Check your connection and try again.");
                    _catalog.Refresh(force: true);
                }

                break;
            case ExploreActionChart when installed:
                _crowd.MenuConfirm();
                if (!IsCatalogChart(LibraryEntryFor(song), song))
                {
                    if (RegisterAuthoredChart(song, replace: true, out var error))
                    {
                        Toast($"{(song.ChartIsGenerated ? "Its own" : "Hand-made")} chart is back for “{Short(song.Title)}”", "Your scores stay.");
                        RefreshLibrary();
                    }
                    else
                    {
                        Toast($"Couldn't restore the {(song.ChartIsGenerated ? "song's own" : "hand-made")} chart", error);
                    }
                }
                else
                {
                    GenerateLocalChart(song);
                }

                break;
            case ExploreActionDelete when busy:
                _crowd.MenuBack();
                _catalog.Cancel(song.Id);
                break;
            case ExploreActionDelete when installed:
                var freeQuestion = LibraryEntryFor(song) is { } freeEntry
                    ? DeletePlanFor(freeEntry).Question("Free song")
                    : new ConfirmQuestion($"DELETE {ConfirmQuestion.Quote(song.Title)}?",
                        "Its music and chart go from this PC. Your scores stay; download it again any time from EXPLORE.", "DELETE", SongDelete.CantUndo, "Free song");
                AskFirst(freeQuestion, () =>
                {
                    _exploreFocus = -1; // deleted: back to the list, not onto GET
                    if (LibraryEntryFor(song) is { } chart)
                    {
                        ChartLibrary.Delete(chart.Path);
                    }

                    _catalog.Uninstall(song.Id);
                    _crowd.MenuBack();
                    Toast($"Deleted “{Short(song.Title)}”", "Your scores stay, for if you download it again.");
                    RefreshLibrary();
                });
                break;
        }
    }

    private void ExplorePointer(UiEvent e)
    {
        switch (e.Kind)
        {
            case UiKind.ExploreTab:
                var (tabs, first) = ExploreTabWindow();
                if (first + e.Index < tabs.Count)
                {
                    ExploreSetTab(tabs[first + e.Index].Id);
                }

                break;
            case UiKind.ExploreHover when e.Index != _exploreIndex:
                ExploreNav(e.Index - _exploreIndex);
                break;
            case UiKind.ExploreActivate:
                if (e.Index == _exploreIndex)
                {
                    if (_exploreFocus < 0)
                    {
                        ExploreConfirm(); // the selected row again: its buttons
                    }
                }
                else
                {
                    ExploreNav(e.Index - _exploreIndex);
                }

                break;
            case UiKind.ExploreAction:
                _exploreFocus = e.Index;
                ExploreAction(e.Index);
                break;
        }
    }

    /// <summary>The tabs on screen: at most <see cref="ExploreTabsShown"/>, scrolled to keep the current one in view.</summary>
    private (List<(string Id, string Title)> Tabs, int First) ExploreTabWindow()
    {
        var tabs = ExploreTabList();
        var i = Math.Max(0, tabs.FindIndex(t => t.Id == ExploreTab));
        var first = Math.Clamp(i - ExploreTabsShown / 2, 0, Math.Max(0, tabs.Count - ExploreTabsShown));
        return (tabs, first);
    }

    /// <summary>The note beside the title: sources, which are unreachable (Riffover's own said plainly), and the filter.</summary>
    private string ExploreBadge()
    {
        var statuses = _hub.Statuses;
        var on = statuses.Count(s => s.Config.Enabled);
        var official = statuses.FirstOrDefault(s => s.Config.Official);
        var down = statuses.Count(s => s.Health == SourceHealth.Unreachable && !s.Config.Official);
        string text;
        if (official is { Health: SourceHealth.Unreachable })
        {
            text = official.ShowingSaved ? "RIFFOVER'S LISTINGS UNREACHABLE · SHOWING SAVED LIST" : "RIFFOVER'S LISTINGS UNREACHABLE";
        }
        else if (on == 0)
        {
            text = "NO SOURCES ON · SETTINGS → SONGS & MUSIC";
        }
        else
        {
            text = $"{on} SOURCE{(on == 1 ? "" : "S")}";
        }

        if (down > 0)
        {
            text += $" · {down} OTHER{(down == 1 ? "" : "S")} UNREACHABLE";
        }

        return _exploreFilter == ExploreFilter.All ? text : $"{text} · {ExploreFilterNames[(int)_exploreFilter]}";
    }

    private void BuildExplore(HudModel m)
    {
        BuildExploreLists(m);
        if (m.ExploreDetail is { } d)
        {
            m.ExploreDetail = d with { Focus = ExploreFocusIn(d.Actions) };
        }

        m.ExploreFocused = m.ExploreDetail?.Focus >= 0;
    }

    private void BuildExploreLists(HudModel m)
    {
        var (tabs, first) = ExploreTabWindow();
        var shown = tabs.Skip(first).Take(ExploreTabsShown).ToList();
        m.ExploreTabs = shown.Select(t => t.Title).ToList();
        m.ExploreTab = shown.FindIndex(t => t.Id == ExploreTab);
        m.ExploreIndex = _exploreIndex;
        m.ExploreTop = _exploreTop;
        m.ExploreQuery = _exploreQuery;
        // If Riffover's servers are down (or gone), say so plainly; nothing else in the game depends on them.
        m.ExploreBadge = ExploreBadge();

        var tab = ExploreTab;
        if (tab == TabCatalog)
        {
            var free = FreeSongs;
            m.ExploreEmpty = _exploreQuery.Length > 0 && _catalog.AllSongs().Count > 0
                ? $"No songs match “{_exploreQuery}”.\n\nBackspace to edit the search, Esc to clear it."
                : _catalog.Status == CatalogStatus.Failed
                    ? "Riffover's listings can't be reached right now.\n\nEverything else still works: your setlist, downloaded songs, STUDIO, your songs folders and other sources. "
                      + $"It tries again when you come back here.\n\nLast error: {_catalog.LastError}"
                    : "Loading the free song list…";
            m.ExploreRows = free.Select(FreeRow).ToList();
            m.ExploreDetail = _exploreIndex < free.Count ? FreeDetail(free[_exploreIndex]) : null;
            return;
        }

        if (tab == TabYours)
        {
            var songs = OnThisPcSongs;
            m.ExploreEmpty = _exploreQuery.Length > 0
                ? $"Nothing on this PC matches “{_exploreQuery}”.\n\nBackspace to edit the search, Esc to clear it."
                : "Nothing here yet.\n\nSongs you download, get from a source or chart in STUDIO show up here, biggest first, ready to play or delete.";
            m.ExploreRows = songs.Select(OnThisPcRow).ToList();
            m.ExploreDetail = _exploreIndex < songs.Count ? OnThisPcDetail(songs[_exploreIndex], songs) : null;
            return;
        }

        var entries = ExploreEntries;
        m.ExploreRows = entries.Select(e => e.Item is { } item ? SourceRowFor(item, tab == TabMatch) : SuggestionRow(e.Suggestion!)).ToList();
        m.ExploreDetail = _exploreIndex < entries.Count
            ? entries[_exploreIndex].Item is { } sel ? SourceDetail(sel, tab == TabMatch) : SuggestionDetail(entries[_exploreIndex].Suggestion!)
            : null;
        m.ExploreEmpty = ExploreEmptyFor(tab);
    }

    private string ExploreEmptyFor(string tab)
    {
        var filtered = _exploreFilter != ExploreFilter.All
            ? $"\n\nThe filter is on: {ExploreFilterNames[(int)_exploreFilter].ToLowerInvariant()}. {(_controls.LastInputWasGuitar ? "Orange" : "Tab")} changes it."
            : "";
        if (tab == TabSearch)
        {
            var results = _hub.SearchResults(_searchSent);
            return results is null or { Pending: true } || _searchSent != _exploreQuery.Trim()
                ? $"Searching your sources for “{_exploreQuery}”…"
                : $"No results for “{_exploreQuery}” on your sources.{filtered}\n\nBackspace to edit the search, Esc to clear it.";
        }

        if (_hub.Loading)
        {
            return "Asking your sources…";
        }

        var official = _hub.Statuses.FirstOrDefault(s => s.Config.Official);
        if (official is { Health: SourceHealth.Unreachable })
        {
            return "Riffover's listings can't be reached right now.\n\nEverything else still works: your setlist, downloaded songs, STUDIO, your songs folders and your other sources. "
                + $"It tries again in a moment.\n\nLast error: {official.Error}{filtered}";
        }

        return $"Nothing here.{filtered}";
    }

    private static string LicenseLabel(SourceResult r) => r.Song.License.Name is { Length: > 0 } n ? n : r.Song.License.Id;

    private static string KindLabel(ResultKind k) => k switch
    {
        ResultKind.ChartOnly => "CHART ONLY",
        ResultKind.Package => "SONG PACKAGE",
        _ => "MUSIC INCLUDED",
    };

    private static string OriginLabel(SourceResult r) => r.Song.ChartOrigin switch
    {
        "generated" => "GENERATED",
        "authored" => "HAND-MADE",
        _ => "",
    };

    /// <summary>The difficulties Explore shows, easiest first: the standard four, then Expert+ (2x kick).</summary>
    private static readonly string[] ShownDifficulties = [.. SourceProtocol.Difficulties, Chart.Key(Difficulty.ExpertPlus)];

    /// <summary>A difficulty's short label: E, M, H, X, and X+ for Expert+.</summary>
    private static string DifficultyLetter(string id) => id == Chart.Key(Difficulty.ExpertPlus) ? "X+" : char.ToUpperInvariant(id[0]).ToString();

    /// <summary>"E M H X X+", the difficulties charted for any part.</summary>
    private static string DifficultyLetters(SourceResult r)
    {
        var all = (r.Song.Parts ?? new()).Values.SelectMany(d => d.Keys).ToHashSet();
        return string.Join(" ", ShownDifficulties.Where(all.Contains).Select(DifficultyLetter));
    }

    private ExploreRow SourceRowFor(ExploreItem item, bool match)
    {
        var o = Chosen(item);
        var r = o.Result;
        var more = item.Offers.Count > 1 ? $" +{item.Offers.Count - 1}" : "";
        var rated = RatingLabel(r) is { Length: > 0 } stars ? $"  ·  {stars}" : "";
        var by = match
            ? $"{o.SourceName}  ·  {(r.Song.Charter is { } c ? $"by {c}" : "charter unknown")}  ·  {(OriginLabel(r) is { Length: > 0 } og ? og.ToLowerInvariant() : "origin unknown")}{rated}"
            : $"{o.SourceName}{more}  ·  {LicenseLabel(r)}{rated}";
        var tags = r.PartNames.Select(p => p.ToUpperInvariant()).ToList();
        if (match && DifficultyLetters(r) is { Length: > 0 } diffs)
        {
            tags.Add(diffs);
        }

        if (!match && OriginLabel(r) is { Length: > 0 } origin)
        {
            tags.Add(origin);
        }

        tags.Add(KindLabel(r.Kind));
        var state = OfferBusy(o) ?? (OfferInstalled(o) ? UpdateForOffer(o) != null ? "UPDATE AVAILABLE" : "IN SETLIST" : r.FreeToKeep ? "CC · FREE TO KEEP" : "");
        var stat = r.Kind == ResultKind.ChartOnly ? FormatTime(r.DurationSec) : SongInstall.FormatSize(r.TotalSize);
        return new ExploreRow(r.Title, r.Artist, by, tags.ToArray(), state, stat);
    }

    /// <summary>"94% ▲ · 210" from the source's vote counts, or "".</summary>
    private static string RatingLabel(SourceResult r) => r.Song.Rating is { } v ? Online.Ratings.Label(v.Up, v.Down) : "";

    /// <summary>Best rated first (by the Wilson lower bound on the thumbs-up share); ties keep Riffover's own first, then source order.</summary>
    private static List<Offer> BestRatedFirst(IEnumerable<Offer> offers) =>
        offers.OrderByDescending(o => o.Result.Song.Rating is { } v ? Online.Ratings.Rank(v.Up, v.Down) : 0).ThenByDescending(o => o.Official).ToList();

    private static ExploreRow SuggestionRow(string s) => new(s, "", "Suggestion", new[] { "SEARCH FOR THIS" }, "", "");

    private ExploreDetail SuggestionDetail(string s) =>
        new(s, "", "A suggestion from your sources", Array.Empty<(string, string)>(), Array.Empty<string>(), "")
        {
            Eyebrow = "Suggestion",
            Actions = new[] { ("SEARCH", true) },
            Footer = _controls.LastInputWasGuitar ? "Green searches for it." : "Enter searches for it; keep typing to narrow it down.",
        };

    private ExploreDetail SourceDetail(ExploreItem item, bool match)
    {
        var o = Chosen(item);
        var r = o.Result;
        var installed = OfferInstalled(o);
        var busy = OfferBusy(o);
        var status = _hub.StatusOf(o.SourceUrl);
        var record = installed ? _installs.Get(ExploreInstaller.InstallIdOf(o)) : null;
        var newer = installed ? UpdateForOffer(o) : null;
        var facts = new List<(string, string)>
        {
            ("SOURCE", item.Offers.Count > 1 ? $"{o.SourceName} ({item.Offers.ToList().IndexOf(o) + 1} of {item.Offers.Count})" : o.SourceName),
            ("LICENSE", LicenseLabel(r)),
            ("CHART BY", $"{r.Song.Charter ?? "unknown"}{(OriginLabel(r) is { Length: > 0 } og ? $" · {og.ToLowerInvariant()}" : "")}"),
            ("RATING", RatingLabel(r) is { Length: > 0 } rating ? $"{rating} {(r.Song.Rating!.Up + r.Song.Rating.Down == 1 ? "rating" : "ratings")}" : o.Official ? "No ratings yet" : "Not rated on this source"),
            ("LENGTH", r.DurationSec > 0 ? FormatTime(r.DurationSec) : "unknown"),
            ("DOWNLOAD", SongInstall.FormatSize(r.TotalSize)),
            ("STATUS", busy is { } b ? b[0] + b[1..].ToLowerInvariant()
                : newer != null && record != null ? $"In your setlist · update available{(ExploreInstaller.VersionStep(record, newer.Result) is { Length: > 0 } step ? $" ({step})" : "")}"
                : installed ? "In your setlist" : "Not downloaded"),
        };

        var lines = new List<string>();
        foreach (var part in r.PartNames.Take(2))
        {
            var counts = r.Song.Parts![part];
            var cells = ShownDifficulties.Where(counts.ContainsKey)
                .Select(d => counts[d] > 0 ? $"{DifficultyLetter(d)} {counts[d]}" : DifficultyLetter(d));
            lines.Add($"{part.ToUpperInvariant(),-7} {string.Join(" · ", cells)}");
        }

        lines.Add(item.Offers.Count > 1
            ? $"SOURCES {string.Join(" · ", item.Offers.Select(x => x.SourceName))}"
            : r.Kind == ResultKind.ChartOnly ? "AUDIO   none: play the song in your music app" : r.Kind == ResultKind.Package ? "PACKAGE song folder, read by the importer" : "AUDIO   included: plays right here");

        var keep = r.FreeToKeep
            ? new Catalog.CatalogLicense { Id = r.Song.License.Id }.KeepBadge.ToUpperInvariant()
            : $"License as {o.SourceName} states it: {LicenseLabel(r)}.{(status?.Manifest?.Terms is { Length: > 0 } terms ? $" Terms: {terms}" : "")}";
        var primary = busy != null
            ? (CatalogIdFor(o) != null ? "CANCEL" : "INSTALLING…", CatalogIdFor(o) != null)
            : newer != null && record != null ? (UpdateLabel(record, newer), true)
            : installed ? ("PLAY", true)
            : (r.Kind == ResultKind.ChartOnly ? $"GET CHART · {SongInstall.FormatSize(r.TotalSize)}" : $"GET · {SongInstall.FormatSize(r.TotalSize)}", true);
        return new ExploreDetail(r.Title, r.Artist, r.Song.License.Credit.Length > 0 ? r.Song.License.Credit : $"From {o.SourceName}", facts.ToArray(), lines.ToArray(), keep)
        {
            Eyebrow = match ? $"Chart for what's playing · {o.SourceName}" : r.Kind switch
            {
                ResultKind.ChartOnly => "Chart · notes only",
                ResultKind.Package => "Song package",
                _ => "Song · music included",
            },
            Actions = new[]
            {
                primary,
                (item.Offers.Count > 1 ? "SWITCH SOURCE" : "ONE SOURCE", item.Offers.Count > 1),
                ("DELETE", installed),
            },
            Footer = newer != null
                ? $"{o.SourceName} has a newer version of this chart from its publisher. UPDATE gets it in place of yours (every file checked); your scores stay."
                : $"From {o.SourceName}. Nothing downloads until you choose GET; every file is checked (size and checksum) before it's installed.",
        };
    }

    /// <summary>"DOWNLOADING 42%", "QUEUED", "DOWNLOADED" or "FREE".</summary>
    private string FreeState(CatalogSong s) =>
        _catalog.DownloadingId == s.Id ? $"DOWNLOADING {_catalog.Progress * 100:0}%"
        : _catalog.IsQueued(s.Id) ? "QUEUED"
        : _catalog.Installed.ContainsKey(s.Id) ? "DOWNLOADED"
        : "FREE";

    private ExploreRow FreeRow(CatalogSong s)
    {
        var installed = _catalog.Installed.ContainsKey(s.Id);
        var entry = installed ? LibraryEntryFor(s) : null;
        var generated = entry != null ? entry.Provenance?.Origin == ChartOrigin.Generated : s.ChartIsGenerated;
        var chips = new List<string> { "GUITAR", generated ? "RIFFOVER CHART" : "HAND-MADE CHART" };
        return new ExploreRow(s.Title, s.Artist, $"{FormatTime(s.DurationSec)}  ·  {s.License.Name}", chips.ToArray(), FreeState(s),
            installed ? "IN SETLIST" : SongInstall.FormatSize(s.TotalSize));
    }

    private ExploreDetail FreeDetail(CatalogSong s)
    {
        var installed = _catalog.Installed.ContainsKey(s.Id);
        var busy = _catalog.DownloadingId == s.Id || _catalog.IsQueued(s.Id);
        var entry = installed ? LibraryEntryFor(s) : null;
        var generated = entry?.Provenance?.Origin == ChartOrigin.Generated;
        var facts = new List<(string, string)>
        {
            ("LICENSE", s.License.Name),
            ("LICENSE TEXT", s.License.Url),
            ("SOURCE", s.Source),
            ("LENGTH", FormatTime(s.DurationSec)),
            ("DOWNLOAD", SongInstall.FormatSize(s.TotalSize)),
            ("STATUS", FreeState(s) switch { "FREE" => "Not downloaded", var x => x[0] + x[1..].ToLowerInvariant() }),
        };

        string[] parts;
        if (entry != null)
        {
            var counts = entry.NotesFor(Instrument.Guitar);
            parts = new[]
            {
                $"GUITAR  {string.Join(" · ", counts)} notes",
                $"CHART   {(generated ? $"Riffover charter{(entry.Provenance?.Generator is { } g ? $" {g.Version}" : "")}" : $"hand-made, {s.ChartAuthor}")}",
            };
        }
        else
        {
            parts = new[]
            {
                s.ChartIsGenerated ? $"GUITAR  chart by Riffover's charter{(s.Chart!.Version.Length > 0 ? $" {s.Chart.Version}" : "")}" : "GUITAR  hand-made chart from the song's pack",
                s.Files.ContainsKey(CatalogSong.GuitarFile) ? "AUDIO   backing track + guitar stem" : "AUDIO   full song",
            };
        }

        var status = busy ? $"{FreeState(s)[0]}{FreeState(s)[1..].ToLowerInvariant()}… Press Delete to cancel."
            : installed ? "Ready to play right here, no music app needed. Your guitar drops out when you miss."
            : "Download it and play it right here, no music app needed.";
        var actions = new (string, bool)[]
        {
            (busy ? "CANCEL" : installed ? "PLAY" : $"DOWNLOAD · {SongInstall.FormatSize(s.TotalSize)}", true),
            (IsCatalogChart(entry, s) || entry == null ? "GENERATE CHART" : s.ChartIsGenerated ? "SONG'S OWN CHART" : "HAND-MADE CHART", installed),
            ("DELETE", installed),
        };
        return LinkConfirmDetail(s, new ExploreDetail(s.Title, s.Artist, s.Credit, facts.ToArray(), parts, status)
        {
            Eyebrow = "Free song",
            Actions = actions,
            Footer = "Free, openly licensed songs only, so the music comes with the chart.",
        });
    }

    private static string[] PartTags(SongEntry s) =>
        s.Parts.Keys.OrderBy(i => i).Select(i => i.ToString().ToUpperInvariant()).ToArray();

    /// <summary>"Riffover charter 1.1.0", "Charted by name", or the older-charter note.</summary>
    private static string ChartByLine(SongEntry s)
    {
        var p = s.Provenance;
        if (p == null)
        {
            return "Older charter (unversioned)";
        }

        if (p.Origin == ChartOrigin.Authored)
        {
            return p.Author is { Length: > 0 } a ? $"Charted by {a}" : "Hand-charted";
        }

        return p.Generator is { } g ? $"Riffover charter {g.Version}" : "Generated";
    }

    private static ExploreDetail ExploreDetailFor(SongEntry s)
    {
        var p = s.Provenance;
        var src = p?.Source;
        var facts = new List<(string, string)>
        {
            ("GENERATED FROM", src is { App.Length: > 0 } ? $"{src.App} · {FormatTime(s.DurationSec)}" : $"Unknown app · {FormatTime(s.DurationSec)}"),
            ("RECORDING", src is { Album.Length: > 0 } ? $"{s.Title} · {src.Album}" : s.Title),
            ("CHARTER", p?.Generator is { } g ? $"{g.Id} {g.Version}" : p?.Origin == ChartOrigin.Authored ? "hand-made" : "older, unversioned"),
            ("GAME", p?.Generator is { Game.Length: > 0 } gg ? gg.Game : "unknown"),
            ("CREATED", (p?.CreatedAt ?? s.LearnedAt).ToLocalTime().ToString("MMM d, yyyy")),
            ("LISTING", p?.ListingId ?? "not shared"),
        };

        var lines = Enum.GetValues<Instrument>().Select(i =>
        {
            var name = i.ToString().ToUpperInvariant().PadRight(7);
            return s.Has(i)
                ? $"{name} {string.Join(" · ", s.NotesFor(i))} notes"
                : $"{name} not in this chart";
        }).ToArray();

        return new ExploreDetail(s.Title, s.Artist, ChartByLine(s), facts.ToArray(), lines,
            $"Shared, it would be listed as “Generated from {(src is { App.Length: > 0 } ? src.App : "your music app")}”, for the {FormatTime(s.DurationSec)} recording.");
    }
}
