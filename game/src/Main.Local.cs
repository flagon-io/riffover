using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Audio;
using Riffover.Bridge;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Game;

namespace Riffover;

/// <summary>
/// Downloaded songs: the free song catalog (<see cref="SongCatalog"/>), their charts in the
/// library, and playing them in the game's own player (<see cref="LocalAudioBridge"/>).
///
/// A downloaded song is a normal library song: on install its chart (chart.mid: hand-made, or
/// made ahead of time by Riffover's charter, as the catalog says) is converted and saved like a learned chart, keyed by its title, artist and length, so the setlist,
/// part select and scores all work unchanged. Starting one switches <see cref="SwitchableBridge"/>
/// to the in-game player with that song loaded, paused at 0:00; the usual intro (pause, rewind,
/// count in, play) then drives it like a music app. Back at the main menu, setlist or
/// marketplace, the bridge goes back to the music app.
///
/// "Learning" a downloaded song needs no playback either: its files are decoded and charted
/// directly, replacing the song's own chart. The marketplace can put that one back.
/// </summary>
public partial class Main
{
    /// <summary>What a downloaded song's chart source says it played in.</summary>
    private const string CatalogAppName = "Riffover catalog";

    private SongCatalog _catalog = null!;
    private SwitchableBridge _switch = null!;
    private CatalogSong? _localSong;

    private void InitCatalog(IMediaBridge system)
    {
        var local = new LocalAudioBridge { Name = "LocalPlayer" };
        AddChild(local);
        _switch = new SwitchableBridge(system, local);
        _catalog = new SongCatalog($"Riffover/{ThisBuild.Label}");
        _catalog.Refresh();
    }

    private bool PlayingLocal => _switch.UseLocal;

    /// <summary>The installed catalog song a library entry is, if any.</summary>
    private CatalogSong? CatalogSongFor(string trackKey) =>
        trackKey.Length == 0 ? null : _catalog.Installed.Values.FirstOrDefault(s => KeyOfCatalog(s) == trackKey);

    private static string KeyOfCatalog(CatalogSong s) => TrackKeys.Make(s.Artist, s.Title, s.DurationSec);

    /// <summary>The library entry for an installed song (null until its chart is registered).</summary>
    private SongEntry? LibraryEntryFor(CatalogSong s) => _library.FirstOrDefault(e => e.TrackKey == KeyOfCatalog(s) && !e.Imported);

    /// <summary>
    /// The library chart is the one the song was downloaded with (it carries the listing id),
    /// not one charted on this PC. Charts from before listing ids were kept count by origin.
    /// </summary>
    private static bool IsCatalogChart(SongEntry? entry, CatalogSong s) =>
        entry?.Provenance is { } p && (p.ListingId == s.Id || (p.ListingId == null && p.Origin == ChartOrigin.Authored));

    /// <summary>
    /// Hand the stage to the in-game player with this song loaded, paused at the top. Pauses the
    /// music app if it's playing, so the two don't play over each other.
    /// </summary>
    private bool ActivateLocal(CatalogSong song)
    {
        if (PlayingLocal && _localSong?.Id == song.Id)
        {
            return true;
        }

        DeactivateLocal();
        var system = _switch.System.Current;
        if (system.State == PlaybackState.Playing)
        {
            _ = _switch.System.PauseAsync();
        }

        var guitar = _catalog.FileOf(song, CatalogSong.GuitarFile);
        if (!_switch.Local.Load(song.Title, song.Artist, song.DurationSec, _catalog.FileOf(song, CatalogSong.SongFile), guitar.Length > 0 ? guitar : null))
        {
            Toast($"Couldn't play “{Short(song.Title)}”", _switch.Local.LastError ?? "");
            return false;
        }

        _switch.UseLocal = true;
        _localSong = song;

        // The song is right there: no need to wait for track info to settle like a music app's.
        _candidateKey = KeyOf(_bridge.Current);
        _candidateSince = Now - TrackSettleSec;
        GD.Print($"[local] playing {song.Id} in the game's own player");
        return true;
    }

    /// <summary>Back to following the music app.</summary>
    private void DeactivateLocal()
    {
        if (!PlayingLocal)
        {
            return;
        }

        _switch.Local.Unload();
        _switch.UseLocal = false;
        _localSong = null;
        _candidateKey = KeyOf(_bridge.Current);
        _candidateSince = Now;
        GD.Print("[local] back to the music app");
    }

    /// <summary>Guitar stem out on a miss, back on a hit.</summary>
    private void DuckOnJudgement(JudgementKind kind)
    {
        if (!PlayingLocal)
        {
            return;
        }

        if (kind is JudgementKind.Miss or JudgementKind.Overstrum)
        {
            _switch.Local.DuckGuitar(true);
        }
        else if (kind is JudgementKind.Perfect or JudgementKind.Good)
        {
            _switch.Local.DuckGuitar(false);
        }
    }

    // --- Charts ----------------------------------------------------------------

