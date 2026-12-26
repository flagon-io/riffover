using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Riffover.Charts.Import;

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

    /// <summary>Every song read by the last <see cref="Scan"/>, including ones hidden by <see cref="Dedupe"/>.</summary>
    public static IReadOnlyList<SongEntry> All { get; private set; } = Array.Empty<SongEntry>();

    // The library's own song folders, kept between scans by folder and the files' sizes and times.
    private static readonly Dictionary<string, (string Stamp, SongEntry Entry)> OwnCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The setlist: the library's own song folders (learned and downloaded, user://charts) plus the
    /// songs found in the player's songs folders (from the import index, see
    /// <see cref="ImportScanner"/>), one per song (see <see cref="Dedupe"/>), newest first.
    /// </summary>
    public static IReadOnlyList<SongEntry> Scan()
    {
        var songs = new List<SongEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in Directory.EnumerateDirectories(ChartLibrary.ChartsDir))
        {
            var stamp = Stamp(dir);
            if (stamp.Length == 0)
            {
                continue; // not a song folder (yet)
            }

            seen.Add(dir);
            if (OwnCache.TryGetValue(dir, out var hit) && hit.Stamp == stamp)
            {
                songs.Add(hit.Entry);
                continue;
            }

            if (ReadOwn(dir) is { } entry)
            {
                OwnCache[dir] = (stamp, entry);
                songs.Add(entry);
            }
        }

        foreach (var gone in OwnCache.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            OwnCache.Remove(gone);
        }

        foreach (var (source, record) in ImportScanner.LoadIndex(ChartLibrary.ImportedDir).Sources)
        {
            if (record.Song is { } summary)
            {
                songs.Add(Imported(source, record, summary));
            }
        }

        All = songs;
        return Dedupe(songs);
    }

    /// <summary>Sizes and times of a folder's song.ini and chart files; empty when it has no chart.</summary>
    private static string Stamp(string dir)
    {
        var parts = new List<string>();
        foreach (var name in new[] { ChartImporter.IniFile, ChartImporter.MidiFile, ChartImporter.ChartFile })
        {
            var path = System.IO.Path.Combine(dir, name);
            if (File.Exists(path))
            {
                var info = new FileInfo(path);
                parts.Add($"{name}:{info.Length}:{info.LastWriteTimeUtc.Ticks}");
            }
        }

        return parts.Any(p => !p.StartsWith(ChartImporter.IniFile, StringComparison.Ordinal)) ? string.Join(";", parts) : "";
    }

    private static SongEntry? ReadOwn(string dir)
    {
        var chart = ChartLibrary.TryLoad(dir, out var error);
        if (chart == null)
        {
            GD.PrintErr($"[library] skipping unreadable song {System.IO.Path.GetFileName(dir)}: {error}");
            return null;
        }

        var key = chart.TrackKey ?? TrackKeys.Make(chart.Artist, chart.Title, chart.DurationSec);
        var made = chart.Provenance is { CreatedAt: var created } && created != default ? created : Directory.GetLastWriteTimeUtc(dir);
        return new SongEntry(
            key,
            chart.Title,
            chart.Artist,
            chart.Bpm,
            chart.DurationSec,
            chart.NoteCounts(Instrument.Guitar),
            made,
            dir,
            IsOld(chart),
            chart.Provenance,
            chart.PartCounts())
        {
            Genre = SongFacts.Genre(chart.Meta), Year = SongFacts.Year(chart.Meta), Track = SongFacts.Track(chart.Meta), LengthSec = SongFacts.Length(chart),
            Solos = Game.Freestyle.PartsWithSolos(chart),
        };
    }

    private static SongEntry Imported(string source, ImportRecord record, ImportSummary s)
    {
        var parts = new Dictionary<Instrument, int[]>();
        foreach (var (key, counts) in s.Parts)
        {
            if (Enum.TryParse<Instrument>(key, ignoreCase: true, out var instrument) && counts is { Length: >= 4 })
            {
                parts[instrument] = counts.Concat(new int[Math.Max(0, Chart.DifficultyCount - counts.Length)]).Take(Chart.DifficultyCount).ToArray();
            }
        }

        var provenance = new Provenance
        {
            Origin = ChartOrigin.Authored,
            Author = s.Charter,
            Source = new SourceMedia { Title = s.Title, Artist = s.Artist, Album = s.Album, DurationSec = s.DurationSec },
            CreatedAt = record.ImportedAt,
            ImportedFrom = source,
        };
        return new SongEntry(
            TrackKeys.Make(s.Artist, s.Title, s.DurationSec),
            s.Title,
            s.Artist,
            s.Bpm,
            s.DurationSec,
            parts.TryGetValue(Instrument.Guitar, out var guitar) ? guitar : new int[Chart.DifficultyCount],
            record.ImportedAt,
            source,
            false,
            provenance,
            parts)
        {
            Genre = s.Genre, Year = s.Year, Track = s.Track, LengthSec = s.LengthSec,
            Solos = s.Solos.Select(k => Enum.TryParse<Instrument>(k, true, out var i) ? i : (Instrument?)null).OfType<Instrument>().ToArray(),
        };
    }

    /// <summary>
    /// Where learning a song writes its song folder: the song's own learned folder if it has one
    /// (a re-learn replaces it), never a song in the player's songs folders (a learned chart it
    /// hides is reused), else a new folder named by <paramref name="trackKey"/>. Artist, title and
    /// length are the playing song's.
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
}
