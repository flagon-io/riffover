using System;
using System.Collections.Generic;
using System.IO;

namespace Riffover.Game;

/// <summary>
/// The project used to be called Overdub. Renaming it moved Godot's user folder
/// (app_userdata/Overdub → app_userdata/Riffover) and the temp folder, so
/// this carries players' data over and cleans up after the old name.
/// </summary>
public static class FormerName
{
    public const string Name = "Overdub";

    /// <summary>What a fresh install's user folder is copied from: the player's data, nothing else.</summary>
    private static readonly string[] DataFiles = { "settings.json", "scores.json" };
    private const string ChartsDir = "charts";

    /// <summary>The old user folder, next to the new one (…/app_userdata/Overdub).</summary>
    public static string OldUserDir(string newUserDir)
    {
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(newUserDir)));
        return Path.Combine(parent ?? "", Name);
    }

    /// <summary>
    /// First launch after the rename: copy settings.json, scores.json and charts/ from the old
    /// user folder when the new one has none of them. The old folder is left as it is.
    /// Returns what was copied (empty when nothing needed to be).
    /// </summary>
    public static IReadOnlyList<string> MigrateUserData(string oldUserDir, string newUserDir)
    {
        var copied = new List<string>();
        if (!Directory.Exists(oldUserDir) || PathsEqual(oldUserDir, newUserDir) || HasPlayerData(newUserDir))
        {
            return copied;
        }

        Directory.CreateDirectory(newUserDir);
        foreach (var file in DataFiles)
        {
            var from = Path.Combine(oldUserDir, file);
            if (File.Exists(from))
            {
                File.Copy(from, Path.Combine(newUserDir, file));
                copied.Add(file);
            }
        }

        var oldCharts = Path.Combine(oldUserDir, ChartsDir);
        if (Directory.Exists(oldCharts))
        {
            var newCharts = Path.Combine(newUserDir, ChartsDir);
            Directory.CreateDirectory(newCharts);
            foreach (var chart in Directory.EnumerateFiles(oldCharts))
            {
                var to = Path.Combine(newCharts, Path.GetFileName(chart));
                File.Copy(chart, to);
                File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(chart)); // the setlist sorts by it
                copied.Add(Path.Combine(ChartsDir, Path.GetFileName(chart)));
            }
        }

        return copied;
    }

    /// <summary>True if the folder already holds any player data (Godot itself may have written logs or caches).</summary>
    public static bool HasPlayerData(string userDir)
    {
        if (!Directory.Exists(userDir))
        {
            return false;
        }

        foreach (var file in DataFiles)
        {
            if (File.Exists(Path.Combine(userDir, file)))
            {
                return true;
            }
        }

        var charts = Path.Combine(userDir, ChartsDir);
        return Directory.Exists(charts) && Directory.EnumerateFileSystemEntries(charts).GetEnumerator().MoveNext();
    }

    /// <summary>%TEMP%\Overdub, where older builds kept learn audio.</summary>
    public static string OldTempDir => Path.Combine(Path.GetTempPath(), Name);

    private static bool PathsEqual(string a, string b) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            StringComparison.OrdinalIgnoreCase);
}
