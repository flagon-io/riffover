using System;
using System.IO;

namespace Riffover.Charts;

/// <summary>
/// Reads a downloaded song's hand-made chart: a Frets on Fire notes.mid (chart.mid), or a Riffover chart
/// (chart.json, docs/chart-format.md) as community uploads may carry. Title, artist and length always
/// come from the song's listing, so the chart lands under the right track key whatever the file says.
/// </summary>
public static class AuthoredChart
{
    /// <summary>Largest chart.json read, the website's upload limit.</summary>
    public const long MaxJsonBytes = 2 * 1024 * 1024;

    public static Chart Read(string path, string title, string artist, double durationSec)
    {
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return MidiChart.Read(File.ReadAllBytes(path), title, artist, durationSec);
        }

        if (new FileInfo(path).Length > MaxJsonBytes)
        {
            throw new InvalidDataException("the chart file is too large");
        }

        var chart = Chart.Parse(File.ReadAllText(path)) ?? throw new InvalidDataException("the chart file is empty");
        if (chart.Parts.Count == 0)
        {
            throw new InvalidDataException("the chart has no notes");
        }

        chart.Title = title;
        chart.Artist = artist;
        chart.DurationSec = durationSec;
        chart.Provenance = null; // the caller says where it came from
        return chart;
    }
}
