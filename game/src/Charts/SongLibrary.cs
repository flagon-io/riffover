using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace Riffover.Charts;

/// <summary>
/// Every chart in the library, newest first. Charts are small, but scanning reads each one,
/// so callers refresh on demand (startup, after learning or forgetting a song), not per frame.
/// </summary>
public static partial class SongLibrary
{
    /// <summary>
    /// A generated chart from an older charter than this build's, or from before charts recorded
    /// which charter made them. Hand-made charts are never "old".
    /// </summary>
    public static bool IsOld(Chart chart)
    {
        var p = chart.Provenance;
        if (p == null)
        {
            return true;
        }

        if (p.Origin != ChartOrigin.Generated || p.Generator == null)
        {
            return false;
        }

        if (p.Generator.Id != Learn.ChartGenerator.GeneratorId)
        {
            return true;
        }

        return Version.TryParse(p.Generator.Version, out var made)
            && Version.TryParse(Learn.ChartGenerator.GeneratorVersion, out var current)
            && made < current;
    }

    /// <summary>Every chart read by the last <see cref="Scan"/>, including ones hidden by <see cref="Dedupe"/>.</summary>
    public static IReadOnlyList<SongEntry> All { get; private set; } = Array.Empty<SongEntry>();

    // Imported charts can number in the hundreds and only change on a rescan: their entries are
    // kept between scans, by file, size and modified time.
    private static readonly Dictionary<string, (long Size, DateTime Modified, SongEntry Entry)> ImportedCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The setlist: learned and downloaded charts (user://charts) plus charts imported from the
    /// player's songs folders (user://imported), one per song (see <see cref="Dedupe"/>), newest first.
    /// </summary>
    public static IReadOnlyList<SongEntry> Scan()
    {
        var songs = new List<SongEntry>();
        foreach (var file in Directory.EnumerateFiles(ChartLibrary.ChartsDir, "*.json"))
        {
            if (Read(file, imported: false) is { } entry)
            {
                songs.Add(entry);
            }
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(ChartLibrary.ImportedDir, "imported-*.json"))
        {
            seen.Add(file);
            try
            {
                var info = new FileInfo(file);
                if (ImportedCache.TryGetValue(file, out var hit) && hit.Size == info.Length && hit.Modified == info.LastWriteTimeUtc)
                {
                    songs.Add(hit.Entry);
                    continue;
                }

                if (Read(file, imported: true) is { Imported: true } entry)
                {
                    ImportedCache[file] = (info.Length, info.LastWriteTimeUtc, entry);
                    songs.Add(entry);
                }
            }
            catch (IOException)
            {
                // Being rewritten by a rescan: picked up next time.
            }
        }

        foreach (var gone in ImportedCache.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            ImportedCache.Remove(gone);
        }

        All = songs;
        return Dedupe(songs);
    }

    private static SongEntry? Read(string file, bool imported)
    {
        try
        {
            var chart = Chart.Load(file);
            var key = TrackKeys.Make(chart.Artist, chart.Title, chart.DurationSec);
            var learnedAt = File.GetLastWriteTimeUtc(file);
            var unknown = chart.Parts.Keys.Where(k => !Enum.TryParse<Instrument>(k, ignoreCase: true, out _)).ToArray();
            if (unknown.Length > 0)
            {
                GD.Print($"[library] {System.IO.Path.GetFileName(file)}: ignoring parts this build doesn't know ({string.Join(", ", unknown)})");
            }

            return new SongEntry(
                key,
                chart.Title,
                chart.Artist,
                chart.Bpm,
                chart.DurationSec,
                Enum.GetValues<Difficulty>().Select(d => chart.NotesFor(d).Count).ToArray(),
                learnedAt,
                imported ? file : Migrate(file, key, learnedAt), // imported charts are named by their source, never moved
                IsOld(chart),
                chart.Provenance,
                chart.Instruments.ToDictionary(i => i, i => Enum.GetValues<Difficulty>().Select(d => chart.NotesFor(i, d).Count).ToArray()),
                chart.Version > Chart.CurrentVersion);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[library] skipping unreadable chart {System.IO.Path.GetFileName(file)}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Where learning a song writes its chart: the song's own learned chart if it has one (a
    /// re-learn replaces it), never an imported chart's file (that's a copy of the player's songs
    /// folder, rewritten by every rescan; a learned chart it hides is reused), else a new file
    /// named by <paramref name="trackKey"/>. Artist, title and length are the playing song's.
    /// </summary>
    public static string LearnPath(SongEntry? existing, string artist, string title, double durationSec, string trackKey)
    {
        if (existing is { Imported: false })
        {
            return existing.Path;
        }

        if (existing != null && Find(All.Where(e => !e.Imported).ToList(), artist, title, durationSec) is { } learned)
        {
            return learned.Path;
        }

        return ChartLibrary.ChartPath(trackKey);
    }

    /// <summary>
    /// Charts saved under the old "Artist — Title" key move to their app-independent name.
    /// If the new name is taken, the old file stays where it is and is still found by scanning.
    /// </summary>
    private static string Migrate(string file, string key, DateTime learnedAt)
    {
        var wanted = ChartLibrary.ChartPath(key);
        if (string.Equals(System.IO.Path.GetFullPath(file), System.IO.Path.GetFullPath(wanted), StringComparison.OrdinalIgnoreCase)
            || File.Exists(wanted))
        {
            return file;
        }

        try
        {
            File.Move(file, wanted);
            File.SetLastWriteTimeUtc(wanted, learnedAt); // keep its place in "recent"
            GD.Print($"[library] migrated {System.IO.Path.GetFileName(file)} -> {System.IO.Path.GetFileName(wanted)}");
            return wanted;
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[library] couldn't rename {System.IO.Path.GetFileName(file)}: {ex.Message}");
            return file;
        }
    }
}
