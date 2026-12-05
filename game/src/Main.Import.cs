using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;
using Riffover.Charts.Import;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Imported charts: community song folders (song.ini + notes.chart / notes.mid) and .sng files
/// from the player's songs folders, played against the same song in their music app. The
/// scanner (<see cref="ImportScanner"/>) runs off the main thread at startup and on Rescan, and
/// converts only what changed; converted charts land in user://imported and show on the setlist
/// like any other (<see cref="SongLibrary.Scan"/>). Audio in those folders is never read.
/// Settings has one entry, SONGS FOLDER: pick a folder, then rescan, add another or remove them.
/// See docs/importing-charts.md.
/// </summary>
public partial class Main
{
    private Task<ImportScanResult>? _importTask;
    private bool _importManual;
    private bool _importAgain; // settings changed mid-scan: scan again when it ends
    private ImportScanResult? _importLast;
    private FileDialog? _importDialog;

    private void InitImport() => StartImportScan(manual: false);

    /// <summary>Scan the songs folders in the background (no-op while a scan is running).</summary>
    private void StartImportScan(bool manual)
    {
        if (_importTask != null)
        {
            _importManual |= manual;
            _importAgain = true;
            return;
        }

        // The player's songs folders, plus the folder Discover installs song folders and packages into.
        var roots = _settings.SongFolders.Append(PackagesDir).ToList();
        var dir = ChartLibrary.ImportedDir;
        _importManual = manual;
        // With no folders set this still runs, once, to drop charts from a folder that was removed.
        _importTask = Task.Run(() => ImportScanner.Scan(roots, dir));
    }

    /// <summary>Per frame: a finished scan refreshes the setlist, and reports if it was asked for.</summary>
    private void TickImport()
    {
        if (_importTask is not { IsCompleted: true } task)
        {
            return;
        }

        _importTask = null;
        if (_importAgain)
        {
            // What it scanned is out of date; the next scan reports instead.
            _importAgain = false;
            var manual = _importManual;
            _importManual = false;
            StartImportScan(manual);
            return;
        }

        if (task.IsFaulted)
        {
            var error = task.Exception?.GetBaseException().Message ?? "unknown error";
            GD.PrintErr($"[import] scan failed: {error}");
            if (_importManual)
            {
                Toast("Couldn't scan your songs folder", error);
            }

            return;
        }

        var result = task.Result;
        _importLast = result;
        GD.Print($"[import] {result.Found} charts, {result.Skipped} skipped, {result.Converted} converted, {result.Removed} removed");
        foreach (var (source, reason) in result.Problems.Take(50))
        {
            GD.Print($"[import] skipped {source}: {reason}");
        }

        if (result.Changed)
        {
            _libraryDirty = true;
        }

        if (_importManual)
        {
            Toast(ImportSummary(result),
                result.MissingRoots.Count > 0 ? $"Couldn't find {Short(result.MissingRoots[0], 60)}. Is the drive connected?"
                : result.Found > 0 ? "They're in your setlist. Play the same song in your music app to play along."
                : "No song folders with notes.chart or notes.mid (or .sng files) were found there.");
        }
    }

    private static string ImportSummary(ImportScanResult r) =>
        $"{r.Found} chart{(r.Found == 1 ? "" : "s")} found" + (r.Skipped > 0 ? $", {r.Skipped} skipped" : "");

    /// <summary>What Enter does on SONGS FOLDER once a folder is set; ◀ ▶ switch it.</summary>
    private enum SongsAction
    {
        Rescan,
        Add,
        Remove,
    }

    private SongsAction _songsAction;

