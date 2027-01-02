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
/// - the results play the song just played (RESULTS MUSIC);
/// - every other menu is quiet: music there only belongs to a song the player is looking at.
/// Only songs with their own audio, imported or downloaded; one that plays in a music app can't be heard without taking that
/// app over. Quiet while any song plays, in the music app or here, while Riffover isn't the window in front, in STUDIO
/// (which listens to the music app), while calibrating, and in a room, where people talk.
/// </summary>
public partial class Main
{
    private SongPreview _preview = null!;

    /// <summary>Let the applause have its moment before the song comes back on the results.</summary>
    private const double ResultsRestSec = 3.5;

    private void TickPreview()
    {
        _preview.VolumeDb = MenuVolume.Db(_settings.MenuVolume);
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
            default:
                _preview.Want(null);
                break;
        }
    }

    private string? PreviewKey(SongEntry song) =>
        song.Imported ? song.Provenance?.ImportedFrom : CatalogSongFor(song.TrackKey) is { } free ? "free:" + free.Id : null;

    private void Hear(SongEntry? song, double restSec = 0.45)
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
            _preview.Want(key, () => PreviewPlan.For(key, SongAudio.Locate(key)), song.DurationSec, restSec);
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

        _preview.Want(key, () => stems.Count > 0 ? new PreviewPlan(stems, null) : null, song.DurationSec, restSec);
    }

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
            _settings.MenuVolume = MenuVolume.Step(_settings.MenuVolume, d);
            _settings.Save();
        }

        yield return new("menumusic", new MenuItem("RESULTS MUSIC", OnOff(_settings.MenuMusic),
            "The song you just played comes back on its results. Only songs with their own audio, and never over your music app.", Adjustable: true), Music, _ => Music());
        yield return new("previews", new MenuItem("SONG PREVIEWS", OnOff(_settings.SongPreviews),
            "Rest on a song in the setlist to hear a bit of it. For songs that have their own audio, while your music app is quiet.", Adjustable: true), Previews, _ => Previews());
        yield return new("menuvolume", new MenuItem("MENU VOLUME", $"{_settings.MenuVolume}%",
            "How loud song previews and the results' music are. Songs you play aren't changed.", Adjustable: true), Adjust: Volume);
    }
}
