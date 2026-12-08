using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Riffover.Charts.Import;

namespace Riffover.Charts;

/// <summary>How a version of a song's chart was made.</summary>
public static class VersionHow
{
    public const string AutoChart = "auto";
    public const string HandMade = "hand-made";
    public const string Take = "take";
    public const string Edit = "edit";

    /// <summary>The host's chart, taken in an online room (its charter is the host's name).</summary>
    public const string Room = "room";

    public static string Label(string how) => how switch
    {
        AutoChart => "AUTO CHART",
        HandMade => "HAND-MADE",
        Take => "RECORDED TAKE",
        Edit => "EDIT",
        Room => "FROM A ROOM",
        _ => how.ToUpperInvariant(),
    };
}

/// <summary>One kept version of a song's chart.</summary>
/// <param name="Number">1, 2, 3… in the order they were made; never reused after a delete.</param>
/// <param name="How">A <see cref="VersionHow"/> value.</param>
/// <param name="Charter">The charter's version for an auto chart ("3.2"), else "".</param>
/// <param name="Sha256">Of the version's chart files, to tell which version the song is using.</param>
/// <param name="Bytes">What the version takes on disk.</param>
public sealed record ChartVersion(int Number, string How, DateTime CreatedAt, string Charter, string Sha256, long Bytes, string Dir);

/// <summary>
/// Every version of one of the library's own songs: its auto charts (and, later, recorded takes and edits), so charting
/// again never loses the chart you had. The song folder itself always holds the version in use, so everything that reads
/// songs works unchanged; kept versions are copies of its chart files (song.ini and notes.mid or notes.chart) in
/// versions/&lt;number&gt;/ with a version.json. Which version is in use is worked out by comparing chart files, never
/// stored, so it can't go stale (e.g. when EXPLORE switches a downloaded song's chart). No Godot here: unit tested.
/// </summary>
public static class ChartVersions
{
    public const string Folder = "versions";
    private const string MetaFile = "version.json";

    /// <summary>The files a version is made of. Audio and artwork stay with the song, shared by every version.</summary>
    public static readonly string[] ChartFiles = { ChartImporter.IniFile, ChartImporter.MidiFile, ChartImporter.ChartFile };

    /// <summary>The note files: what identifies a version (song.ini can be rewritten without changing the chart).</summary>
    private static readonly string[] NoteFiles = { ChartImporter.MidiFile, ChartImporter.ChartFile };

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed class Meta
    {
        public int Number { get; set; }
        public string How { get; set; } = VersionHow.AutoChart;
        public DateTime CreatedAt { get; set; }
        public string Charter { get; set; } = "";
        public string Sha256 { get; set; } = "";
    }

    /// <summary>Every kept version, newest first. Unreadable ones are skipped.</summary>
    public static IReadOnlyList<ChartVersion> List(string songDir)
    {
        var root = Path.Combine(songDir, Folder);
        if (!Directory.Exists(root))
        {
            return Array.Empty<ChartVersion>();
        }

        var list = new List<ChartVersion>();
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            try
            {
                var meta = JsonSerializer.Deserialize<Meta>(File.ReadAllText(Path.Combine(dir, MetaFile)), Json);
                if (meta == null || meta.Number <= 0)
                {
                    continue;
                }

                var bytes = Directory.EnumerateFiles(dir).Sum(f => new FileInfo(f).Length);
                list.Add(new ChartVersion(meta.Number, meta.How, meta.CreatedAt, meta.Charter, meta.Sha256, bytes, dir));
            }
            catch (Exception)
            {
                // A half-written or foreign folder: not a version.
            }
        }

