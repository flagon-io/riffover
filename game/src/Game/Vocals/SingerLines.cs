using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game.Vocals;

/// <summary>
/// Harmonies with several singers: one voice a PC, so in a room each singer is on their own PC, and each picks one of
/// the song's vocal lines (0 the lead, 1-3 harmonies). This decides which line a singer starts on (one nobody else is
/// singing) and says when two singers have the same one. No Godot: unit tested.
/// </summary>
public static class SingerLines
{
    /// <summary>
    /// The line a singer starts picking on: the one they had when nobody else sings it, else the first of the song's
    /// lines nobody sings, else the one they had (more singers than lines: two share one).
    /// </summary>
    public static int Free(IReadOnlyList<int> lines, int current, IEnumerable<int> taken)
    {
        var others = taken.ToHashSet();
        if (lines.Count == 0 || (lines.Contains(current) && !others.Contains(current)))
        {
            return lines.Count == 0 ? 0 : current;
        }

        foreach (var line in lines)
        {
            if (!others.Contains(line))
            {
                return line;
            }
        }

        return lines.Contains(current) ? current : lines[0];
    }

    /// <summary>A line as part select and results show it on a song with harmonies; empty on a song with one line.</summary>
    public static string Label(int line, int lineCount) => lineCount > 1 ? Chart.VocalLineName(line) : "";

    /// <summary>A singer's line, ◀ ▶ while they pick it, marked when another singer has it too.</summary>
    public static string Picking(int line, bool taken) => $"◀ {Chart.VocalLineName(line)}{(taken ? " · TAKEN" : "")} ▶";
}
