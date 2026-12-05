using System;
using System.IO;
using System.Linq;

namespace Riffover.Charts.Import;

/// <summary>
/// Converts one community song (a folder with song.ini + notes.chart or notes.mid, or a .sng
/// package of the same) into a Riffover <see cref="Chart"/>. Only the chart and its metadata are
/// read; the audio, album art and video next to it are never opened, copied or kept, because the
/// music comes from the player's own music app.
///
/// - Title, artist and album come from song.ini (or the .sng's metadata), then the .chart's
///   [Song] section, then the folder name ("Artist - Title").
/// - The length is song.ini's song_length, else the .chart's Length; 0 (unknown) when neither is
///   there, which matches the playing song on artist and title alone (<see cref="SongLibrary.Find"/>).
///   The last note is never used as the length: songs run on past it.
/// - Times shift by song.ini's delay (ms, higher = later notes), or by the .chart's Offset when
///   there's no delay. Notes that would land before 0:00 are dropped.
/// - notes.mid is preferred when a folder has both (it's what most charting tools save last);
///   notes.chart is tried if the MIDI has nothing playable.
/// - The chart is hand-made (<see cref="ChartOrigin.Authored"/>), credited to song.ini's charter,
///   with <see cref="Provenance.ImportedFrom"/> set to the source.
/// </summary>
public static class ChartImporter
{
    public const string IniFile = "song.ini";
    public const string ChartFile = "notes.chart";
    public const string MidiFile = "notes.mid";

    /// <summary>Largest chart file read from a folder.</summary>
    private const long MaxChartBytes = 64L * 1024 * 1024;

    /// <summary>Whether a folder holds a chart Riffover can import.</summary>
    public static bool IsSongFolder(string dir) =>
        FindFile(dir, ChartFile) != null || FindFile(dir, MidiFile) != null;

    public static Chart FromFolder(string dir)
    {
        var iniPath = FindFile(dir, IniFile);
        var ini = iniPath != null ? SongIni.Parse(File.ReadAllBytes(iniPath)) : null;
        var mid = FindFile(dir, MidiFile) is { } m ? ReadLimited(m) : null;
        var chart = FindFile(dir, ChartFile) is { } c ? ReadLimited(c) : null;
        return Convert(ini, mid, chart, Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)), dir, DateTime.UtcNow);
    }

    public static Chart FromSng(string path)
    {
        var package = SngPackage.Open(path);
        var mid = package.Find(MidiFile) is { } m ? package.Read(m) : null;
        var chart = package.Find(ChartFile) is { } c ? package.Read(c) : null;
        // Metadata lives in the header; some packers also include a song.ini file.
        var ini = package.Metadata.Count > 0 ? package.Ini : package.Find(IniFile) is { } i ? SongIni.Parse(package.Read(i)) : null;
        return Convert(ini, mid, chart, Path.GetFileNameWithoutExtension(path), path, DateTime.UtcNow);
    }

    /// <summary>The conversion, from bytes already read. <paramref name="fallbackName"/> is the folder or file name.</summary>
    public static Chart Convert(SongIni? ini, byte[]? mid, byte[]? dotChart, string fallbackName, string source, DateTime importedAt)
    {
        if (mid == null && dotChart == null)
        {
            throw new InvalidDataException("no notes.chart or notes.mid");
        }

        DotChart? parsed = null;
        if (dotChart != null)
        {
            try
            {
                parsed = DotChart.Parse(dotChart);
            }
            catch (InvalidDataException) when (mid != null)
            {
                // A broken notes.chart next to a notes.mid: the MIDI is used.
            }
        }

        ini ??= new SongIni();
        var song = parsed?.Song ?? new SongIni();
        var (folderArtist, folderTitle) = SplitFolderName(fallbackName);
        var title = First(ini.Name, song.Text("Name"), folderTitle);
        var artist = First(ini.Artist, song.Text("Artist"), folderArtist);
        var album = First(ini.Album, song.Text("Album"));
        var charter = First(ini.Charter, song.Text("Charter"));
        var duration = ini.SongLengthSec > 0 ? ini.SongLengthSec : song.Number("Length") is > 0 and var len ? len : 0;
        if (title.Length == 0)
        {
            throw new InvalidDataException("no song title");
        }

        Chart? chart = null;
        Exception? midError = null;
        if (mid != null)
        {
            try
            {
                chart = MidiChart.Read(mid, title, artist, duration);
            }
            catch (InvalidDataException ex) when (parsed != null)
            {
                midError = ex;
            }
        }

        var offset = ini.HasDelay ? ini.DelaySec : 0;
        if (chart == null)
        {
            try
            {
                chart = parsed!.ToChart(title, artist, duration);
            }
            catch (InvalidDataException) when (midError != null)
            {
                throw midError;
            }

            if (!ini.HasDelay)
            {
                offset = parsed.OffsetSec;
            }
        }

        Shift(chart, offset);
        if (!chart.Parts.Values.Any(p => p.Values.Any(n => n.Count > 0)))
        {
            throw new InvalidDataException("every note is before the start of the song");
        }

        chart.Provenance = new Provenance
        {
            Origin = ChartOrigin.Authored,
            Author = charter.Length > 0 ? charter : null,
            Source = new SourceMedia { Title = title, Artist = artist, Album = album, DurationSec = duration },
            CreatedAt = importedAt,
            ImportedFrom = source,
        };
        return chart;
    }

    /// <summary>Move every note and beat by <paramref name="seconds"/>; drop what lands before 0.</summary>
    public static void Shift(Chart chart, double seconds)
    {
        if (seconds == 0)
        {
            return;
        }

        foreach (var byDifficulty in chart.Parts.Values)
        {
            foreach (var key in byDifficulty.Keys.ToList())
            {
                var moved = byDifficulty[key].Where(n => n.T + seconds >= 0)
                    .Select(n => new Note { T = Math.Round(n.T + seconds, 4), Lane = n.Lane, Len = n.Len }).ToList();
                if (moved.Count > 0)
                {
                    byDifficulty[key] = moved;
                }
                else
                {
                    byDifficulty.Remove(key);
                }
            }
        }

        foreach (var empty in chart.Parts.Where(p => p.Value.Count == 0).Select(p => p.Key).ToList())
        {
            chart.Parts.Remove(empty);
        }

        chart.Beats = chart.Beats.Select(b => Math.Round(b + seconds, 4)).Where(b => b >= 0).ToList();
    }

    /// <summary>"Artist - Title" → (artist, title); anything else is all title.</summary>
    public static (string Artist, string Title) SplitFolderName(string name)
    {
        var dash = name.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 ? (name[..dash].Trim(), name[(dash + 3)..].Trim()) : ("", name.Trim());
    }

    /// <summary>A file in a folder by name, ignoring case; null if it isn't there.</summary>
    public static string? FindFile(string dir, string name)
    {
        var exact = Path.Combine(dir, name);
        if (File.Exists(exact))
        {
            return exact;
        }

        try
        {
            return Directory.EnumerateFiles(dir).FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static byte[] ReadLimited(string path)
    {
        if (new FileInfo(path).Length > MaxChartBytes)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)} is too big to be a chart");
        }

        return File.ReadAllBytes(path);
    }

    private static string First(params string[] values) => values.Select(v => SongIni.StripTags(v ?? "")).FirstOrDefault(v => v.Length > 0) ?? "";
}
