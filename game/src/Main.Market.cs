using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// DISCOVER (Phase.Market in code): browsing the player's song sources. Live today: FREE SONGS, the catalog of free, openly licensed songs (only ever
/// songs whose license allows sharing them) with ready-made charts (hand-made, or made ahead of time
/// by Riffover's charter), downloaded from
/// content.riffover.com and played in the game's own player, no music app needed (see
/// Main.Local.cs). Enter downloads a song, then plays it; F5 (Start) switches its chart between the
/// song's own and one charted on this PC; Delete (Select) removes it.
///
/// Still a preview, and marked as coming soon: charts players share for songs they play in their
/// own app. The shape of that part:
/// - Tabs: charts that fit your setlist, top rated, and your own charts.
/// - A listing is a chart plus its provenance: who made it (a player, or which charter version),
///   which recording it follows ("generated from your music app, 2:37"), its parts and difficulties.
/// - Charts only, never audio: a download plays against the player's own copy of the song, so a
///   listing has to match the recording (title, artist, length) to be offered.
/// Nothing is sent for those yet; YOUR CHARTS shows your own charts as they'd look shared.
/// </summary>
public partial class Main
{
    private static readonly string[] MarketTabNames = { "FREE SONGS", "FOR YOUR SETLIST", "TOP RATED", "YOUR CHARTS" };
    private const int MarketFree = 0;
    private const int MarketYours = 3;

    private static readonly string[] MarketEmptyText =
    {
        "",
        "Coming soon: better charts for songs you already have.\n\nWhen players can share charts, this tab lists checked charts that match recordings in your setlist, so you can swap a generated chart for one a player tuned by hand.",
        "Coming soon: the best charts, rated by players who played them through.\n\nRatings will only count from finished songs, and every chart is checked before it's listed: it has to load, play all the way through, and line up with the recording it names.",
        "Nothing here yet.\n\nSongs you learn show up in this tab, shown the way they'd be listed if you shared them.",
    };

    // Detail-card buttons on a free song (also F5 / Delete, Start / Select).
    private const int MarketActionPrimary = 0;
    private const int MarketActionChart = 1;
    private const int MarketActionDelete = 2;

    private const int MarketVisibleRows = Hud.MarketVisible;
    private int _marketTab = MarketFree;
    private int _marketIndex;
    private int _marketTop;
    private string _marketQuery = "";
    private string _marketDeleteArmed = "";

    private void EnterMarket()
    {
        DeactivateLocal();
        _phase = Phase.Market;
        _marketTab = MarketFree;
        _marketIndex = 0;
        _marketTop = 0;
        _marketQuery = "";
        _marketDeleteArmed = "";
        _catalog.Refresh();
    }

    private bool MatchesQuery(string title, string artist)
    {
        var words = _marketQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase) || artist.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>YOUR CHARTS: your own charts, filtered by the search (every word in the title or artist).</summary>
    private List<SongEntry> MarketSongs =>
        _marketTab != MarketYours
            ? new List<SongEntry>()
            : _library.Where(s => MatchesQuery(s.Title, s.Artist) && CatalogSongFor(s.TrackKey) == null && !s.Imported).OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>FREE SONGS: the catalog plus anything installed, filtered by the search.</summary>
    private List<CatalogSong> FreeSongs =>
        _marketTab != MarketFree
            ? new List<CatalogSong>()
            : _catalog.AllSongs().Where(s => MatchesQuery(s.Title, s.Artist))
                .OrderBy(s => s.Artist, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ToList();

    private int MarketCount => _marketTab == MarketFree ? FreeSongs.Count : MarketSongs.Count;

    private CatalogSong? SelectedFreeSong => FreeSongs is var list && _marketIndex < list.Count ? list[_marketIndex] : null;

    private void MarketSetQuery(string q)
    {
        _marketQuery = q;
        _marketIndex = 0;
        _marketTop = 0;
        _marketDeleteArmed = "";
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

    private void MarketSetTab(int tab)
    {
        tab = Math.Clamp(tab, 0, MarketTabNames.Length - 1);
        if (tab == _marketTab)
        {
            return;
        }

        _marketTab = tab;
        _marketIndex = 0;
        _marketTop = 0;
        _marketDeleteArmed = "";
        _crowd.MenuMove();
    }

    private void MarketConfirm()
    {
        if (_marketTab == MarketFree)
        {
            MarketAction(MarketActionPrimary);
            return;
        }

        _crowd.MenuBack();
        Toast("Coming soon", _marketTab == MarketYours
            ? "Sharing your charts isn't live yet. This is how they'll be listed."
            : "Charts shared by players aren't live yet. The FREE SONGS tab is.");
    }

    /// <summary>Download / play, switch chart, or delete the selected free song.</summary>
    private void MarketAction(int action)
    {
        if (_marketTab != MarketFree || SelectedFreeSong is not { } song)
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
                MarketSetTab(e.Index);
                break;
            case UiKind.MarketHover when e.Index != _marketIndex:
                MarketNav(e.Index - _marketIndex);
                break;
            case UiKind.MarketActivate:
                if (e.Index == _marketIndex)
                {
                    MarketConfirm();
                }
                else
                {
                    MarketNav(e.Index - _marketIndex);
                }

                break;
            case UiKind.MarketAction:
                MarketAction(e.Index);
                break;
        }
    }

    private void BuildMarket(HudModel m)
    {
        m.MarketTabs = MarketTabNames;
        m.MarketTab = _marketTab;
        m.MarketIndex = _marketIndex;
        m.MarketTop = _marketTop;
        m.MarketQuery = _marketQuery;
        // If Riffover's servers are down (or gone), say so plainly; nothing else in the game depends on them.
        m.MarketBadge = _catalog.Status switch
        {
            CatalogStatus.Offline => "RIFFOVER'S LISTINGS UNREACHABLE · SHOWING SAVED LIST",
            CatalogStatus.Failed => "RIFFOVER'S LISTINGS UNREACHABLE",
            _ => "RIFFOVER SOURCE · FREE SONGS · PLAYER CHARTS SOON",
        };

        if (_marketTab == MarketFree)
        {
            var free = FreeSongs;
            m.MarketEmpty = _marketQuery.Length > 0 && _catalog.AllSongs().Count > 0
                ? $"No songs match “{_marketQuery}”.\n\nBackspace to edit the search, Esc to clear it."
                : _catalog.Status == CatalogStatus.Failed
                    ? "Riffover's listings can't be reached right now.\n\nEverything else still works: your setlist, downloaded songs, LEARN, your songs folders and other sources. "
                      + $"It tries again when you come back here.\n\nLast error: {_catalog.LastError}"
                    : "Loading the free song list…";
            m.MarketRows = free.Select(FreeRow).ToList();
            m.MarketDetail = _marketIndex < free.Count ? FreeDetail(free[_marketIndex]) : null;
            return;
        }

        var songs = MarketSongs;
        m.MarketEmpty = _marketQuery.Length > 0 && _marketTab == MarketYours
            ? $"No charts match “{_marketQuery}”.\n\nBackspace to edit the search, Esc to clear it."
            : MarketEmptyText[_marketTab];
        m.MarketRows = songs.Select(s => new MarketRow(s.Title, s.Artist, ChartByLine(s), PartTags(s), "YOURS",
            $"{s.NotesFor(Instrument.Guitar)[3]} NOTES")).ToList();
        m.MarketDetail = _marketIndex < songs.Count ? MarketDetailFor(songs[_marketIndex]) : null;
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
