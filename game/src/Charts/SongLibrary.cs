using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace Riffover.Charts;

/// <summary>A learned song, as listed on the setlist screen.</summary>
public sealed record SongEntry(
    string TrackKey,
    string Title,
    string Artist,
    double Bpm,
    double DurationSec,
    int[] NoteCounts, // guitar, per Difficulty: Easy, Medium, Hard, Expert
    DateTime LearnedAt,
    string Path,
    bool OldChart, // charted by an older generator: re-learning it gives a better chart
    Provenance? Provenance, // null for charts made before charts recorded it
    IReadOnlyDictionary<Instrument, int[]> Parts, // note counts per difficulty, for each instrument it has
    bool NewerFormat = false) // written by a newer Riffover (chart version above ours): parts we don't know are ignored, the file is never rewritten
{
    public bool Has(Instrument instrument) => Parts.ContainsKey(instrument);

    public int[] NotesFor(Instrument instrument) => Parts.TryGetValue(instrument, out var counts) ? counts : new int[4];

    /// <summary>The pre-2026-12 key ("Artist — Title"), for migrating old scores.</summary>
    public string LegacyKey => TrackKeys.Legacy(Artist, Title);
}

/// <summary>
/// Every chart in the library, newest first. Charts are small, but scanning reads each one,
/// so callers refresh on demand (startup, after learning or forgetting a song), not per frame.
/// </summary>
public static class SongLibrary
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

    public static IReadOnlyList<SongEntry> Scan()
    {
        var songs = new List<SongEntry>();
        foreach (var file in Directory.EnumerateFiles(ChartLibrary.ChartsDir, "*.json"))
        {
            try
            {
                var chart = Chart.Load(file);
                var key = TrackKeys.Make(chart.Artist, chart.Title, chart.DurationSec);
                var learnedAt = File.GetLastWriteTimeUtc(file);
                songs.Add(new SongEntry(
                    key,
                    chart.Title,
                    chart.Artist,
                    chart.Bpm,
                    chart.DurationSec,
                    Enum.GetValues<Difficulty>().Select(d => chart.NotesFor(d).Count).ToArray(),
                    learnedAt,
                    Migrate(file, key, learnedAt),
                    IsOld(chart),
                    chart.Provenance,
                    chart.Instruments.ToDictionary(i => i, i => Enum.GetValues<Difficulty>().Select(d => chart.NotesFor(i, d).Count).ToArray()),
                    chart.Version > Chart.CurrentVersion));
                var unknown = chart.Parts.Keys.Where(k => !Enum.TryParse<Instrument>(k, ignoreCase: true, out _)).ToArray();
                if (unknown.Length > 0)
                {
                    GD.Print($"[library] {System.IO.Path.GetFileName(file)}: ignoring parts this build doesn't know ({string.Join(", ", unknown)})");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[library] skipping unreadable chart {System.IO.Path.GetFileName(file)}: {ex.Message}");
            }
        }

        return songs.OrderByDescending(s => s.LearnedAt).ToList();
    }

    /// <summary>
    /// The library entry for a song as an app reports it: same normalized artist and title, and
    /// a length within <see cref="TrackKeys.DurationToleranceSec"/> (apps often disagree by a
    /// second). Unknown lengths match on artist and title alone. Closest length wins.
    /// </summary>
    public static SongEntry? Find(IReadOnlyList<SongEntry> songs, string artist, string title, double durationSec)
    {
        var a = TrackKeys.NormalizeArtist(artist);
        var t = TrackKeys.NormalizeTitle(title);
        if (t.Length == 0)
        {
            return null;
        }

        SongEntry? best = null;
        var bestGap = double.MaxValue;
        foreach (var s in songs)
        {
            if (TrackKeys.NormalizeTitle(s.Title) != t || TrackKeys.NormalizeArtist(s.Artist) != a)
            {
                continue;
            }

            var gap = durationSec <= 0 || s.DurationSec <= 0 ? TrackKeys.DurationToleranceSec : Math.Abs(s.DurationSec - durationSec);
            if (gap <= TrackKeys.DurationToleranceSec && gap < bestGap)
            {
                best = s;
                bestGap = gap;
            }
        }

        return best;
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
