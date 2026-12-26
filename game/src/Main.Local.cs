using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Audio;
using Riffover.Bridge;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Charts.Import;
using Riffover.Game;

namespace Riffover;

/// <summary>
/// Downloaded songs: the free song catalog (<see cref="SongCatalog"/>), their charts in the
/// library, and playing them in the game's own player (<see cref="LocalAudioBridge"/>).
///
/// A downloaded song is a normal library song: on install its chart (chart.mid: hand-made, or
/// made ahead of time by Riffover's charter, as the catalog says) is saved as a song folder like a
/// learned chart, keyed by its title, artist and length, so the setlist, part select and scores
/// all work unchanged. Starting one switches <see cref="SwitchableBridge"/>
/// to the in-game player with that song loaded, paused at 0:00; the usual intro (pause, rewind,
/// count in, play) then drives it like a music app. Back at the main menu, setlist or
/// explore, the bridge goes back to the music app.
///
/// "Learning" a downloaded song needs no playback either: its files are decoded and charted
/// directly, replacing the song's own chart. EXPLORE can put that one back.
///
/// Imported community songs that came with their own audio stems (song.ogg, guitar.opus, drums_1.ogg…
/// in the song folder or the .sng) play the same way, from those files read in place
/// (<see cref="SongAudio"/>), unless Settings → Song audio says to follow the music app. Their
/// stems load in the background from part select on (Opus takes a few seconds to decode); if
/// they aren't ready at START, the cue screen says so and the song starts when they are. A miss
/// drops the stem of the part being played (<see cref="Chart.Stems"/>).
/// </summary>
public partial class Main
{
    /// <summary>What a downloaded song's chart source says it played in.</summary>
    private const string CatalogAppName = "Riffover catalog";

    private SongCatalog _catalog = null!;
    private SwitchableBridge _switch = null!;
    private CatalogSong? _localSong;

    /// <summary>The imported song (its song folder or .sng) playing from its own audio, if any.</summary>
    private string? _localImported;

    /// <summary>Stems being read for an imported song (one song at a time), from part select on.</summary>
    private (string Source, Task<(List<StemAudio> Stems, List<string> Problems)> Task)? _stemLoad;

    /// <summary>An imported song waiting on the cue screen for its stems to load.</summary>
    private SongEntry? _localWait;

