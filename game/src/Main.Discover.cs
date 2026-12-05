using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Riffover.Bridge;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Discover;
using Riffover.Platform;

namespace Riffover;

/// <summary>
/// Discover's sources (docs/search-protocol.md): Riffover's own (preinstalled) and any the player adds in
/// Settings → SOURCES or with a riffover://add-source link. <see cref="DiscoverHub"/> asks them all, each on
/// its own, so one that's down never breaks the rest (docs/works-without-riffover.md).
///
/// Installing a result:
///  - a catalog song from Riffover's source: the catalog's own download (Main.Local.cs);
///  - any other full song (chart + Ogg audio): the same verified download, as a catalog song with its own URLs;
///  - a chart only: a Riffover chart goes straight into the library; a notes.mid / notes.chart becomes a song
///    folder (with a song.ini from the listing) under user://discover/packages;
///  - a .sng or .zip package: checked and unpacked there too.
/// That folder is one of the community importer's roots (Main.Import.cs), so what's in it plays like any
/// imported chart, along with the music app.
///
/// Also here: "charts for what's playing". When the song in the music app isn't in the setlist, the main
/// menu asks every source's /match (debounced, cached per track key, never blocking) and offers GET CHART.
/// </summary>
public partial class Main
{
    private DiscoverHub _hub = null!;
    private SourceClient _installClient = null!;
    private DiscoverInstalls _installs = null!;
    private readonly ConcurrentQueue<Action> _discoverDone = new();

    /// <summary>Installs running now, by install id: what to show on the row.</summary>
    private readonly Dictionary<string, float> _installing = new();

    private static string DiscoverDir => ProjectSettings.GlobalizePath("user://discover");

    /// <summary>Song folders made or unpacked from sources: one of the importer's roots.</summary>
    private static string PackagesDir => System.IO.Path.Combine(DiscoverDir, "packages");

    private void InitDiscover()
    {
        Directory.CreateDirectory(PackagesDir);
        var agent = $"Riffover/{ThisBuild.Label}";
        _hub = new DiscoverHub(new SourceClient(agent), System.IO.Path.Combine(DiscoverDir, "cache"), msg => GD.Print(msg));
        _installClient = new SourceClient(agent);
        _installs = new DiscoverInstalls(System.IO.Path.Combine(DiscoverDir, "installed.json"));

        // Testing against a local copy of the website: --official-source=http://localhost:3103/api/discover (not in exported builds).
        if (!OS.HasFeature("template") && AllCmdlineArgs().FirstOrDefault(a => a.StartsWith("--official-source=", StringComparison.Ordinal)) is { } arg
            && SourceUrl.TryNormalize(arg["--official-source=".Length..], allowLocal: true, out var url, out _, out _))
        {
            _officialOverride = url;
            GD.Print($"[discover] Riffover's source from {url}");
        }

        _hub.SetSources(EffectiveSources());
        // Manifests and rows in the background, so GET CHART knows which sources match. Failing is fine.
        _hub.RefreshBrowse();
    }

    private string? _officialOverride;

    /// <summary>The player's sources, with Riffover's own pointed at a local copy when testing (--official-source).</summary>
    private List<SourceConfig> EffectiveSources() => _officialOverride == null
        ? _settings.Sources
        : _settings.Sources.Select(s => s.Official ? new SourceConfig { Url = _officialOverride, Name = s.Name, Enabled = s.Enabled, Official = true, Local = true } : s).ToList();

    private void DisposeDiscover()
    {
        _hub?.Dispose();
        _installClient?.Dispose();
    }

    /// <summary>The player's sources changed: save, and tell the hub.</summary>
    private void SourcesChanged()
    {
        _settings.Sources = SourceList.Sanitize(_settings.Sources);
        _settings.Save();
        _hub.SetSources(EffectiveSources());
        _hub.RefreshBrowse(force: true);
        _matchCache.Clear();
        _rowsAt = -1;
    }

    private void TickDiscover(MediaSnapshot snap)
    {
        while (_discoverDone.TryDequeue(out var done))
        {
            done();
        }

        TickMarketSearch();
        TickMatch(snap);
        TickAddSource();
    }

