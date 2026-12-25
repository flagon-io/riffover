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

        // The player's songs folders, plus the folder Explore installs song folders and packages into.
        var roots = _settings.SongFolders.Append(PackagesDir).Append(ChartLibrary.SharedDir).ToList();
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

        // A songs folder that's gone (moved, renamed, an unplugged drive) is said on every scan, not only a manual one:
        // its songs stay listed until it's back, and they can't play meanwhile.
        if (_importManual || result.MissingRoots.Count > 0)
        {
            Toast(ImportSummary(result),
                result.MissingRoots.Count > 0 ? $"Couldn't find {Short(result.MissingRoots[0], 60)}. Moved it? Add the new folder in Settings, SONGS FOLDER."
                : result.Found > 0 ? "They're in your setlist. Play the same song in your music app to play along."
                : "No song folders with notes.chart or notes.mid (or .sng files) were found there.");
        }
    }

    private static string ImportSummary(ImportScanResult r) =>
        $"{r.Found} chart{(r.Found == 1 ? "" : "s")} found" + (r.Skipped > 0 ? $", {r.Skipped} skipped" : "");

    /// <summary>
    /// What Enter does on SONGS FOLDER once a folder is set, switched with ◀ ▶: 0 rescans, 1 adds a folder, and 2 on
    /// removes one folder each (folder n - 2), so a single folder can go without losing the others.
    /// </summary>
    private int _songsStep;

    /// <summary>
    /// The settings menu with one SONGS FOLDER entry added before BIND GUITAR. With no folder, Enter picks one. With
    /// folders, it shows the last scan and Enter rescans; ◀ ▶ switch to adding another folder or removing one of them
    /// (one row, so the settings list still fits).
    /// </summary>
    private List<MenuEntry> WithImportEntries(List<MenuEntry> entries)
    {
        var folders = _settings.SongFolders;
        if (folders.Count == 0 || _menuSel.GetValueOrDefault(Phase.Settings) != "songs")
        {
            _songsStep = 0;
        }

        _songsStep = Math.Clamp(_songsStep, 0, folders.Count + 1);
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
            var removing = _songsStep >= 2 ? folders[_songsStep - 2] : null;
            var (value, hint) = _songsStep switch
            {
                1 => ("ADD A FOLDER…", $"{where}. Enter picks another folder to import from; Riffover scans every one."),
                _ when removing != null => ($"REMOVE {_songsStep - 1} OF {folders.Count}",
                    $"{Short(removing, 70)}. Enter stops importing from it (it asks first): its charts leave your setlist. Nothing in the folder is touched, and your scores stay."),
                _ when _importTask == null && _importLast is { MissingRoots.Count: > 0 } gone => ($"{gone.MissingRoots.Count} FOLDER{(gone.MissingRoots.Count == 1 ? "" : "S")} MISSING",
                    $"Couldn't find {Short(gone.MissingRoots[0], 60)}: its songs stay listed until it's back, but can't play. Moved it? ◀ ▶ to add the new folder, then remove the old one."),
                _ => (_importTask != null ? "SCANNING…" : _importLast is { } r ? $"{r.Found} FOUND" + (r.Skipped > 0 ? $" · {r.Skipped} SKIPPED" : "") : "RESCAN",
                    $"{where}. Enter rescans for new or changed charts (only charts are read, never the audio). ◀ ▶ to add a folder or remove one."),
            };
            entry = new("songs", new MenuItem("SONGS FOLDER", value, hint, Adjustable: true),
                () =>
                {
                    if (_songsStep == 1)
                    {
                        OpenSongsFolderDialog();
                    }
                    else if (removing != null)
                    {
                        var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(removing));
                        AskFirst(new Game.ConfirmQuestion($"STOP IMPORTING FROM {Game.ConfirmQuestion.Quote(name)}?",
                                $"Its charts leave your setlist. Nothing in {Short(removing, 60)} is touched, and your scores stay.",
                                "REMOVE", "Add the folder again any time to bring its charts back.", "Songs folder"),
                            () => RemoveSongFolder(removing));
                    }
                    else
                    {
                        StartImportScan(manual: true);
                    }
                },
                d => _songsStep = (_songsStep + d + folders.Count + 2) % (folders.Count + 2));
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

    private void RemoveSongFolder(string folder)
    {
        _settings.SongFolders.Remove(folder);
        _settings.Save();
        _songsStep = 0;
        _importLast = null;
        StartImportScan(manual: false);
        Toast($"Stopped importing from {Short(System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(folder)), 40)}",
            "Its charts leave your setlist. Your files weren't touched.");
    }

    /// <summary>Forgetting an imported song: its chart comes back on the next scan, so explain instead. True if handled.</summary>
    private bool ForgetImported(SongEntry song)
    {
        if (!song.Imported)
        {
            return false;
        }

        _crowd.MenuBack();
        Toast($"“{Short(song.Title)}” is from your songs folder", "Delete it from that folder, then rescan in Settings → SONGS & MUSIC → SONGS FOLDER.");
        return true;
    }
}
