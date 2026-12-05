using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Bridge;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Discover;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// EXPLORE (Phase.Market in code): songs and charts from the player's sources (Main.Discover.cs), browse
/// first, because players often hold a guitar and can't type.
///
/// Tabs, switched with ◀ ▶ (yellow/blue):
/// - the sources' browse rows, merged (NEW, FREE (CC), HAND-MADE, GENERATED, GUITAR…): open on the first;
/// - SEARCH, while there's a search: typing is the fallback, with suggestions from the sources after two
///   letters (pick one to search for it), then results from every source;
/// - FOR THIS SONG, from GET CHART in STUDIO: every chart the sources have for what's playing;
/// - CATALOG: Riffover's free song catalog as downloaded, with its own actions (switch chart, delete);
/// - YOUR CHARTS: your own charts, as they'd be listed if shared.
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
    private const int MarketTabsShown = 6;

    // Detail-card buttons (also F5 / Delete, Start / Select).
    private const int MarketActionPrimary = 0;
    private const int MarketActionChart = 1;
    private const int MarketActionDelete = 2;

    private enum MarketFilter
    {
        All,
        Songs,
        Charts,
        Free,
        Guitar,
        Drums,
    }

    private static readonly string[] MarketFilterNames = { "ALL", "SONGS WITH MUSIC", "CHARTS ONLY", "CREATIVE COMMONS", "GUITAR", "DRUMS" };

    private const int MarketVisibleRows = Hud.MarketVisible;

    /// <summary>The tab by id; "" follows the first tab until the player picks one (rows can arrive late).</summary>
    private string _marketTabId = "";
    private string _marketTabBeforeSearch = "";
    private int _marketIndex;
    private int _marketTop;
    private string _marketQuery = "";
    private string _marketDeleteArmed = "";

    /// <summary>
    /// Which of the selected item's buttons has focus, or -1 while choosing in the list. EXPLORE is for finding and
    /// managing songs, so Enter / Green (or clicking the selected row) opens the item's buttons; it never plays straight away.
    /// </summary>
    private int _marketFocus = -1;
    private MarketFilter _marketFilter = MarketFilter.All;

    /// <summary>Which source each merged song uses (by item key), when the player switched it.</summary>
    private readonly Dictionary<string, int> _offerChoice = new();

    /// <summary>GET CHART with several matches: the song playing and its charts.</summary>
    private (MediaSnapshot Snap, IReadOnlyList<Offer> Offers)? _marketMatch;

    // Search, sent to the sources a moment after typing stops.
    private string _searchSent = "";
    private string _suggestSent = "";
    private double _queryChangedAt;

    /// <summary>A line of the list: a merged song, or (in SEARCH) a suggestion to search for.</summary>
    private sealed record MarketEntry(DiscoverItem? Item, string? Suggestion);

    private void EnterMarket()
    {
        DeactivateLocal();
        _phase = Phase.Market;
        _marketTabId = "";
        _marketIndex = 0;
        _marketTop = 0;
        _marketFocus = -1;
        _marketQuery = "";
        _marketDeleteArmed = "";
        _marketMatch = null;
        _catalog.Refresh();
        _hub.RefreshBrowse();
    }

    private bool MatchesQuery(string title, string artist)
    {
        var words = _marketQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase) || artist.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    // --- Tabs --------------------------------------------------------------------------

    private static string RowLabel(DiscoverRow r) => r.Id switch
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

    private List<(string Id, string Title)> MarketTabList()
    {
        var tabs = new List<(string, string)>();
        if (_marketMatch != null)
        {
            tabs.Add((TabMatch, "FOR THIS SONG"));
        }

        if (_marketQuery.Length > 0)
        {
            tabs.Add((TabSearch, "SEARCH"));
        }

        tabs.AddRange(DiscoverRows.Take(SourceProtocol.MaxRows).Select(r => (RowPrefix + r.Id, RowLabel(r))));
        tabs.Add((TabCatalog, "CATALOG"));
        tabs.Add((TabYours, "ON THIS PC"));
        return tabs;
    }

    /// <summary>The current tab's id (the first tab when none is picked or the picked one went away).</summary>
    private string MarketTab
    {
        get
        {
            var tabs = MarketTabList();
            return tabs.Any(t => t.Id == _marketTabId) ? _marketTabId : tabs[0].Id;
        }
    }

    private bool OnCatalogTab => MarketTab == TabCatalog;

    private void MarketSetTab(string id)
    {
        if (id == MarketTab)
        {
            return;
        }

        _marketTabId = id;
        _marketIndex = 0;
        _marketTop = 0;
        _marketFocus = -1;
        _marketDeleteArmed = "";
        _crowd.MenuMove();
    }

    /// <summary>◀ ▶: the next or previous tab.</summary>
    private void MarketStepTab(int dir)
    {
        var tabs = MarketTabList();
        var i = tabs.FindIndex(t => t.Id == MarketTab);
        MarketSetTab(tabs[Math.Clamp(i + dir, 0, tabs.Count - 1)].Id);
    }

    private void CycleMarketFilter()
    {
        _marketFilter = (MarketFilter)(((int)_marketFilter + 1) % MarketFilterNames.Length);
        _marketIndex = 0;
        _marketTop = 0;
        _marketFocus = -1;
        _crowd.MenuMove();
        Toast($"Filter: {MarketFilterNames[(int)_marketFilter].ToLowerInvariant()}", _controls.LastInputWasGuitar ? "Orange changes it." : "Tab changes it.");
    }

    private bool PassesFilter(DiscoverItem item) => item.Offers.Any(o => _marketFilter switch
    {
        MarketFilter.Songs => o.Result.Kind != ResultKind.ChartOnly,
        MarketFilter.Charts => o.Result.Kind == ResultKind.ChartOnly,
        MarketFilter.Free => o.Result.FreeToKeep,
        MarketFilter.Guitar => o.Result.Song.Parts?.ContainsKey("guitar") == true,
        MarketFilter.Drums => o.Result.Song.Parts?.ContainsKey("drums") == true,
        _ => true,
    });

    // --- Lists -------------------------------------------------------------------------

    /// <summary>CATALOG: the free song catalog plus anything installed, filtered by the search.</summary>
    private List<CatalogSong> FreeSongs =>
        MarketTab != TabCatalog
            ? new List<CatalogSong>()
            : _catalog.AllSongs().Where(s => MatchesQuery(s.Title, s.Artist))
                .OrderBy(s => s.Artist, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The source tabs' lines: a browse row, search suggestions and results, or GET CHART's matches.</summary>
    private List<MarketEntry> MarketEntries
    {
        get
        {
            var tab = MarketTab;
            if (tab == TabMatch && _marketMatch is { } m)
            {
                // Every chart separately here (no merging): the player is picking between them.
                return m.Offers.Select(o => new MarketEntry(new DiscoverItem(o.Key, new[] { o }), null)).ToList();
            }

            if (tab == TabSearch)
            {
                var list = new List<MarketEntry>();
                if (_suggestSent.Length >= 2)
                {
                    list.AddRange(_hub.Suggestions(_suggestSent).Where(s => !s.Equals(_marketQuery.Trim(), StringComparison.OrdinalIgnoreCase)).Take(4)
                        .Select(s => new MarketEntry(null, s)));
                }

                if (_hub.SearchResults(_searchSent) is { } results)
                {
                    list.AddRange(results.Items.Where(PassesFilter).Select(i => new MarketEntry(i, null)));
                }

                return list;
            }

            if (tab.StartsWith(RowPrefix, StringComparison.Ordinal))
            {
                var row = DiscoverRows.FirstOrDefault(r => RowPrefix + r.Id == tab);
                return row == null ? new List<MarketEntry>() : row.Items.Where(PassesFilter).Select(i => new MarketEntry(i, null)).ToList();
            }

            return new List<MarketEntry>();
        }
    }

    private int MarketCount => MarketTab switch
    {
        TabCatalog => FreeSongs.Count,
        TabYours => OnThisPcSongs.Count,
        _ => MarketEntries.Count,
    };

    private CatalogSong? SelectedFreeSong => FreeSongs is var list && _marketIndex < list.Count ? list[_marketIndex] : null;

    private MarketEntry? SelectedEntry => MarketEntries is var list && _marketIndex < list.Count ? list[_marketIndex] : null;

    /// <summary>The offer a merged song uses now: the player's pick, else the first (Riffover's own first).</summary>
    private Offer Chosen(DiscoverItem item) =>
        item.Offers[Math.Clamp(_offerChoice.GetValueOrDefault(item.Key), 0, item.Offers.Count - 1)];

    private void MarketSetQuery(string q)
    {
        if (q.Length > 0 && _marketQuery.Length == 0)
        {
            _marketTabBeforeSearch = MarketTab;
            _marketTabId = TabSearch;
        }
        else if (q.Length == 0 && _marketQuery.Length > 0 && MarketTab == TabSearch)
        {
            _marketTabId = _marketTabBeforeSearch;
        }

        _marketQuery = q;
        _queryChangedAt = Now;
        _marketIndex = 0;
        _marketTop = 0;
        _marketFocus = -1;
        _marketDeleteArmed = "";
    }

    /// <summary>Per frame in EXPLORE: suggestions a moment after typing (two letters on), the search a moment later.</summary>
    private void TickMarketSearch()
    {
        if (_phase != Phase.Market)
        {
            return;
        }

        var q = _marketQuery.Trim();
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
    private void MarketScroll(int dir)
    {
        var count = MarketCount;
        _marketTop = Math.Clamp(_marketTop + dir, 0, Math.Max(0, count - MarketVisibleRows));
        _marketIndex = Math.Clamp(_marketIndex, _marketTop, Math.Max(_marketTop, Math.Min(count - 1, _marketTop + MarketVisibleRows - 1)));
    }

    private void MarketNav(int delta)
    {
        var count = MarketCount;
        if (count == 0)
        {
            return;
        }

        var next = Math.Clamp(_marketIndex + delta, 0, count - 1);
        if (next != _marketIndex)
        {
            _marketIndex = next;
            _marketDeleteArmed = "";
            _marketFocus = -1;
            _crowd.MenuMove();
        }

        if (_marketIndex < _marketTop)
        {
            _marketTop = _marketIndex;
        }
        else if (_marketIndex >= _marketTop + MarketVisibleRows)
        {
            _marketTop = _marketIndex - MarketVisibleRows + 1;
        }
    }

    /// <summary>
    /// Enter / Green: in the list, opens the selected item's buttons (a suggestion searches instead); on a button, presses it.
    /// </summary>
    private void MarketConfirm()
    {
        var tab = MarketTab;
        if (tab != TabCatalog && tab != TabYours && SelectedEntry is { Suggestion: { } suggestion })
        {
            _crowd.MenuConfirm();
            MarketSetQuery(suggestion);
            _queryChangedAt = Now - 1; // search right away: it was picked, not typed
            return;
        }

        var actions = SelectedMarketDetail()?.Actions;
        var focus = MarketFocusIn(actions);
        if (_marketFocus < 0 || focus < 0)
        {
            _marketFocus = MarketFirstEnabled(actions);
            if (_marketFocus >= 0)
            {
                _crowd.MenuConfirm();
            }

            return;
        }

        _marketFocus = focus;
        MarketAction(focus);
    }

    /// <summary>Leaves the buttons for the list (Esc / Red).</summary>
    private void MarketUnfocus()
    {
        _marketFocus = -1;
        _marketDeleteArmed = "";
        _crowd.MenuBack();
    }

    /// <summary>◀ ▶ (or ↑↓, strum) on the buttons: the next enabled one that way.</summary>
    private void MarketFocusStep(int dir)
    {
        var actions = SelectedMarketDetail()?.Actions;
        var at = MarketFocusIn(actions);
        if (actions == null || at < 0)
        {
            _marketFocus = -1;
            return;
        }

        for (var i = at + Math.Sign(dir); i >= 0 && i < actions.Length; i += Math.Sign(dir))
        {
            if (actions[i].Enabled)
            {
                _marketFocus = i;
                _marketDeleteArmed = "";
                _crowd.MenuMove();
                return;
            }
        }
    }

    private static int MarketFirstEnabled((string Label, bool Enabled)[]? actions) =>
        actions == null ? -1 : Array.FindIndex(actions, a => a.Enabled);

    /// <summary>The focused button, kept on an enabled one when the buttons change (e.g. DOWNLOAD becomes PLAY); -1 in the list.</summary>
    private int MarketFocusIn((string Label, bool Enabled)[]? actions)
    {
        if (_marketFocus < 0 || actions == null)
        {
            return -1;
        }

        return _marketFocus < actions.Length && actions[_marketFocus].Enabled ? _marketFocus : MarketFirstEnabled(actions);
    }

    /// <summary>The selected item's detail (with its buttons), or null when the list is empty.</summary>
    private MarketDetail? SelectedMarketDetail()
    {
        var tab = MarketTab;
        if (tab == TabCatalog)
        {
            var free = FreeSongs;
            return _marketIndex < free.Count ? FreeDetail(free[_marketIndex]) : null;
        }

        if (tab == TabYours)
        {
            var songs = OnThisPcSongs;
            return _marketIndex < songs.Count ? OnThisPcDetail(songs[_marketIndex], songs) : null;
        }

        var entries = MarketEntries;
        return _marketIndex < entries.Count
            ? entries[_marketIndex].Item is { } sel ? DiscoverDetail(sel, tab == TabMatch) : SuggestionDetail(entries[_marketIndex].Suggestion!)
            : null;
    }

    /// <summary>A source result's buttons: get / play, switch source, delete.</summary>
    private void DiscoverAction(int action)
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
            case MarketActionPrimary when busy:
                if (CatalogIdFor(o) is { } cid)
                {
                    _crowd.MenuBack();
                    Toast($"Downloading “{Short(o.Result.Title)}”", "Press Delete (or Select) to cancel.");
                }

                break;
            case MarketActionPrimary when installed:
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
                EnterPartSelect(entry, Phase.Market);
                break;
            case MarketActionPrimary:
                InstallOffer(o, MarketTab == TabMatch ? _marketMatch?.Snap : null);
                break;
            case MarketActionChart when item.Offers.Count > 1:
                _offerChoice[item.Key] = (_offerChoice.GetValueOrDefault(item.Key) + 1) % item.Offers.Count;
                _marketDeleteArmed = "";
                _crowd.MenuMove();
                break;
            case MarketActionDelete when busy:
                if (CatalogIdFor(o) is { } downloading)
                {
                    _crowd.MenuBack();
                    _catalog.Cancel(downloading);
                }

                break;
            case MarketActionDelete when installed:
                if (_marketDeleteArmed != o.Key)
                {
                    _marketDeleteArmed = o.Key;
                    _crowd.MenuBack();
                    return;
                }

                _marketDeleteArmed = "";
                UninstallOffer(o);
                _crowd.MenuBack();
                Toast($"Deleted “{Short(o.Result.Title)}”", "Your scores stay, for if you get it again.");
                break;
        }
    }

    /// <summary>A detail button (or F5 / Delete): on CATALOG the free song's actions, on source tabs the result's.</summary>
    private void MarketAction(int action)
    {
        if (!OnCatalogTab)
        {
            if (SelectedEntry is { Suggestion: not null } && action == MarketActionPrimary)
            {
                MarketConfirm();
            }
            else if (MarketTab == TabYours)
            {
                OnThisPcAction(action);
            }
            else
            {
                DiscoverAction(action);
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
            case MarketActionPrimary when busy:
                _crowd.MenuBack();
                Toast($"Downloading “{Short(song.Title)}”", "Press Delete (or Select) to cancel.");
                break;
            case MarketActionPrimary when installed:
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
                EnterPartSelect(entry, Phase.Market);
                break;
            case MarketActionPrimary:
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
            case MarketActionChart when installed:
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
            case MarketActionDelete when busy:
                _crowd.MenuBack();
                _catalog.Cancel(song.Id);
                break;
            case MarketActionDelete when installed:
                if (_marketDeleteArmed != song.Id)
                {
                    _marketDeleteArmed = song.Id;
                    _crowd.MenuBack();
                    return;
                }

                _marketDeleteArmed = "";
                if (LibraryEntryFor(song) is { } chart)
                {
                    ChartLibrary.Delete(chart.Path);
                }

                _catalog.Uninstall(song.Id);
                _crowd.MenuBack();
                Toast($"Deleted “{Short(song.Title)}”", "Your scores stay, for if you download it again.");
                RefreshLibrary();
                break;
        }
    }

    private void MarketPointer(UiEvent e)
    {
        switch (e.Kind)
        {
            case UiKind.MarketTab:
                var (tabs, first) = MarketTabWindow();
                if (first + e.Index < tabs.Count)
                {
                    MarketSetTab(tabs[first + e.Index].Id);
                }

                break;
            case UiKind.MarketHover when e.Index != _marketIndex:
                MarketNav(e.Index - _marketIndex);
                break;
            case UiKind.MarketActivate:
                if (e.Index == _marketIndex)
                {
                    if (_marketFocus < 0)
                    {
                        MarketConfirm(); // the selected row again: its buttons
                    }
                }
                else
                {
                    MarketNav(e.Index - _marketIndex);
                }

                break;
            case UiKind.MarketAction:
                _marketFocus = e.Index;
                MarketAction(e.Index);
                break;
        }
    }

    /// <summary>The tabs on screen: at most <see cref="MarketTabsShown"/>, scrolled to keep the current one in view.</summary>
    private (List<(string Id, string Title)> Tabs, int First) MarketTabWindow()
    {
        var tabs = MarketTabList();
        var i = Math.Max(0, tabs.FindIndex(t => t.Id == MarketTab));
        var first = Math.Clamp(i - MarketTabsShown / 2, 0, Math.Max(0, tabs.Count - MarketTabsShown));
        return (tabs, first);
    }

    /// <summary>The note beside the title: sources, which are unreachable (Riffover's own said plainly), and the filter.</summary>
    private string MarketBadge()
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
            text = "NO SOURCES ON · SETTINGS → SOURCES";
        }
        else
        {
            text = $"{on} SOURCE{(on == 1 ? "" : "S")}";
        }

        if (down > 0)
        {
            text += $" · {down} OTHER{(down == 1 ? "" : "S")} UNREACHABLE";
        }

        return _marketFilter == MarketFilter.All ? text : $"{text} · {MarketFilterNames[(int)_marketFilter]}";
    }

    private void BuildMarket(HudModel m)
    {
        BuildMarketLists(m);
        if (m.MarketDetail is { } d)
        {
            m.MarketDetail = d with { Focus = MarketFocusIn(d.Actions) };
        }

        m.MarketFocused = m.MarketDetail?.Focus >= 0;
    }

    private void BuildMarketLists(HudModel m)
    {
        var (tabs, first) = MarketTabWindow();
        var shown = tabs.Skip(first).Take(MarketTabsShown).ToList();
        m.MarketTabs = shown.Select(t => t.Title).ToList();
        m.MarketTab = shown.FindIndex(t => t.Id == MarketTab);
        m.MarketIndex = _marketIndex;
        m.MarketTop = _marketTop;
        m.MarketQuery = _marketQuery;
        // If Riffover's servers are down (or gone), say so plainly; nothing else in the game depends on them.
        m.MarketBadge = MarketBadge();

        var tab = MarketTab;
        if (tab == TabCatalog)
        {
            var free = FreeSongs;
            m.MarketEmpty = _marketQuery.Length > 0 && _catalog.AllSongs().Count > 0
                ? $"No songs match “{_marketQuery}”.\n\nBackspace to edit the search, Esc to clear it."
                : _catalog.Status == CatalogStatus.Failed
                    ? "Riffover's listings can't be reached right now.\n\nEverything else still works: your setlist, downloaded songs, STUDIO, your songs folders and other sources. "
                      + $"It tries again when you come back here.\n\nLast error: {_catalog.LastError}"
                    : "Loading the free song list…";
            m.MarketRows = free.Select(FreeRow).ToList();
            m.MarketDetail = _marketIndex < free.Count ? FreeDetail(free[_marketIndex]) : null;
            return;
        }

        if (tab == TabYours)
        {
            var songs = OnThisPcSongs;
            m.MarketEmpty = _marketQuery.Length > 0
                ? $"Nothing on this PC matches “{_marketQuery}”.\n\nBackspace to edit the search, Esc to clear it."
                : "Nothing here yet.\n\nSongs you download, get from a source or chart in STUDIO show up here, biggest first, ready to play or delete.";
            m.MarketRows = songs.Select(OnThisPcRow).ToList();
            m.MarketDetail = _marketIndex < songs.Count ? OnThisPcDetail(songs[_marketIndex], songs) : null;
            return;
        }

        var entries = MarketEntries;
        m.MarketRows = entries.Select(e => e.Item is { } item ? DiscoverRowFor(item, tab == TabMatch) : SuggestionRow(e.Suggestion!)).ToList();
        m.MarketDetail = _marketIndex < entries.Count
            ? entries[_marketIndex].Item is { } sel ? DiscoverDetail(sel, tab == TabMatch) : SuggestionDetail(entries[_marketIndex].Suggestion!)
            : null;
        m.MarketEmpty = MarketEmptyFor(tab);
    }

    private string MarketEmptyFor(string tab)
    {
        var filtered = _marketFilter != MarketFilter.All
            ? $"\n\nThe filter is on: {MarketFilterNames[(int)_marketFilter].ToLowerInvariant()}. {(_controls.LastInputWasGuitar ? "Orange" : "Tab")} changes it."
            : "";
        if (tab == TabSearch)
        {
            var results = _hub.SearchResults(_searchSent);
            return results is null or { Pending: true } || _searchSent != _marketQuery.Trim()
                ? $"Searching your sources for “{_marketQuery}”…"
                : $"No results for “{_marketQuery}” on your sources.{filtered}\n\nBackspace to edit the search, Esc to clear it.";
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

    /// <summary>The difficulties Discover shows, easiest first: the standard four, then Expert+ (2x kick).</summary>
    private static readonly string[] ShownDifficulties = [.. SourceProtocol.Difficulties, Chart.Key(Difficulty.ExpertPlus)];

    /// <summary>A difficulty's short label: E, M, H, X, and X+ for Expert+.</summary>
    private static string DifficultyLetter(string id) => id == Chart.Key(Difficulty.ExpertPlus) ? "X+" : char.ToUpperInvariant(id[0]).ToString();

    /// <summary>"E M H X X+", the difficulties charted for any part.</summary>
    private static string DifficultyLetters(SourceResult r)
    {
        var all = (r.Song.Parts ?? new()).Values.SelectMany(d => d.Keys).ToHashSet();
        return string.Join(" ", ShownDifficulties.Where(all.Contains).Select(DifficultyLetter));
    }

    private MarketRow DiscoverRowFor(DiscoverItem item, bool match)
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
        var state = OfferBusy(o) ?? (OfferInstalled(o) ? "IN SETLIST" : r.FreeToKeep ? "CC · FREE TO KEEP" : "");
        var stat = r.Kind == ResultKind.ChartOnly ? FormatTime(r.DurationSec) : SongInstall.FormatSize(r.TotalSize);
        return new MarketRow(r.Title, r.Artist, by, tags.ToArray(), state, stat);
    }

    /// <summary>"94% ▲ · 210" from the source's vote counts, or "".</summary>
    private static string RatingLabel(SourceResult r) => r.Song.Rating is { } v ? Online.Ratings.Label(v.Up, v.Down) : "";

    /// <summary>Best rated first (by the Wilson lower bound on the thumbs-up share); ties keep Riffover's own first, then source order.</summary>
    private static List<Offer> BestRatedFirst(IEnumerable<Offer> offers) =>
        offers.OrderByDescending(o => o.Result.Song.Rating is { } v ? Online.Ratings.Rank(v.Up, v.Down) : 0).ThenByDescending(o => o.Official).ToList();

    private static MarketRow SuggestionRow(string s) => new(s, "", "Suggestion", new[] { "SEARCH FOR THIS" }, "", "");

    private MarketDetail SuggestionDetail(string s) =>
        new(s, "", "A suggestion from your sources", Array.Empty<(string, string)>(), Array.Empty<string>(), "")
        {
            Eyebrow = "Suggestion",
            Actions = new[] { ("SEARCH", true) },
            Footer = _controls.LastInputWasGuitar ? "Green searches for it." : "Enter searches for it; keep typing to narrow it down.",
        };

    private MarketDetail DiscoverDetail(DiscoverItem item, bool match)
    {
        var o = Chosen(item);
        var r = o.Result;
        var installed = OfferInstalled(o);
        var busy = OfferBusy(o);
        var status = _hub.StatusOf(o.SourceUrl);
        var facts = new List<(string, string)>
        {
            ("SOURCE", item.Offers.Count > 1 ? $"{o.SourceName} ({item.Offers.ToList().IndexOf(o) + 1} of {item.Offers.Count})" : o.SourceName),
            ("LICENSE", LicenseLabel(r)),
            ("CHART BY", $"{r.Song.Charter ?? "unknown"}{(OriginLabel(r) is { Length: > 0 } og ? $" · {og.ToLowerInvariant()}" : "")}"),
            ("RATING", RatingLabel(r) is { Length: > 0 } rating ? $"{rating} {(r.Song.Rating!.Up + r.Song.Rating.Down == 1 ? "rating" : "ratings")}" : o.Official ? "No ratings yet" : "Not rated on this source"),
            ("LENGTH", r.DurationSec > 0 ? FormatTime(r.DurationSec) : "unknown"),
            ("DOWNLOAD", SongInstall.FormatSize(r.TotalSize)),
            ("STATUS", busy is { } b ? b[0] + b[1..].ToLowerInvariant() : installed ? "In your setlist" : "Not downloaded"),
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
        var armed = _marketDeleteArmed == o.Key;
        var primary = busy != null
            ? (CatalogIdFor(o) != null ? "CANCEL" : "INSTALLING…", CatalogIdFor(o) != null)
            : installed ? ("PLAY", true)
            : (r.Kind == ResultKind.ChartOnly ? $"GET CHART · {SongInstall.FormatSize(r.TotalSize)}" : $"GET · {SongInstall.FormatSize(r.TotalSize)}", true);
        return new MarketDetail(r.Title, r.Artist, r.Song.License.Credit.Length > 0 ? r.Song.License.Credit : $"From {o.SourceName}", facts.ToArray(), lines.ToArray(), keep)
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
                (armed ? "PRESS AGAIN TO DELETE" : "DELETE", installed),
            },
            Footer = $"From {o.SourceName}. Nothing downloads until you choose GET; every file is checked (size and checksum) before it's installed.",
        };
    }

    /// <summary>"DOWNLOADING 42%", "QUEUED", "DOWNLOADED" or "FREE".</summary>
    private string FreeState(CatalogSong s) =>
        _catalog.DownloadingId == s.Id ? $"DOWNLOADING {_catalog.Progress * 100:0}%"
        : _catalog.IsQueued(s.Id) ? "QUEUED"
        : _catalog.Installed.ContainsKey(s.Id) ? "DOWNLOADED"
        : "FREE";

    private MarketRow FreeRow(CatalogSong s)
    {
        var installed = _catalog.Installed.ContainsKey(s.Id);
        var entry = installed ? LibraryEntryFor(s) : null;
        var generated = entry != null ? entry.Provenance?.Origin == ChartOrigin.Generated : s.ChartIsGenerated;
        var chips = new List<string> { "GUITAR", generated ? "RIFFOVER CHART" : "HAND-MADE CHART" };
        return new MarketRow(s.Title, s.Artist, $"{FormatTime(s.DurationSec)}  ·  {s.License.Name}", chips.ToArray(), FreeState(s),
            installed ? "IN SETLIST" : SongInstall.FormatSize(s.TotalSize));
    }

    private MarketDetail FreeDetail(CatalogSong s)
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
        var armed = _marketDeleteArmed == s.Id;
        var actions = new (string, bool)[]
        {
            (busy ? "CANCEL" : installed ? "PLAY" : $"DOWNLOAD · {SongInstall.FormatSize(s.TotalSize)}", true),
            (IsCatalogChart(entry, s) || entry == null ? "GENERATE CHART" : s.ChartIsGenerated ? "SONG'S OWN CHART" : "HAND-MADE CHART", installed),
            (armed ? "PRESS AGAIN TO DELETE" : "DELETE", installed),
        };
        return LinkConfirmDetail(s, new MarketDetail(s.Title, s.Artist, s.Credit, facts.ToArray(), parts, status)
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

    private static MarketDetail MarketDetailFor(SongEntry s)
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

        return new MarketDetail(s.Title, s.Artist, ChartByLine(s), facts.ToArray(), lines,
            $"Shared, it would be listed as “Generated from {(src is { App.Length: > 0 } ? src.App : "your music app")}”, for the {FormatTime(s.DurationSec)} recording.");
    }
}
