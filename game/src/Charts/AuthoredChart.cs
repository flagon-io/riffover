using System.IO;

namespace Riffover.Charts;

/// <summary>
/// Reads a downloaded song's hand-made chart (chart.mid, laid out like a notes.mid). Title, artist
/// and length always come from the song's listing, so the chart lands under the right track key
/// whatever the file says.
/// </summary>
public static class AuthoredChart
{
    public static Chart Read(string path, string title, string artist, double durationSec) =>
        MidiChart.Read(File.ReadAllBytes(path), title, artist, durationSec);
}