    /// <summary>Stems found per imported source (folder or .sng), so the setlist can ask every frame.</summary>
    private readonly Dictionary<string, List<StemSource>> _stemsBySource = new(StringComparer.OrdinalIgnoreCase);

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
        _localImported = null;
        _candidateKey = KeyOf(_bridge.Current);
        _candidateSince = Now;
        GD.Print("[local] back to the music app");
    }

    /// <summary>The stem of the part being played drops out on a miss and comes back on a hit.</summary>
    private void DuckOnJudgement(JudgementKind kind, Part part)
    {
        if (!PlayingLocal || DuckStem(part) is not { } stem)
        {
            return;
        }

        if (kind is JudgementKind.Miss or JudgementKind.Overstrum)
        {
            _switch.Local.DuckStem(stem, true);
        }
        else if (kind is JudgementKind.Perfect or JudgementKind.Good)
        {
            _switch.Local.DuckStem(stem, false);
        }
    }

    /// <summary>
    /// Which stem a miss drops: a downloaded song's guitar stem while playing guitar; an imported
    /// song's stem for the part being played (its chart says which); otherwise none.
    /// </summary>
    private string? DuckStem(Part part)
    {
        if (_tutorial != null)
        {
            return Chart.Key(part.Instrument);
        }

        if (_localSong != null)
        {
            return part.Instrument == Instrument.Guitar ? "guitar" : null;
        }

        return _localImported != null ? _chart?.Stems?.GetValueOrDefault(Chart.Key(part.Instrument)) : null;
    }

    // --- Imported songs' own audio -----------------------------------------------

    /// <summary>
    /// The stems of an imported song that came with its own audio, or null when it has none, it
    /// isn't imported, or Settings says to follow the music app.
    /// </summary>
    private List<StemSource>? ImportedStemsFor(SongEntry song)
    {
        // Where the music app can't be followed yet, a song's own audio is the only way to hear it.
        if (!song.Imported || song.Provenance?.ImportedFrom is not { } source || !(_settings.PreferSongAudio || !HasMusicApp || IsSharedSong(source)))
        {
            return null;
        }

        if (!_stemsBySource.TryGetValue(source, out var stems))
        {
            _stemsBySource[source] = stems = SongAudio.Locate(source);
        }

        return stems.Count > 0 ? stems : null;
    }

    /// <summary>A song another PC sent in a room (in user://shared): it plays its own audio whatever Settings says.</summary>
    private static bool IsSharedSong(string source) =>
        System.IO.Path.GetFullPath(source).StartsWith(System.IO.Path.GetFullPath(ChartLibrary.SharedDir), StringComparison.OrdinalIgnoreCase);

    /// <summary>An imported song folder (or .sng) that has its own audio files, whatever Settings says: one a room can send.</summary>
    private bool HasOwnAudioFiles(SongEntry song)
    {
        if (!song.Imported || song.Provenance?.ImportedFrom is not { } source || MissingSource(source) != null)
        {
            return false;
        }

        if (!_stemsBySource.TryGetValue(source, out var stems))
        {
            _stemsBySource[source] = stems = SongAudio.Locate(source);
        }

        return stems.Count > 0;
    }

    /// <summary>
    /// Where an imported song was read from, when that folder (or .sng) no longer exists and the song would play its own
    /// audio; null otherwise. Its songs folder is missing, so the scan kept it listed (see ImportScanner).
    /// </summary>
    private static string? MissingSource(string? source) =>
        source != null && !System.IO.Directory.Exists(source) && !System.IO.File.Exists(source) ? source : null;

    private string? ImportedSourceMissing(SongEntry song) =>
        song.Imported && (_settings.PreferSongAudio || !HasMusicApp) ? MissingSource(song.Provenance?.ImportedFrom) : null;

    /// <summary>Start reading an imported song's stems in the background (once; only one song is kept).</summary>
    private void PrefetchStems(SongEntry song)
    {
        if (ImportedStemsFor(song) is not { } stems || song.Provenance?.ImportedFrom is not { } source)
        {
            return;
        }

        if (_stemLoad?.Source == source || (PlayingLocal && _localImported == source))
        {
            return;
        }

        GD.Print($"[local] reading {stems.Count} stem file(s) of {source}");
        _stemLoad = (source, Task.Run(() => SongAudio.LoadAll(stems)));
    }

    /// <summary>
    /// StartSong for an imported song with its own audio: play it now if its stems are loaded,
    /// or wait for them on the cue screen. False when it has no audio of its own (or it couldn't
    /// be played): follow the music app as usual.
    /// </summary>
    private bool StartImportedLocal(SongEntry song)
    {
        if (ImportedStemsFor(song) == null)
        {
            return false;
        }

        var source = song.Provenance!.ImportedFrom!;
        if (PlayingLocal && _localImported == source)
        {
            BeginIntro(_bridge.Current);
            return true;
        }

        PrefetchStems(song);
        if (_stemLoad is { Task.IsCompleted: false })
        {
            // Opus stems take a few seconds to decode: wait on the cue screen.
            _localWait = song;
            _cueSong = song;
            _cueRelearn = false;
            _phase = Phase.Cue;
            GD.Print($"[flow] waiting for {song.TrackKey}'s own audio");
            return true;
        }

        if (!ActivateImported(song))
        {
            return false;
        }

        BeginIntro(_bridge.Current);
        return true;
    }

    /// <summary>
    /// Hand the stage to the in-game player with an imported song's stems loaded (they must be
    /// done loading). Pauses the music app if it's playing, and says which audio plays.
    /// </summary>
    private bool ActivateImported(SongEntry song)
    {
        var source = song.Provenance!.ImportedFrom!;
        if (_stemLoad is not { } load || load.Source != source || !load.Task.IsCompleted)
        {
            return false;
        }

        _stemLoad = null; // the streams keep what they need; let the decoded copies go
        var (loaded, problems) = load.Task.IsCompletedSuccessfully ? load.Task.Result : (new List<StemAudio>(), new List<string> { load.Task.Exception?.GetBaseException().Message ?? "?" });
        foreach (var p in problems)
        {
            GD.PrintErr($"[local] {source}: {p}");
        }

        var streams = new List<(string, AudioStream)>();
        foreach (var stem in loaded)
        {
            try
            {
                if (LocalAudioBridge.StreamOf(stem) is { } stream)
                {
                    streams.Add((stem.Stem, stream));
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[local] {stem.Source.FileName}: {ex.Message}");
            }
        }

        DeactivateLocal();
        var system = _switch.System.Current;
        var appHadIt = system.HasTrack && system.State == PlaybackState.Playing && KeyOf(system) == song.TrackKey;
        if (streams.Count == 0 || !_switch.Local.Load(song.Title, song.Artist, song.DurationSec, streams))
        {
            Toast($"Couldn't play “{Short(song.Title)}” from its own audio", (problems.FirstOrDefault() ?? _switch.Local.LastError ?? "") + " Using your music app instead.");
            return false;
        }

        if (system.State == PlaybackState.Playing)
        {
            _ = _switch.System.PauseAsync();
        }

        _switch.UseLocal = true;
        _localSong = null;
        _localImported = source;
        _candidateKey = KeyOf(_bridge.Current);
        _candidateSince = Now - TrackSettleSec;
        GD.Print($"[local] playing imported {song.TrackKey} from its own audio ({streams.Count} stream(s))");
        Toast(appHadIt ? "Playing the song's own audio" : $"Playing “{Short(song.Title)}” from your songs folder",
            appHadIt
                ? "It's in your songs folder with its audio, so Riffover plays that instead of your music app. Settings → SONGS & MUSIC → SONG AUDIO to change."
                : "Its own audio, right here: your part drops out when you miss.");
        return true;
    }

    /// <summary>Per frame: read stems ahead from part select, and start a song that was waiting for them.</summary>
    private void TickLocalAudio()
    {
        if (_phase == Phase.Part && _partSong != null)
        {
            PrefetchStems(_partSong);
        }

        if (_localWait == null)
        {
            return;
        }

        if (_phase != Phase.Cue)
        {
            _localWait = null; // cancelled
            return;
        }

        if (_stemLoad is { Task.IsCompleted: false })
        {
            return;
        }

        var song = _localWait;
        _localWait = null;
        _cueSong = null;
        if (ActivateImported(song))
        {
            BeginIntro(_bridge.Current);
        }
        else
        {
            DeactivateLocal();
            BeginCue(song); // play it from the music app instead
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
        if (!replace && (existing != null || Directory.Exists(path)))
        {
            return true;
        }

        try
        {
            var chart = AuthoredChart.Read(_catalog.FileOf(song, CatalogSong.ChartFile), song.Title, song.Artist, song.DurationSec);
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
            ChartLibrary.Save(chart, existing ?? path);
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
            if (!Directory.Exists(ChartLibrary.ChartPath(KeyOfCatalog(song))) && LibraryEntryFor(song) == null)
            {
                RegisterAuthoredChart(song, replace: false, out _);
            }
        }
    }

    /// <summary>Per frame: finished downloads become library songs.</summary>
    private void TickCatalog()
    {
        TickLocalAudio();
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
    /// <summary>
    /// The credit under the song on the intro and results: a free song's license credit, else who made the chart, so a
    /// hand-made chart says so (and nothing suggests charting it again).
    /// </summary>
    private string CreditFor(string trackKey)
    {
        if (CatalogSongFor(trackKey) is { } free)
        {
            return free.Credit;
        }

        if (SongByKey(trackKey) is not { } song)
        {
            return "";
        }

        var (how, _) = HowMade(song.Provenance);
        return how switch
        {
            _ when AutoCharted(song) => "Auto charted by Riffover",
            VersionHow.Take => "Your recorded take",
            VersionHow.Edit => "Your edited chart",
            _ => song.Provenance?.Author is { Length: > 0 } a ? $"Chart by {a}" : "Hand-made chart",
        };
    }
}
