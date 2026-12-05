using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Riffover.Charts.Import;

/// <summary>What one source (song folder or .sng) became, as remembered between scans.</summary>
public sealed class ImportRecord
{
    /// <summary>Sizes and modified times of the files the chart was converted from.</summary>
    public string Fingerprint { get; set; } = "";

    /// <summary>The converted chart's file name in the import folder; null when it was skipped.</summary>
    public string? ChartFile { get; set; }

    /// <summary>Why it was skipped.</summary>
    public string? Error { get; set; }

    /// <summary>
    /// When this version of the source was first imported (kept across re-conversions of an
    /// unchanged source). The chart file's modified time is set to it, which is how the library
    /// decides between an imported chart and a learned one (see <see cref="SongLibrary.Dedupe"/>).
    /// </summary>
    public DateTime ImportedAt { get; set; }
}

/// <summary>The import folder's index.json: every source seen, by full path.</summary>
public sealed class ImportIndex
{
    public int Converter { get; set; }
    public Dictionary<string, ImportRecord> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>A scan's outcome. <see cref="Found"/> charts are in the library; <see cref="Skipped"/> sources couldn't be read.</summary>
public sealed record ImportScanResult(int Found, int Skipped, int Converted, int Removed, IReadOnlyList<(string Source, string Reason)> Problems, IReadOnlyList<string> MissingRoots)
{
    /// <summary>Whether the library's set of imported charts changed.</summary>
    public bool Changed => Converted > 0 || Removed > 0;
}

/// <summary>
/// Finds community songs under the player's songs folders and keeps converted copies of their
/// charts (Riffover chart JSON, never the audio) in an import folder, with an index so a rescan
/// only converts what's new or changed: a source is identified by its full path and fingerprinted
/// by the size and modified time of its song.ini and chart files (or of the .sng). Sources that
/// disappear are dropped, except under a songs folder that's missing entirely (an unplugged
/// drive), whose charts are kept until it's back or the folder is removed from settings.
///
/// A song folder is any folder with notes.chart or notes.mid; .sng files are found anywhere.
/// Folders are walked recursively (links and junctions aren't followed); unreadable folders and
/// broken songs are skipped and reported, never fatal. Engine-free: the caller passes the import
/// folder's path and runs this off the main thread.
/// </summary>
public static class ImportScanner
{
    /// <summary>Bump when conversion changes, so every source is converted again on the next scan.</summary>
    public const int ConverterVersion = 2; // 2: note flags, phrases, sections, time signatures, bass/rhythm/keys, stems

    public const string IndexFile = "index.json";
    private const int MaxDepth = 16;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
    };

    public static ImportScanResult Scan(IEnumerable<string> roots, string importDir, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(importDir);
        var index = LoadIndex(importDir);
        var reconvertAll = index.Converter != ConverterVersion;
        var rootList = roots.Where(r => !string.IsNullOrWhiteSpace(r)).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var missing = rootList.Where(r => !Directory.Exists(r)).ToList();

        var sources = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // path → is .sng
        foreach (var root in rootList.Except(missing))
        {
            Walk(root, sources, cancel);
        }

        var converted = 0;
        var problems = new List<(string, string)>();
        var next = new Dictionary<string, ImportRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var (source, isSng) in sources.OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
        {
            cancel.ThrowIfCancellationRequested();
            string fingerprint;
            try
            {
                fingerprint = isSng ? FingerprintFile(source) : FingerprintFolder(source);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add((source, ex.Message));
                continue;
            }

            index.Sources.TryGetValue(source, out var old);
            var chartOk = old?.ChartFile != null && File.Exists(Path.Combine(importDir, old.ChartFile));
            if (old != null && !reconvertAll && old.Fingerprint == fingerprint && (chartOk || old.Error != null))
            {
                next[source] = old;
                if (old.Error != null)
                {
                    problems.Add((source, old.Error));
                }

                continue;
            }

            var importedAt = old != null && old.Fingerprint == fingerprint && old.ImportedAt != default ? old.ImportedAt : DateTime.UtcNow;
            var record = new ImportRecord { Fingerprint = fingerprint, ImportedAt = importedAt };
            try
            {
                var chart = isSng ? ChartImporter.FromSng(source) : ChartImporter.FromFolder(source);
                chart.Provenance!.CreatedAt = importedAt;
                record.ChartFile = ChartFileName(source);
                var target = Path.Combine(importDir, record.ChartFile);
                var temp = target + ".tmp";
                File.WriteAllText(temp, chart.ToJson());
                File.Move(temp, target, overwrite: true);
                File.SetLastWriteTimeUtc(target, importedAt);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                record.ChartFile = null;
                record.Error = ex is InvalidDataException or IOException or UnauthorizedAccessException or EndOfStreamException
                    ? ex.Message
                    : $"{ex.GetType().Name}: {ex.Message}";
                problems.Add((source, record.Error));
                TryDelete(Path.Combine(importDir, ChartFileName(source)));
            }

            converted++;
            next[source] = record;
        }

        // Keep what's under a missing songs folder; drop everything else no longer found.
        var removed = 0;
        foreach (var (source, record) in index.Sources)
        {
            if (next.ContainsKey(source))
            {
                continue;
            }

            if (missing.Any(root => IsUnder(source, root)))
            {
                next[source] = record;
                continue;
            }

            if (record.ChartFile != null)
            {
                TryDelete(Path.Combine(importDir, record.ChartFile));
                removed++;
            }
        }

        // Stray chart files (an interrupted scan, a removed index) go too.
        var wanted = next.Values.Where(r => r.ChartFile != null).Select(r => r.ChartFile!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(importDir))
        {
            var name = Path.GetFileName(file);
            if (!name.Equals(IndexFile, StringComparison.OrdinalIgnoreCase) && !wanted.Contains(name))
            {
                TryDelete(file);
            }
        }

        SaveIndex(importDir, new ImportIndex { Converter = ConverterVersion, Sources = next });
        return new ImportScanResult(
            next.Values.Count(r => r.ChartFile != null),
            next.Values.Count(r => r.ChartFile == null),
            converted,
            removed,
            problems,
            missing);
    }

