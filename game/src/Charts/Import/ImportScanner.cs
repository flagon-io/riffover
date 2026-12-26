using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Riffover.Charts.Import;

/// <summary>What one source (song folder or .sng) became, as remembered between scans.</summary>
public sealed class ImportRecord
{
    /// <summary>Sizes and modified times of the files the chart was converted from.</summary>
    public string Fingerprint { get; set; } = "";

    /// <summary>What the setlist shows for it; null when it was skipped.</summary>
    public ImportSummary? Song { get; set; }

    /// <summary>Why it was skipped.</summary>
    public string? Error { get; set; }

    /// <summary>
    /// When this version of the source was first found (kept across rereads of an unchanged
    /// source). The library uses it to decide between an imported chart and a learned one (see
    /// <see cref="SongLibrary.Dedupe"/>).
    /// </summary>
    public DateTime ImportedAt { get; set; }
}

/// <summary>A song in the player's songs folders as the setlist lists it, so listing them doesn't mean reading every chart.</summary>
public sealed class ImportSummary
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public string? Charter { get; set; }
    public double Bpm { get; set; }
    public double DurationSec { get; set; }

    /// <summary>Its length for people: to the end of the last note when <see cref="DurationSec"/> isn't known.</summary>
    public double LengthSec { get; set; }

    /// <summary>Instrument keys with a solo to freestyle in.</summary>
    public List<string> Solos { get; set; } = new();

    public string Genre { get; set; } = "";
    public int Year { get; set; }

    /// <summary>Its place on the album.</summary>
    public int Track { get; set; }

    /// <summary>Note counts per difficulty (easy..expert, expert_plus; 0 where the part has none), by instrument key ("guitar").</summary>
    public Dictionary<string, int[]> Parts { get; set; } = new();

    public static ImportSummary Of(Chart chart) => new()
    {
        Title = chart.Title,
        Artist = chart.Artist,
        Album = chart.Provenance?.Source.Album ?? "",
        Charter = chart.Provenance?.Author,
        Bpm = chart.Bpm,
        DurationSec = chart.DurationSec,
        LengthSec = SongFacts.Length(chart),
        Solos = Game.Freestyle.PartsWithSolos(chart).Select(i => Chart.Key(i)).ToList(),
        Genre = SongFacts.Genre(chart.Meta),
        Year = SongFacts.Year(chart.Meta),
        Track = SongFacts.Track(chart.Meta),
        Parts = chart.PartCounts().ToDictionary(kv => Chart.Key(kv.Key), kv => kv.Value),
    };
}

/// <summary>The import folder's index.json: every source seen, by full path.</summary>
public sealed class ImportIndex
{
    public int Converter { get; set; }
    public Dictionary<string, ImportRecord> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>A scan's outcome. <see cref="Found"/> songs are in the library; <see cref="Skipped"/> sources couldn't be read.</summary>
public sealed record ImportScanResult(int Found, int Skipped, int Converted, int Removed, IReadOnlyList<(string Source, string Reason)> Problems, IReadOnlyList<string> MissingRoots)
{
    /// <summary>Whether the library's set of imported charts changed.</summary>
    public bool Changed => Converted > 0 || Removed > 0;
}

/// <summary>
/// Finds community songs under the player's songs folders and keeps an index of them (what the
/// setlist shows, see <see cref="ImportSummary"/>) so a rescan only reads what's new or changed: a
/// source is identified by its full path and fingerprinted by the size and modified time of its
/// song.ini and chart files (or of the .sng). The songs themselves are read where they are when
/// played and never copied or changed. Sources that disappear are dropped, except under a songs
/// folder that's missing entirely (an unplugged drive), which are kept until it's back or the
/// folder is removed from settings.
///
/// A song folder is any folder with notes.chart or notes.mid; .sng files are found anywhere.
/// Folders are walked recursively (links and junctions aren't followed); unreadable folders and
/// broken songs are skipped and reported, never fatal. Engine-free: the caller passes the import
/// folder's path and runs this off the main thread.
/// </summary>
public static class ImportScanner
{
    /// <summary>Bump when what's read into the index changes, so every source is read again on the next scan.</summary>
    public const int ConverterVersion = 7;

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
            if (old != null && !reconvertAll && old.Fingerprint == fingerprint && (old.Song != null || old.Error != null))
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
                record.Song = ImportSummary.Of(chart);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                record.Song = null;
                record.Error = ex is InvalidDataException or IOException or UnauthorizedAccessException or EndOfStreamException
                    ? ex.Message
                    : $"{ex.GetType().Name}: {ex.Message}";
                problems.Add((source, record.Error));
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

            if (record.Song != null)
            {
                removed++;
            }
        }

        SaveIndex(importDir, new ImportIndex { Converter = ConverterVersion, Sources = next });
        return new ImportScanResult(
            next.Values.Count(r => r.Song != null),
            next.Values.Count(r => r.Song == null),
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
}