    /// <summary>
    /// Write an installed song's own chart into the library (overwriting any chart there when
    /// <paramref name="replace"/>). False with a reason if chart.mid can't be read.
    /// </summary>
    private bool RegisterAuthoredChart(CatalogSong song, bool replace, out string error)
    {
        error = "";
        var path = ChartLibrary.ChartPath(KeyOfCatalog(song));
        var existing = LibraryEntryFor(song)?.Path;
        if (!replace && (existing != null || File.Exists(path)))
        {
            return true;
        }

        try
        {
            var chart = MidiChart.Read(File.ReadAllBytes(_catalog.FileOf(song, CatalogSong.ChartFile)), song.Title, song.Artist, song.DurationSec);
            chart.Provenance = new Provenance
            {
                Origin = song.ChartIsGenerated ? ChartOrigin.Generated : ChartOrigin.Authored,
                Generator = song.ChartIsGenerated
                    ? new GeneratorInfo { Id = song.Chart!.Generator, Version = song.Chart.Version, Game = "catalog" }
                    : null,
                Author = song.ChartAuthor,
                Source = CatalogSource(song),
                CreatedAt = DateTime.UtcNow,
                ListingId = song.Id,
            };
            var target = existing ?? path;
            var temp = target + ".tmp";
            File.WriteAllText(temp, chart.ToJson());
            File.Move(temp, target, overwrite: true);
            _libraryDirty = true;
            return true;
        }
        catch (Exception ex)
        {
            error = $"Its chart couldn't be read ({ex.Message}).";
            GD.PrintErr($"[catalog] {song.Id}: {error}");
            return false;
        }
    }

    private SourceMedia CatalogSource(CatalogSong song) => new()
    {
        Title = song.Title,
        Artist = song.Artist,
        DurationSec = song.DurationSec,
        App = CatalogAppName,
        Url = _catalog.Index is { } index && song.Files.TryGetValue(CatalogSong.SongFile, out var f) ? index.UrlOf(f) : null,
    };

    /// <summary>Installed songs whose chart is missing (first launch after install, or forgotten) get their own chart back.</summary>
    private void EnsureCatalogCharts()
    {
        foreach (var song in _catalog.Installed.Values)
        {
            if (!File.Exists(ChartLibrary.ChartPath(KeyOfCatalog(song))) && LibraryEntryFor(song) == null)
            {
                RegisterAuthoredChart(song, replace: false, out _);
            }
        }
    }

    /// <summary>Per frame: finished downloads become library songs.</summary>
    private void TickCatalog()
    {
        while (_catalog.TryTakeDone(out var done))
        {
            if (!done.Ok)
            {
                Toast($"Couldn't download “{Short(done.Song.Title)}”", done.Message);
                continue;
            }

            if (!RegisterAuthoredChart(done.Song, replace: false, out var error))
            {
                Toast($"Downloaded “{Short(done.Song.Title)}”, but it can't be played", error);
                continue;
            }

            _catalog.MarkInstalled(done.Song);
            _libraryDirty = true;
            Toast($"Downloaded “{Short(done.Song.Title)}”", $"It's in your setlist with its {(done.Song.ChartIsGenerated ? "Riffover" : "hand-made")} chart. Pick it to play, no music app needed.");
        }
    }

    /// <summary>
    /// Chart a downloaded song with Riffover's own charter, straight from its files (no playback),
    /// replacing the chart it has. Scores stay.
    /// </summary>
    private void GenerateLocalChart(CatalogSong song)
    {
        DeactivateLocal();
        var files = new[] { _catalog.FileOf(song, CatalogSong.SongFile), _catalog.FileOf(song, CatalogSong.GuitarFile) }
            .Where(f => f.Length > 0 && File.Exists(f)).ToArray();
        var key = KeyOfCatalog(song);
        _songKey = key;
        _songSnap = new MediaSnapshot(LocalAudioBridge.LocalAppId, song.Title, song.Artist, "", PlaybackState.Paused, 0, song.DurationSec, DateTimeOffset.UtcNow, true);
        var request = new LearnRequest(
            Audio: new LearnClip(Array.Empty<float>(), 44100),
            ChartPath: LibraryEntryFor(song)?.Path ?? ChartLibrary.ChartPath(key),
            Title: song.Title,
            Artist: song.Artist,
            DurationSec: song.DurationSec,
            StartOffsetSec: 0,
            Source: CatalogSource(song),
            GameVersion: GameVersion,
            DebugName: _settings.KeepRecordings ? ChartLibrary.Slug(key) : null);
        _learnRequest = request;
        GD.Print($"[flow] generating a chart for {song.Id} from its files");
        _learnTask = Task.Run(async () =>
        {
            try
            {
                var clip = OggMix.Decode(files);
                return await LearnRunner.RunAsync(request with { Audio = clip });
            }
            catch (Exception ex)
            {
                return new LearnResult(false, $"The song's audio couldn't be decoded: {ex.Message}");
            }
        });
        _phase = Phase.Analyzing;
    }

    /// <summary>"“Feelings” composed and performed by Sectoid…": the credit line for the song on stage, if it's a downloaded one.</summary>
    private string CreditFor(string trackKey) => CatalogSongFor(trackKey) is { } s ? s.Credit : "";
}