    /// <summary>Song folders and .sng files under a folder, depth-first, skipping links and folders it can't read.</summary>
    private static void Walk(string root, Dictionary<string, bool> sources, CancellationToken cancel)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false, AttributesToSkip = FileAttributes.ReparsePoint };
        var stack = new Stack<(string Dir, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0)
        {
            cancel.ThrowIfCancellationRequested();
            var (dir, depth) = stack.Pop();
            try
            {
                var hasChart = false;
                foreach (var file in Directory.EnumerateFiles(dir, "*", options))
                {
                    var name = Path.GetFileName(file);
                    if (name.EndsWith(".sng", StringComparison.OrdinalIgnoreCase))
                    {
                        sources[file] = true;
                    }
                    else if (name.Equals(ChartImporter.ChartFile, StringComparison.OrdinalIgnoreCase)
                        || name.Equals(ChartImporter.MidiFile, StringComparison.OrdinalIgnoreCase))
                    {
                        hasChart = true;
                    }
                }

                if (hasChart)
                {
                    sources[dir] = false;
                }

                if (depth < MaxDepth)
                {
                    foreach (var sub in Directory.EnumerateDirectories(dir, "*", options))
                    {
                        stack.Push((sub, depth + 1));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Unreadable folder: skip it.
            }
        }
    }

    private static string FingerprintFile(string path)
    {
        var info = new FileInfo(path);
        return $"{info.Length}:{info.LastWriteTimeUtc.Ticks}";
    }

    private static string FingerprintFolder(string dir)
    {
        var sb = new StringBuilder();
        foreach (var name in new[] { ChartImporter.IniFile, ChartImporter.ChartFile, ChartImporter.MidiFile })
        {
            if (ChartImporter.FindFile(dir, name) is { } path)
            {
                var info = new FileInfo(path);
                sb.Append(name).Append(':').Append(info.Length).Append(':').Append(info.LastWriteTimeUtc.Ticks).Append(';');
            }
        }

        return sb.ToString();
    }

    /// <summary>A stable file name for a source's converted chart.</summary>
    public static string ChartFileName(string source)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(source).ToLowerInvariant())))[..16].ToLowerInvariant();
        return $"imported-{hash}.json";
    }

    private static bool IsUnder(string path, string root)
    {
        var r = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        return path.StartsWith(r, StringComparison.OrdinalIgnoreCase);
    }

    public static ImportIndex LoadIndex(string importDir)
    {
        try
        {
            var path = Path.Combine(importDir, IndexFile);
            if (File.Exists(path))
            {
                var index = JsonSerializer.Deserialize<ImportIndex>(File.ReadAllText(path), Json);
                if (index != null)
                {
                    index.Sources = new Dictionary<string, ImportRecord>(index.Sources ?? new(), StringComparer.OrdinalIgnoreCase);
                    return index;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable index: start over (every source is converted again).
        }

        return new ImportIndex { Converter = ConverterVersion };
    }

    private static void SaveIndex(string importDir, ImportIndex index)
    {
        var path = Path.Combine(importDir, IndexFile);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(index, Json));
        File.Move(temp, path, overwrite: true);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }
}
