using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>One stretch of the song on the results screen: its name, where it runs, and how many of its notes were hit.</summary>
public sealed record SectionResult(string Name, double Start, double End, int Hits, int Total)
{
    public double Accuracy => Total == 0 ? 0 : (double)Hits / Total;

    public int Pct => (int)Math.Round(Accuracy * 100);
}

/// <summary>
/// How a run went section by section, for the results screen and practice. A chart's own sections ("Verse 1",
/// "Solo") are used when it has them (community and hand-made charts do); otherwise the song is cut on bar lines
/// into stretches of about <see cref="ChunkSec"/> seconds, named by when they start ("0:32"), so AUTO CHART songs
/// get a breakdown too. No Godot here: unit tested.
/// </summary>
public static class SectionBreakdown
{
    /// <summary>How long a made-up section runs when a chart has none.</summary>
    public const double ChunkSec = 20;

    /// <summary>Sections with fewer notes than this aren't called out as the weakest: one missed note isn't a pattern.</summary>
    public const int MinNotesForWeakest = 8;

    /// <summary>The chart's sections in order, or stretches made from its bar lines (or plain time) when it has none.</summary>
    public static List<Section> SectionsOf(Chart chart)
    {
        var named = (chart.Sections ?? new List<Section>())
            .Where(s => !string.IsNullOrWhiteSpace(s.Name) && s.T < chart.DurationSec)
            .OrderBy(s => s.T)
            .ToList();
        if (named.Count > 0)
        {
            // Notes before the first named section belong to an intro.
            if (named[0].T > 0.5)
            {
                named.Insert(0, new Section { T = 0, Name = "Intro" });
            }

            return named;
        }

        return Chunks(chart.BarLines(), chart.DurationSec);
    }

    /// <summary>Stretches of about <see cref="ChunkSec"/> that start on a bar line, the last folded into the one before when short.</summary>
    public static List<Section> Chunks(IReadOnlyList<double> barLines, double durationSec)
    {
        var starts = new List<double> { 0 };
        var bars = barLines.Count > 1 ? barLines : Enumerable.Range(1, (int)(durationSec / ChunkSec) + 1).Select(i => i * ChunkSec).ToList();
        foreach (var b in bars)
        {
            if (b - starts[^1] >= ChunkSec - 1e-6 && b < durationSec)
            {
                starts.Add(b);
            }
        }

        if (starts.Count > 1 && durationSec - starts[^1] < ChunkSec / 2)
        {
            starts.RemoveAt(starts.Count - 1);
        }

        return starts.Select(t => new Section { T = t, Name = Clock(t) }).ToList();
    }

    /// <summary>
    /// The run's hits in each section, in order. Only notes the run reached count, so a run that stopped early isn't
    /// marked down for the rest of the song. Sections with no such notes are left out.
    /// </summary>
    public static List<SectionResult> Of(IReadOnlyList<NoteState> notes, IReadOnlyList<Section> sections, double durationSec)
    {
        var results = new List<SectionResult>();
        if (sections.Count == 0)
        {
            return results;
        }

        var hits = new int[sections.Count];
        var totals = new int[sections.Count];
        foreach (var n in notes)
        {
            if (n.Skipped || !n.Resolved)
            {
                continue;
            }

            var i = IndexAt(sections, n.T);
            totals[i]++;
            if (n.Hit)
            {
                hits[i]++;
            }
        }

        for (var i = 0; i < sections.Count; i++)
        {
            if (totals[i] == 0)
            {
                continue;
            }

            var end = i + 1 < sections.Count ? sections[i + 1].T : Math.Max(durationSec, sections[i].T);
            results.Add(new SectionResult(sections[i].Name, sections[i].T, end, hits[i], totals[i]));
        }

        return results;
    }

    /// <summary>The section to practice: the lowest accuracy among those with enough notes, or null when every one is clean.</summary>
    public static SectionResult? Weakest(IReadOnlyList<SectionResult> sections, double cleanAbove = 0.98) =>
        sections
            .Where(s => s.Total >= MinNotesForWeakest && s.Accuracy < cleanAbove)
            .OrderBy(s => s.Accuracy)
            .ThenBy(s => s.Start)
            .FirstOrDefault();

    /// <summary>The section a song time falls in (the first for times before it).</summary>
    public static int IndexAt(IReadOnlyList<Section> sections, double t)
    {
        var i = 0;
        while (i + 1 < sections.Count && t >= sections[i + 1].T - 1e-6)
        {
            i++;
        }

        return i;
    }

    /// <summary>"0:32", "12:05".</summary>
    public static string Clock(double sec)
    {
        var s = Math.Max(0, (int)Math.Floor(sec + 1e-6));
        return $"{s / 60}:{s % 60:00}";
    }
}
