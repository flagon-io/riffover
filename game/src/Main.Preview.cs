using System.Collections.Generic;
using Riffover.Audio;
using Riffover.Bridge;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Charts.Import;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Song previews: resting on a song in the setlist plays a bit of it (<see cref="SongPreview"/>), and it carries on
/// through part select. Only songs with their own audio, imported or downloaded; one that plays in a music app can't be
/// heard without taking that app over. Quiet while the music app plays, while Riffover isn't the window in front, and
/// with Settings → SOUND → SONG PREVIEWS off.
/// </summary>
public partial class Main
{
    private SongPreview _preview = null!;

    private void TickPreview()
    {
        var song = !_settings.SongPreviews || !_hasFocus || _switch.System.Current.State == PlaybackState.Playing || PlayingLocal ? null
            : _phase == Phase.Setlist && _setIndex < _filtered.Count ? _filtered[_setIndex]
            : _phase == Phase.Part ? _partSong
            : null;
        if (song == null)
        {
            _preview.Want(null);
            return;
        }

        if (song.Imported)
        {
            // Finding the files reads the folder, so that waits for the preview's own thread too.
            var source = song.Provenance?.ImportedFrom;
            _preview.Want(source, source == null ? null : () => PreviewPlan.For(source, SongAudio.Locate(source)), song.DurationSec);
            return;
        }

        if (CatalogSongFor(song.TrackKey) is not { } free)
        {
            _preview.Want(null);
            return;
        }

        var stems = new List<StemSource>();
        foreach (var (stem, file) in new[] { ("song", CatalogSong.SongFile), ("guitar", CatalogSong.GuitarFile) })
        {
            if (_catalog.FileOf(free, file) is { Length: > 0 } path)
            {
                stems.Add(new StemSource(stem, System.IO.Path.GetFileName(path), System.IO.Path.GetDirectoryName(path)!));
            }
        }

        _preview.Want("free:" + free.Id, stems.Count > 0 ? () => new PreviewPlan(stems, null) : null, song.DurationSec);
    }

    private MenuEntry PreviewsEntry()
    {
        void Toggle()
        {
            _settings.SongPreviews = !_settings.SongPreviews;
            _settings.Save();
        }

        return new("previews", new MenuItem("SONG PREVIEWS", _settings.SongPreviews ? "ON" : "OFF",
            "Rest on a song in the setlist to hear a bit of it. For songs that have their own audio, while your music app is quiet.", Adjustable: true), Toggle, _ => Toggle());
    }
}
