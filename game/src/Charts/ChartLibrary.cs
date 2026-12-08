using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Godot;
using Riffover.Charts.Export;
using Riffover.Charts.Import;

namespace Riffover.Charts;

/// <summary>
/// The library's own songs (learned and downloaded), one community song folder each (song.ini +
/// notes.mid, see <see cref="SongFolder"/>) in the user data folder's charts folder (e.g.
/// %APPDATA%\Riffover\charts on Windows), named by track key
/// (see <see cref="TrackKeys"/>). Look songs up through <see cref="SongLibrary"/>, which tolerates
/// small differences between apps; these paths are where new songs are written. Songs in the
/// player's songs folders are read where they are (<see cref="ChartImporter"/>) and never copied.
/// </summary>
public static partial class ChartLibrary
{
    public static string ChartsDir => EnsureDir("user://charts");

    /// <summary>The import scanner's index of the player's songs folders (<see cref="Import.ImportScanner"/>).</summary>
    public static string ImportedDir => EnsureDir("user://imported");

    /// <summary>Songs sent from another PC in a room, each in its own folder: scanned like a songs folder, always played with their own audio.</summary>
    public static string SharedDir => EnsureDir("user://shared");

    /// <summary>Where a new song folder for <paramref name="trackKey"/> goes.</summary>
    public static string ChartPath(string trackKey) => System.IO.Path.Combine(ChartsDir, Slug(trackKey));

    /// <summary>Whether a path is one of the library's own song folders (not a song in the player's songs folders).</summary>
    public static bool IsOwn(string path)
    {
        var root = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(ChartsDir)) + System.IO.Path.DirectorySeparatorChar;
        return System.IO.Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Read a song: a song folder or a .sng file. Null with a reason if it can't be read.</summary>
    public static Chart? TryLoad(string path, out string? error)
    {
        error = null;
        try
        {
            Chart chart;
            if (Directory.Exists(path))
            {
                chart = ChartImporter.FromFolder(path);
            }
            else if (File.Exists(path) && path.EndsWith(".sng", StringComparison.OrdinalIgnoreCase))
            {
                chart = ChartImporter.FromSng(path);
            }
            else
            {
                error = "The song's files are missing.";
                return null;
            }

            if (IsOwn(path) && chart.Provenance != null)
            {
                chart.Provenance.ImportedFrom = null;
            }

            return chart;
        }
        catch (Exception ex)
        {
            error = $"Couldn't read the chart: {ex.Message}";
            return null;
        }
    }

    /// <summary>Save a chart as the song folder <paramref name="dir"/> (song.ini + notes.mid).</summary>
    public static void Save(Chart chart, string dir) => SongFolder.Write(chart, dir);

    /// <summary>Remove one of the library's own song folders. Songs in the player's songs folders are never deleted.</summary>
    public static void Delete(string path)
    {
        if (Directory.Exists(path) && IsOwn(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    /// <summary>Filesystem-safe name with a short hash so similar titles don't collide.</summary>
    public static string Slug(string trackKey)
    {
        var lower = trackKey.ToLowerInvariant();
        var safe = NonSlugChars().Replace(lower, "-").Trim('-');
        if (safe.Length > 60)
        {
            safe = safe[..60].TrimEnd('-');
        }

        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(trackKey)))[..8].ToLowerInvariant();
        return $"{safe}-{hash}";
    }

    private static string EnsureDir(string userPath)
    {
        var abs = ProjectSettings.GlobalizePath(userPath);
        Directory.CreateDirectory(abs);
        return abs;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlugChars();
}