        return list.OrderByDescending(v => v.Number).ToList();
    }

    /// <summary>The fingerprint of the chart the song folder holds now, or "" when it has none.</summary>
    public static string CurrentHash(string songDir) => Hash(songDir);

    /// <summary>The kept version the song is using, or null when its chart isn't kept as a version (yet).</summary>
    public static ChartVersion? InUse(string songDir)
    {
        var hash = Hash(songDir);
        return hash.Length == 0 ? null : List(songDir).FirstOrDefault(v => v.Sha256 == hash);
    }

    /// <summary>The number of the version in use, or null (no versions, or the chart in use isn't one of them).</summary>
    public static int? InUseNumber(string songDir) => InUse(songDir)?.Number;

    /// <summary>
    /// Keeps the chart the song folder holds now as a version, unless it already is one. Returns that version, or null
    /// when the folder has no chart.
    /// </summary>
    public static ChartVersion? SaveCurrent(string songDir, string how, string charter = "", DateTime? createdAt = null)
    {
        var hash = Hash(songDir);
        if (hash.Length == 0)
        {
            return null;
        }

        var versions = List(songDir);
        if (versions.FirstOrDefault(v => v.Sha256 == hash) is { } kept)
        {
            return kept;
        }

        var number = versions.Count == 0 ? 1 : versions.Max(v => v.Number) + 1;
        var dir = Path.Combine(songDir, Folder, number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var temp = dir + ".partial";
        if (Directory.Exists(temp))
        {
            Directory.Delete(temp, recursive: true);
        }

        Directory.CreateDirectory(temp);
        foreach (var name in ChartFiles)
        {
            var from = Path.Combine(songDir, name);
            if (File.Exists(from))
            {
                File.Copy(from, Path.Combine(temp, name));
            }
        }

        var meta = new Meta { Number = number, How = how, CreatedAt = createdAt ?? DateTime.UtcNow, Charter = charter, Sha256 = hash };
        File.WriteAllText(Path.Combine(temp, MetaFile), JsonSerializer.Serialize(meta, Json));
        Directory.Move(temp, dir); // appears whole or not at all
        return List(songDir).First(v => v.Number == number);
    }

    /// <summary>Makes a kept version the one the song uses: its chart files replace the song folder's.</summary>
    public static bool Use(string songDir, int number, out string error)
    {
        var version = List(songDir).FirstOrDefault(v => v.Number == number);
        if (version == null)
        {
            error = $"Version {number} isn't there any more.";
            return false;
        }

        foreach (var name in ChartFiles)
        {
            var from = Path.Combine(version.Dir, name);
            var to = Path.Combine(songDir, name);
            if (File.Exists(from))
            {
                File.Copy(from, to, overwrite: true);
            }
            else if (File.Exists(to) && name != ChartImporter.IniFile)
            {
                File.Delete(to); // e.g. this version is a notes.chart and the current one a notes.mid
            }
        }

        error = "";
        return true;
    }

    /// <summary>Deletes a kept version, never the one in use.</summary>
    public static bool Delete(string songDir, int number, out string error)
    {
        var versions = List(songDir);
        var version = versions.FirstOrDefault(v => v.Number == number);
        if (version == null)
        {
            error = $"Version {number} isn't there any more.";
            return false;
        }

        if (version.Sha256 == Hash(songDir))
        {
            error = "It's the version you're using. Use another one first.";
            return false;
        }

        Directory.Delete(version.Dir, recursive: true);
        error = "";
        return true;
    }

    /// <summary>What every kept version of the song takes on disk.</summary>
    public static long Bytes(string songDir) => List(songDir).Sum(v => v.Bytes);

    /// <summary>"12 KB", "1.4 MB".</summary>
    public static string FormatBytes(long bytes) =>
        bytes < 1024 ? $"{bytes} B"
        : bytes < 1024 * 1024 ? $"{Math.Max(1, (int)Math.Round(bytes / 1024.0))} KB"
        : $"{bytes / 1024.0 / 1024.0:0.0} MB";

    private static string Hash(string songDir)
    {
        using var sha = SHA256.Create();
        var any = false;
        foreach (var name in NoteFiles)
        {
            var path = Path.Combine(songDir, name);
            if (!File.Exists(path))
            {
                continue;
            }

            any = true;
            var nameBytes = System.Text.Encoding.UTF8.GetBytes(name + "\n");
            sha.TransformBlock(nameBytes, 0, nameBytes.Length, null, 0);
            var data = File.ReadAllBytes(path);
            sha.TransformBlock(data, 0, data.Length, null, 0);
        }

        if (!any)
        {
            return "";
        }

        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }
}