    // --- Rows ------------------------------------------------------------------------

    private IReadOnlyList<DiscoverRow> _rows = Array.Empty<DiscoverRow>();
    private double _rowsAt = -1;

    /// <summary>The merged browse rows, recomputed a few times a second at most.</summary>
    private IReadOnlyList<DiscoverRow> DiscoverRows
    {
        get
        {
            if (_rowsAt < 0 || Now - _rowsAt > 0.4)
            {
                _rows = _hub.Rows();
                _rowsAt = Now;
            }

            return _rows;
        }
    }

    // --- Installing --------------------------------------------------------------------

    /// <summary>The catalog id an offer installs under when it goes the catalog's way, else null.</summary>
    private string? CatalogIdFor(Offer o)
    {
        if (o.Official && CatalogSongById(o.Result.Id) != null)
        {
            return o.Result.Id;
        }

        if (o.Result.Kind != ResultKind.FullSong)
        {
            return null;
        }

        if (o.Official && Guid.TryParse(o.Result.Id, out var g))
        {
            return DeepLink.CommunityPrefix + g.ToString("D"); // the same id a riffover://community link installs under
        }

        var id = DiscoverInstaller.InstallIdOf(o);
        return DiscoverInstaller.ToCatalogSong(o, id) != null ? id : null;
    }

    private CatalogSong? CatalogSongById(string id) => _catalog.AllSongs().FirstOrDefault(s => s.Id == id);

    private bool OfferInstalled(Offer o) =>
        CatalogIdFor(o) is { } cid ? _catalog.Installed.ContainsKey(cid) : _installs.Get(DiscoverInstaller.InstallIdOf(o)) != null;

    /// <summary>"DOWNLOADING 42%", "QUEUED", "INSTALLING…", or null when nothing's going on.</summary>
    private string? OfferBusy(Offer o)
    {
        if (CatalogIdFor(o) is { } cid)
        {
            return _catalog.DownloadingId == cid ? $"DOWNLOADING {_catalog.Progress * 100:0}%" : _catalog.IsQueued(cid) ? "QUEUED" : null;
        }

        return _installing.TryGetValue(DiscoverInstaller.InstallIdOf(o), out var p) ? p > 0 ? $"DOWNLOADING {p * 100:0}%" : "INSTALLING…" : null;
    }

