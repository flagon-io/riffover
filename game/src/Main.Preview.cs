using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Audio;
using Riffover.Bridge;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Charts.Import;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// What the menus sound like (<see cref="SongPreview"/> plays it, at MENU VOLUME):
/// - the setlist and part select play a bit of the song they're on (SONG PREVIEWS);
/// - the results play the song just played;
/// - the other menus play the player's own songs, shuffled (MENU MUSIC, <see cref="MenuMusic"/>).
/// Only songs with their own audio, imported or downloaded; one that plays in a music app can't be heard without taking that
/// app over. Quiet while any song plays, in the music app or here, while Riffover isn't the window in front, in STUDIO
/// (which listens to the music app), while calibrating, and in a room, where people talk.
/// </summary>
public partial class Main
{
    private SongPreview _preview = null!;
    private readonly MenuMusic _menuMusic = new();
    private IReadOnlyList<SongEntry>? _musicFrom;
    private Dictionary<string, SongEntry> _musicSongs = new();

    /// <summary>Let the applause have its moment before the song comes back on the results.</summary>
    private const double ResultsRestSec = 3.5;

    private void TickPreview()
    {
        _preview.VolumeDb = MenuMusic.Db(_settings.MenuVolume);
        if (!_hasFocus || _shot != null || _switch.System.Current.State == PlaybackState.Playing || _bridge.Current.State == PlaybackState.Playing)
        {
            _preview.Want(null);
            return;
        }

        switch (_phase)
        {
            case Phase.Setlist when _library.Count > 0:
                Hear(_settings.SongPreviews && _room == null && _setIndex < _filtered.Count ? _filtered[_setIndex] : null);
                break;
            case Phase.Part:
                Hear(_settings.SongPreviews && _room == null ? _partSong : null);
                break;
            case Phase.Results:
                Hear(_settings.MenuMusic && _room == null ? _library.FirstOrDefault(s => s.TrackKey == _songKey) : null, restSec: ResultsRestSec);
                break;
            case Phase.Menu or Phase.Room or Phase.Tour or Phase.Explore or Phase.Settings when _settings.MenuMusic && _room == null:
                TickMenuMusic();
                break;
            default:
                _preview.Want(null);
                break;
        }
    }

    private void TickMenuMusic()
    {
        if (!ReferenceEquals(_musicFrom, _library))
        {
            _musicFrom = _library;
            _musicSongs = _library.Where(s => s.Imported || CatalogSongFor(s.TrackKey) != null).GroupBy(s => s.TrackKey).ToDictionary(g => g.Key, g => g.First());
        }

        if (_menuMusic.Now is { } on && _preview.Over is { } over && _musicSongs.TryGetValue(on, out var ended) && over.Key == PreviewKey(ended))
        {
            _menuMusic.Ended(over.Played);
            _preview.Want(null); // so the same song can come round again when it is the only one
        }

        Hear(_menuMusic.Pick(_musicSongs.Keys) is { } key ? _musicSongs[key] : null, MenuMusic.Seconds, rounds: 1);
    }

    private string? PreviewKey(SongEntry song) =>
        song.Imported ? song.Provenance?.ImportedFrom : CatalogSongFor(song.TrackKey) is { } free ? "free:" + free.Id : null;

    private void Hear(SongEntry? song, double seconds = PreviewPlan.Seconds, int rounds = 3, double restSec = 0.45)
    {
        if (song == null || PreviewKey(song) is not { } key)
        {
            _preview.Want(null);
            return;
        }

        if (key == _preview.Wanted)
        {
            return;
        }

        if (song.Imported)
        {
            // Finding the files reads the folder, so that waits for the preview's own thread too.
            _preview.Want(key, () => PreviewPlan.For(key, SongAudio.Locate(key)), song.DurationSec, seconds, rounds, restSec);
            return;
        }

        var free = CatalogSongFor(song.TrackKey)!;
        var stems = new List<StemSource>();
        foreach (var (stem, file) in new[] { ("song", CatalogSong.SongFile), ("guitar", CatalogSong.GuitarFile) })
        {
            if (_catalog.FileOf(free, file) is { Length: > 0 } path)
            {
                stems.Add(new StemSource(stem, System.IO.Path.GetFileName(path), System.IO.Path.GetDirectoryName(path)!));
            }
        }

        _preview.Want(key, () => stems.Count > 0 ? new PreviewPlan(stems, null) : null, song.DurationSec, seconds, rounds, restSec);
    }

    /// <summary>"Title · Artist" of the song the menu is playing, for the main menu; "" when it's quiet.</summary>
    private string MenuMusicLine =>
        _preview.Hearing != null && _menuMusic.Now is { } on && _musicSongs.TryGetValue(on, out var s) && PreviewKey(s) == _preview.Hearing ? $"{Short(s.Title, 40)}  ·  {Short(s.Artist, 32)}" : "";

    private IEnumerable<MenuEntry> MenuSoundEntries()
    {
        void Previews()
        {
            _settings.SongPreviews = !_settings.SongPreviews;
            _settings.Save();
        }

        void Music()
        {
            _settings.MenuMusic = !_settings.MenuMusic;
            _settings.Save();
        }

        void Volume(int d)
        {
            _settings.MenuVolume = MenuMusic.StepVolume(_settings.MenuVolume, d);
            _settings.Save();
        }

        yield return new("menumusic", new MenuItem("MENU MUSIC", OnOff(_settings.MenuMusic),
            "Your own songs play in the menus, and the song you just played on its results. Only songs with their own audio, and never over your music app.", Adjustable: true), Music, _ => Music());
        yield return new("previews", new MenuItem("SONG PREVIEWS", OnOff(_settings.SongPreviews),
            "Rest on a song in the setlist to hear a bit of it. For songs that have their own audio, while your music app is quiet.", Adjustable: true), Previews, _ => Previews());
        yield return new("menuvolume", new MenuItem("MENU VOLUME", $"{_settings.MenuVolume}%",
            "How loud menu music and song previews are. Songs you play aren't changed.", Adjustable: true), Adjust: Volume);
    }
}
