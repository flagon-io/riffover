using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Riffover.Charts.Import;
using Riffover.Charts.Learn;

namespace Riffover.Charts.Export;

/// <summary>
/// How Riffover stores a chart on disk: a community song folder, song.ini + notes.mid, the same
/// thing other games and charting tools read. Learned and downloaded songs in the library are
/// kept this way, so a library folder can be dropped into another game's songs folder as it is.
/// notes.mid because it's the most expressive of the chart files. song.ini carries the standard
/// keys (<see cref="ChartExporter.SongIni"/>) plus Riffover's own (<see cref="RiffoverKeys"/>).
/// Only the chart is written: never audio.
/// </summary>
public static class SongFolder
{
    /// <summary>The song.ini values Riffover writes for a chart it keeps: the standard ones, then its own.</summary>
    public static List<KeyValuePair<string, string>> Ini(Chart chart)
    {
        var values = RiffoverKeys.WithoutOurs(ChartExporter.SongIni(chart)).ToList();
        values.AddRange(RiffoverKeys.For(chart));
        return values;
    }

    /// <summary>
    /// Write <paramref name="chart"/> into <paramref name="dir"/> (created if needed) as song.ini
    /// and notes.mid, each written whole then moved into place. A notes.chart left there from
    /// before is removed, since readers would have two charts to choose from; nothing else in the
    /// folder is touched.
    /// </summary>
    public static void Write(Chart chart, string dir)
    {
        Directory.CreateDirectory(dir);
        WriteAtomically(Path.Combine(dir, ChartImporter.IniFile), Encoding.UTF8.GetBytes(ChartExporter.SongIniText(Ini(chart))));
        WriteAtomically(Path.Combine(dir, ChartImporter.MidiFile), ChartExporter.NotesMid(chart));
        var stale = Path.Combine(dir, ChartImporter.ChartFile);
        if (File.Exists(stale))
        {
            File.Delete(stale);
        }
    }

    /// <summary>
    /// The charter's output as a library chart: guitar from its difficulties, bass and drums when it
    /// found any, its beat grid, and where learning started. The caller sets the provenance.
    /// </summary>
    public static Chart FromGenerated(ChartJson generated)
    {
        static Dictionary<string, List<Note>> Notes(Dictionary<string, List<ChartJsonNote>> byDifficulty) =>
            byDifficulty.Where(kv => kv.Value.Count > 0)
                .ToDictionary(kv => kv.Key, kv => kv.Value.Select(n => new Note { T = n.T, Lane = n.Lane, Len = n.Len }).ToList());

        var chart = new Chart
        {
            Title = generated.Title,
            Artist = generated.Artist,
            DurationSec = generated.DurationSec,
            Bpm = generated.Bpm,
            ChartStartSec = generated.ChartStartSec,
            Beats = generated.Beats.ToList(),
        };
        if (Notes(generated.Difficulties) is { Count: > 0 } guitar)
        {
            chart.Parts[Chart.Key(Instrument.Guitar)] = guitar;
        }

        if (Notes(generated.Bass) is { Count: > 0 } bass)
        {
            chart.Parts[Chart.Key(Instrument.Bass)] = bass;
        }

        if (Notes(generated.Drums) is { Count: > 0 } drums)
        {
            chart.Parts[Chart.Key(Instrument.Drums)] = drums;
        }

        return chart;
    }

    private static void WriteAtomically(string path, byte[] bytes)
    {
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }
}
