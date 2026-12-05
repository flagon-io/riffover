using System;
using System.IO;
using Godot;
using Riffover.Charts;
using Riffover.Charts.Export;

namespace Riffover;

/// <summary>
/// EXPORT CHART (F6 on the setlist): writes a learned song's chart as a community song folder
/// (song.ini + notes.chart, see <see cref="ChartExporter"/>) in a folder the player picks, so it
/// plays in other games and opens in charting tools. Only the chart: never audio, which is the
/// player's own. Imported and downloaded songs aren't exported: imported charts are already in
/// that format (and someone else's), and downloaded ones come with their song.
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

        var chart = ChartLibrary.TryLoad(song.Path, out var error);
        if (chart == null)
        {
            _crowd.MenuBack();
            Toast($"Couldn't read “{Short(song.Title)}”", error ?? "");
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
            ExportTo(chart, song.Title, dir);
        };
        dialog.Canceled += CloseExportDialog;
        AddChild(dialog);
        _exportDialog = dialog;
        dialog.PopupCentered(new Vector2I(900, 600));
    }

    private void ExportTo(Chart chart, string title, string dir)
    {
        try
        {
            var path = ChartExporter.Export(chart, dir, ExportFormat.Chart);
            _settings.ExportFolder = dir;
            _settings.Save();
            GD.Print($"[export] {title} → {path}");
            Toast($"Exported “{Short(title)}”", $"{path}: song.ini and notes.chart, no audio. Put the song's own audio next to it to play it in other games.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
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
