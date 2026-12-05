using System;
using System.IO;
using Godot;
using Riffover.Charts;
using Riffover.Charts.Export;
using Riffover.Charts.Import;

namespace Riffover;

/// <summary>
/// EXPORT CHART (F6 on the setlist): copies a learned song's song folder (song.ini + notes.mid,
/// the way Riffover keeps every chart, see <see cref="SongFolder"/>) into a folder the player
/// picks, such as another game's songs folder, as "Artist - Title". It saves finding the library
/// in the user data folder. Only the chart: never audio, which is the player's own. Imported and
/// downloaded songs aren't exported: imported ones are already in the player's songs folders (and
/// someone else's), and downloaded ones come with their song.
/// </summary>
public partial class Main
{
    private FileDialog? _exportDialog;

    private void ExportSelected()
    {
        if (_setIndex >= _filtered.Count || _exportDialog != null)
        {
            return;
        }

        var song = _filtered[_setIndex];
        _forgetArmed = "";
        if (song.Imported)
        {
            _crowd.MenuBack();
            Toast($"“{Short(song.Title)}” is from your songs folder", "It's already a community chart. Export works on songs you learned.");
            return;
        }

        if (CatalogSongFor(song.TrackKey) != null)
        {
            _crowd.MenuBack();
            Toast($"“{Short(song.Title)}” is a downloaded song", "Its chart comes with the song. Export works on songs you learned.");
            return;
        }

        _crowd.MenuConfirm();
        var dialog = new FileDialog
        {
            Name = "ExportDialog",
            Title = "Export the chart to…",
            FileMode = FileDialog.FileModeEnum.OpenDir,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
        };
        if (_settings.ExportFolder is { } last && Directory.Exists(last))
        {
            dialog.CurrentDir = last;
        }

        dialog.DirSelected += dir =>
        {
            CloseExportDialog();
            ExportTo(song, dir);
        };
        dialog.Canceled += CloseExportDialog;
        AddChild(dialog);
        _exportDialog = dialog;
        dialog.PopupCentered(new Vector2I(900, 600));
    }

    private void ExportTo(SongEntry song, string dir)
    {
        var title = song.Title;
        try
        {
            var target = System.IO.Path.Combine(dir, ChartExporter.SafeName(song.Artist.Length > 0 ? $"{song.Artist} - {song.Title}" : song.Title));
            if (string.Equals(System.IO.Path.GetFullPath(target), System.IO.Path.GetFullPath(song.Path), StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("that's the song's own folder");
            }

            Directory.CreateDirectory(target);
            foreach (var name in new[] { ChartImporter.IniFile, ChartImporter.MidiFile })
            {
                File.Copy(System.IO.Path.Combine(song.Path, name), System.IO.Path.Combine(target, name), overwrite: true);
            }

            _settings.ExportFolder = dir;
            _settings.Save();
            GD.Print($"[export] {title} → {target}");
            Toast($"Exported “{Short(title)}”", $"{target}: song.ini and notes.mid, no audio. Put the song's own audio next to it to play it in other games.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PrintErr($"[export] {title}: {ex.Message}");
            Toast($"Couldn't export “{Short(title)}”", ex.Message);
        }
    }

    private void CloseExportDialog()
    {
        _exportDialog?.QueueFree();
        _exportDialog = null;
    }
}