    /// <summary>
    /// Get one result. <paramref name="playAs"/>: the music app's song it's for (GET CHART), so a chart lands
    /// under that recording's title, artist and length and PLAY finds it.
    /// </summary>
    private void InstallOffer(Offer o, MediaSnapshot? playAs = null)
    {
        var r = o.Result;
        if (OfferInstalled(o) || OfferBusy(o) != null)
        {
            return;
        }

        if (CatalogIdFor(o) is { } cid)
        {
            var song = CatalogSongById(cid);
            if (song == null)
            {
                song = DiscoverInstaller.ToCatalogSong(o, cid)!;
                _catalog.AddLinked(song);
            }

            if (_catalog.Download(song))
            {
                _crowd.MenuConfirm();
                Toast($"Downloading “{Short(r.Title)}”", $"{SongInstall.FormatSize(song.TotalSize)} from {o.SourceName}. It goes in your setlist when it's done.");
            }
            else
            {
                _crowd.MenuBack();
                Toast("Can't download right now", "Try again in a moment.");
            }

            return;
        }

        var id = DiscoverInstaller.InstallIdOf(o);
        var title = playAs?.Title ?? r.Title;
        var artist = playAs?.Artist ?? r.Artist;
        var duration = playAs?.DurationSec ?? r.DurationSec;
        _installing[id] = 0;
        _crowd.MenuConfirm();
        Toast($"Getting “{Short(r.Title)}”", $"{SongInstall.FormatSize(r.TotalSize)} from {o.SourceName}. Every file is checked before it's installed.");
        GD.Print($"[discover] installing {o.Key} ({r.Kind}) as {id}");
        _ = Task.Run(async () =>
        {
            try
            {
                var record = new InstallRecord
                {
                    InstallId = id,
                    SourceUrl = o.SourceUrl,
                    SourceName = o.SourceName,
                    ResultId = r.Id,
                    Title = title,
                    Artist = artist,
                    DurationSec = duration,
                    LicenseId = r.Song.License.Id,
                    LicenseName = r.Song.License.Name ?? r.Song.License.Id,
                    Credit = r.Song.License.Credit,
                    InstalledAt = DateTime.UtcNow,
                };
                var folder = System.IO.Path.Combine(PackagesDir, id);
                if (r.Kind == ResultKind.Package)
                {
                    await DiscoverInstaller.InstallPackageAsync(_installClient, o, folder, read => _discoverDone.Enqueue(() => _installing[id] = (float)(read / (double)Math.Max(1, r.TotalSize))), CancellationToken.None);
                    record.Kind = "folder";
                    record.Path = folder;
                    _discoverDone.Enqueue(() => FinishFolderInstall(record));
                    return;
                }

                var temp = System.IO.Path.Combine(DiscoverDir, "tmp", id);
                if (Directory.Exists(temp))
                {
                    Directory.Delete(temp, recursive: true);
                }

                var chartPath = await DiscoverInstaller.DownloadChartAsync(_installClient, o, temp, CancellationToken.None);
                if (chartPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    var chart = AuthoredChart.Read(chartPath, title, artist, duration);
                    _discoverDone.Enqueue(() =>
                    {
                        try
                        {
                            FinishChartInstall(record, chart, o);
                        }
                        finally
                        {
                            TryDeleteDir(temp);
                        }
                    });
                    return;
                }

                // notes.mid / notes.chart: a song folder for the importer, named by the listing (or what's playing).
                DiscoverInstaller.WriteSongIni(temp, title, artist, r.Song.Charter ?? "", duration);
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }

                Directory.Move(temp, folder);
                record.Kind = "folder";
                record.Path = folder;
                _discoverDone.Enqueue(() => FinishFolderInstall(record));
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[discover] install of {o.Key} failed: {ex.Message}");
                var why = ex is SourceException or InvalidDataException ? ex.Message : $"something went wrong ({ex.Message})";
                _discoverDone.Enqueue(() =>
                {
                    _installing.Remove(id);
                    Toast($"Couldn't get “{Short(r.Title)}”", $"From {o.SourceName}: {why}. Nothing was installed.");
                });
            }
        });
    }

    private void FinishChartInstall(InstallRecord record, Chart chart, Offer o)
    {
        _installing.Remove(record.InstallId);
        var key = TrackKeys.Make(record.Artist, record.Title, record.DurationSec);
        chart.Provenance = new Provenance
        {
            Origin = o.Result.Song.ChartOrigin == "generated" ? ChartOrigin.Generated : ChartOrigin.Authored,
            Author = o.Result.Song.Charter,
            Source = new SourceMedia { Title = record.Title, Artist = record.Artist, DurationSec = record.DurationSec, App = o.SourceName, Url = o.Result.Song.Recording },
            CreatedAt = DateTime.UtcNow,
            ListingId = $"{o.SourceKey}:{o.Result.Id}",
        };
        var path = SongLibrary.Find(_library, record.Artist, record.Title, record.DurationSec) is { Imported: false } existing ? existing.Path : ChartLibrary.ChartPath(key);
        File.WriteAllText(path + ".tmp", chart.ToJson());
        File.Move(path + ".tmp", path, overwrite: true);
        record.Kind = "chart";
        record.Path = path;
        _installs.Add(record);
        _libraryDirty = true;
        _matchCache.Clear();
        Toast($"Got the chart for “{Short(record.Title)}”", $"It's in your setlist. Play the song in your music app and choose PLAY.");
    }

    private void FinishFolderInstall(InstallRecord record)
    {
        _installing.Remove(record.InstallId);
        _installs.Add(record);
        _matchCache.Clear();
        StartImportScan(manual: false);
        Toast($"Got “{Short(record.Title)}”", "It's in your setlist once it's read. Play the song in your music app and choose PLAY.");
    }

    /// <summary>The library song an installed offer became, if it's there yet.</summary>
    private SongEntry? LibraryEntryForOffer(Offer o)
    {
        if (CatalogIdFor(o) is { } cid)
        {
            return _catalog.Installed.TryGetValue(cid, out var song) ? LibraryEntryFor(song) : null;
        }

        var rec = _installs.Get(DiscoverInstaller.InstallIdOf(o));
        if (rec == null)
        {
            return null;
        }

        return rec.Kind == "chart"
            ? _library.FirstOrDefault(e => string.Equals(e.Path, rec.Path, StringComparison.OrdinalIgnoreCase))
            : SongLibrary.Find(_library, rec.Artist, rec.Title, rec.DurationSec);
    }

    private void UninstallOffer(Offer o)
    {
        if (CatalogIdFor(o) is { } cid)
        {
            if (_catalog.Installed.TryGetValue(cid, out var song))
            {
                if (LibraryEntryFor(song) is { } chart)
                {
                    ChartLibrary.Delete(chart.Path);
                }

                _catalog.Uninstall(cid);
            }
        }
        else if (_installs.Get(DiscoverInstaller.InstallIdOf(o)) is { } rec)
        {
            if (rec.Kind == "chart")
            {
                ChartLibrary.Delete(rec.Path);
            }
            else if (IsUnder(rec.Path, PackagesDir))
            {
                TryDeleteDir(rec.Path);
                StartImportScan(manual: false);
            }

            _installs.Remove(rec.InstallId);
        }

        _libraryDirty = true;
        _matchCache.Clear();
    }

    private static bool IsUnder(string path, string dir) =>
        System.IO.Path.GetFullPath(path).StartsWith(System.IO.Path.GetFullPath(dir) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static void TryDeleteDir(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[discover] couldn't delete {dir}: {ex.Message}");
        }
    }

    // --- Charts for what's playing -------------------------------------------------------

    private sealed record MatchEntry(double At, IReadOnlyList<Offer> Offers);

    private readonly Dictionary<string, MatchEntry> _matchCache = new();
    private Task<IReadOnlyList<Offer>>? _matchTask;
    private string _matchTaskKey = "";

    private const double MatchDebounceSec = 1.5;
    private const double MatchFreshSec = 30 * 60;

    /// <summary>
    /// Only on the main menu, for a settled song that isn't in the setlist, once per track key (every 30
    /// minutes at most), one query at a time. The answer lands in the cache; nothing waits for it.
    /// </summary>
    private void TickMatch(MediaSnapshot snap)
    {
        if (_matchTask is { IsCompleted: true } done)
        {
            _matchCache[_matchTaskKey] = new MatchEntry(Now, done.IsCompletedSuccessfully ? done.Result : Array.Empty<Offer>());
            if (_matchCache.Count > 200)
            {
                _matchCache.Remove(_matchCache.MinBy(kv => kv.Value.At).Key);
            }

            _matchTask = null;
        }

        if (_phase != Phase.Menu || _matchTask != null || !snap.HasTrack || PlayingLocal || FindSong(snap) != null
            || Now - _candidateSince < Math.Max(TrackSettleSec, MatchDebounceSec))
        {
            return;
        }

        var key = snap.TrackKey;
        if (_matchCache.TryGetValue(key, out var cached) && Now - cached.At < MatchFreshSec)
        {
            return;
        }

        _matchTaskKey = key;
        _matchTask = _hub.MatchAsync(snap.Artist, snap.Title, snap.DurationSec, snap.Album, CancellationToken.None);
    }

    /// <summary>Charts on Discover for the song playing now, if the sources have answered; empty otherwise.</summary>
    private IReadOnlyList<Offer> MatchesFor(MediaSnapshot snap) =>
        snap.HasTrack && _matchCache.TryGetValue(snap.TrackKey, out var m) ? m.Offers : Array.Empty<Offer>();

    /// <summary>GET CHART on the main menu: one match installs right away; several open a short pick list.</summary>
    private void GetChartForPlaying(MediaSnapshot snap)
    {
        var offers = MatchesFor(snap);
        if (offers.Count == 0)
        {
            return;
        }

        if (offers.Count == 1)
        {
            InstallOffer(offers[0], snap);
            return;
        }

        EnterMarket();
        _marketMatch = (snap, offers);
        _marketTabId = TabMatch;
    }
}
