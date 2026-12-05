using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Godot;

namespace Riffover.Charts;

/// <summary>
/// Chart files, named by track key (see <see cref="TrackKeys"/>). Lives in Godot's user dir,
/// e.g. %APPDATA%\Godot\app_userdata\Riffover\charts on Windows. Look songs up through
/// <see cref="SongLibrary"/>, which tolerates small differences between apps; these paths are
/// where new charts are written.
/// </summary>
public static partial class ChartLibrary
{
    public static string ChartsDir => EnsureDir("user://charts");

    /// <summary>
    /// Charts converted from the player's songs folders (see <see cref="Import.ImportScanner"/>),
    /// with their index. Kept apart from <see cref="ChartsDir"/> so an import never overwrites a
    /// learned chart, and a rescan can rewrite or remove them freely.
    /// </summary>
    public static string ImportedDir => EnsureDir("user://imported");

    public static string ChartPath(string trackKey) => System.IO.Path.Combine(ChartsDir, Slug(trackKey) + ".json");

    public static Chart? TryLoad(string path, out string? error)
    {
        error = null;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            error = "Chart file is missing.";
            return null;
        }

        try
        {
            return Chart.Load(path);
        }
        catch (Exception ex)
        {
            error = $"Couldn't read chart: {ex.Message}";
            return null;
        }
    }

    public static void Delete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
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