    /// <summary>
    /// The settings menu with one SONGS FOLDER entry added before BIND GUITAR. With no folder,
    /// Enter picks one. With folders, it shows the last scan, Enter rescans, and ◀ ▶ switch to
    /// adding another folder or removing them (one row, so the settings list still fits).
    /// </summary>
    private List<MenuEntry> WithImportEntries(List<MenuEntry> entries)
    {
        var folders = _settings.SongFolders;
        if (folders.Count == 0 || _menuSel.GetValueOrDefault(Phase.Settings) != "songs")
        {
            _songsAction = SongsAction.Rescan;
        }

        MenuEntry entry;
        if (folders.Count == 0)
        {
            entry = new("songs", new MenuItem("SONGS FOLDER", "CHOOSE…",
                    "Have community charts (song folders with song.ini and notes.chart or notes.mid, or .sng files)? Pick the folder they're in, then play along with your music app."),
                OpenSongsFolderDialog);
        }
        else
        {
            var where = folders.Count == 1 ? Short(folders[0], 60) : $"{folders.Count} folders";
            var (value, hint) = _songsAction switch
            {
                SongsAction.Add => ("ADD A FOLDER…", $"{where}. Enter picks another folder to import from."),
                SongsAction.Remove => ("REMOVE FOLDERS", "Enter takes imported charts off your setlist. Nothing in the folders is touched, and your scores stay."),
                _ => (_importTask != null ? "SCANNING…" : _importLast is { } r ? $"{r.Found} FOUND" + (r.Skipped > 0 ? $" · {r.Skipped} SKIPPED" : "") : "RESCAN",
                    $"{where}. Enter rescans for new or changed charts (only charts are read, never the audio). ◀ ▶ to add or remove folders."),
            };
            entry = new("songs", new MenuItem("SONGS FOLDER", value, hint, Adjustable: true),
                () =>
                {
                    switch (_songsAction)
                    {
                        case SongsAction.Add:
                            OpenSongsFolderDialog();
                            break;
                        case SongsAction.Remove:
                            ClearSongFolders();
                            break;
                        default:
                            StartImportScan(manual: true);
                            break;
                    }
                },
                d => _songsAction = (SongsAction)(((int)_songsAction + d + 3) % 3));
        }

        var at = entries.FindIndex(e => e.Id == "bind");
        entries.Insert(at >= 0 ? at : Math.Max(0, entries.Count - 1), entry);
        return entries;
    }

    private void OpenSongsFolderDialog()
    {
        if (_importDialog != null)
        {
            return;
        }

        var dialog = new FileDialog
        {
            Name = "SongsFolderDialog",
            Title = "Choose your songs folder",
            FileMode = FileDialog.FileModeEnum.OpenDir,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
        };
        if (_settings.SongFolders.LastOrDefault() is { } last && Directory.Exists(last))
        {
            dialog.CurrentDir = last;
        }

        dialog.DirSelected += dir =>
        {
            CloseSongsFolderDialog();
            AddSongFolder(dir);
        };
        dialog.Canceled += CloseSongsFolderDialog;
        AddChild(dialog);
        _importDialog = dialog;
        dialog.PopupCentered(new Vector2I(900, 600));
    }

    private void CloseSongsFolderDialog()
    {
        _importDialog?.QueueFree();
        _importDialog = null;
    }

    private void AddSongFolder(string dir)
    {
        var full = System.IO.Path.GetFullPath(dir);
        if (!_settings.SongFolders.Any(f => string.Equals(System.IO.Path.GetFullPath(f), full, StringComparison.OrdinalIgnoreCase)))
        {
            _settings.SongFolders.Add(full);
            _settings.Save();
        }

        GD.Print($"[import] songs folder: {full}");
        StartImportScan(manual: true);
    }

    private void ClearSongFolders()
    {
        _songsAction = SongsAction.Rescan;
        _settings.SongFolders.Clear();
        _settings.Save();
        _importLast = null;
        StartImportScan(manual: false);
        Toast("Songs folders removed", "Imported charts leave your setlist. Your files weren't touched.");
    }

    /// <summary>Forgetting an imported song: its chart comes back on the next scan, so explain instead. True if handled.</summary>
    private bool ForgetImported(SongEntry song)
    {
        if (!song.Imported)
        {
            return false;
        }

        _crowd.MenuBack();
        Toast($"“{Short(song.Title)}” is from your songs folder", "Delete it from that folder, then rescan in Settings → Songs folder.");
        return true;
    }
}
