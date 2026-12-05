using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Charts;

/// <summary>
/// Places Surge phrases (the community's star power) on a part that has none of its own: what
/// Riffover's charter writes into a learned song, and what a chart without star power gets. A
/// chart's own phrases always win; this is never mixed with them.
///
/// Phrases go where a charter would put them, never on a timer:
/// - At the song's turns: section changes (the chart's sections, else where the playing changes:
///   how busy it is, or a gap), and where the song goes 12 bars without one, the start of 8-bar groups.
/// - The phrase is the bars leading into the turn, so filling it sets up the next section, or the
///   opening bars of a section when its lead-in is too sparse. It's whole bars, about five seconds
///   (one to four bars), stretched to take in a sustain that starts at its end, so whammy matters.
/// - Choruses, solos and riffs (by section name), and the busiest stretches, are preferred.
/// - About one every 25 seconds of playing, at least six bars apart, none in the first four bars,
///   each with at least four chords.
///
/// Deterministic, and the same phrases for every difficulty of a part (planned on its hardest),
/// like star power in a notes.mid.
/// </summary>
public static class SurgePlanner
{
    private const double TargetPhraseSec = 5.0;
    private const double SecondsPerPhrase = 25.0;
    private const int MinChords = 4;
    private const int MinGapBars = 6;
    private const int QuietOpeningBars = 4;
    private const double ChordEpsilon = 0.012;

    private sealed record Chord(double T, double Len);

    private sealed record Candidate(double Start, double End, double Score, bool LeadIn);

    /// <summary>Surge phrases for a part (the same for every difficulty).</summary>
    public static List<Phrase> Plan(Chart chart, Instrument instrument)
    {
        var hardest = Enum.GetValues<Difficulty>().Reverse().Select(d => chart.NotesFor(instrument, d)).FirstOrDefault(n => n.Count > 0);
        if (hardest == null)
        {
            return new List<Phrase>();
        }

        return Plan(hardest, chart.BarLines(), chart.Sections, chart.BeatLengthAt);
    }

    /// <summary>Surge phrases for notes, given the bar lines, the sections (if any) and seconds per beat.</summary>
    public static List<Phrase> Plan(IReadOnlyList<Note> notes, IReadOnlyList<double> barLines, IReadOnlyList<Section>? sections, Func<double, double> beatLengthAt)
    {
        var chords = Chords(notes);
        if (chords.Count < MinChords)
        {
            return new List<Phrase>();
        }

        var first = chords[0].T;
        var last = chords[^1].T;
        var bars = Bars(barLines, first, last, beatLengthAt);
        if (bars.Count < 3)
        {
            return new List<Phrase>();
        }

        // Chords per bar, and the bar each chord falls in.
        var perBar = new int[bars.Count - 1];
        foreach (var c in chords)
        {
            var k = BarOf(bars, c.T);
            if (k >= 0 && k < perBar.Length)
            {
                perBar[k]++;
            }
        }

        var firstBar = Math.Max(0, BarOf(bars, first));
        var turns = Turns(bars, perBar, sections, firstBar);
        var mean = perBar.Skip(firstBar).DefaultIfEmpty(0).Average();
        var candidates = new List<Candidate>();
        foreach (var (bar, strength, name) in turns)
        {
            var barLen = bars[Math.Min(bar, bars.Count - 2) + 1] - bars[Math.Min(bar, bars.Count - 2)];
            var n = Math.Clamp((int)Math.Round(TargetPhraseSec / Math.Max(0.3, barLen)), 1, 4);
            var big = Named(name) ? 0.4 : 0;
            var busyAfter = Busy(perBar, bar, n, mean);

            // The lead-in to the turn, then the turn's own opening bars.
            foreach (var (from, leadIn) in new[] { (bar - n, true), (bar, false) })
            {
                if (from < firstBar + QuietOpeningBars || from + n >= bars.Count)
                {
                    continue;
                }

                var start = bars[from];
                var end = bars[from + n];
                var inside = chords.Count(c => c.T >= start - 0.0005 && c.T < end - 0.0005);
                if (inside < MinChords)
                {
                    continue;
                }

                // End on a sustain where one starts in the phrase's last beat or just after it.
                var beat = beatLengthAt(end);
                var held = chords.LastOrDefault(c => c.T >= end - beat && c.T < end + beat * 0.5 && c.Len >= beat * 0.9);
                var whammy = held != null ? 0.25 : 0;
                if (held != null && held.T >= end - 0.0005)
                {
                    end = held.T + 0.01;
                }

                var busy = leadIn ? busyAfter : Busy(perBar, from, n, mean);
                candidates.Add(new Candidate(start, end, strength + big + busy + whammy + (leadIn ? 0.1 : 0), leadIn));
            }
        }

        var target = Math.Clamp((int)Math.Round((last - first) / SecondsPerPhrase), 1, 12);
        var minGap = MinGapBars * (bars[^1] - bars[0]) / (bars.Count - 1);
        var chosen = new List<Candidate>();
        foreach (var c in candidates.OrderByDescending(c => c.Score).ThenBy(c => c.Start))
        {
            if (chosen.Count >= target)
            {
                break;
            }

            if (chosen.All(o => c.Start >= o.End + minGap || c.End + minGap <= o.Start))
            {
                chosen.Add(c);
            }
        }

        return chosen.OrderBy(c => c.Start).Select(c => new Phrase { T = Math.Round(c.Start, 4), Len = Math.Round(c.End - c.Start, 4) }).ToList();
    }

    private static List<Chord> Chords(IReadOnlyList<Note> notes)
    {
        var chords = new List<Chord>();
        foreach (var n in notes.OrderBy(n => n.T))
        {
            if (chords.Count > 0 && n.T - chords[^1].T <= ChordEpsilon)
            {
                chords[^1] = chords[^1] with { Len = Math.Max(chords[^1].Len, n.Len) };
            }
            else
            {
                chords.Add(new Chord(n.T, n.Len));
            }
        }

        return chords;
    }

    /// <summary>Bar lines covering the notes; every four beats when the chart has none.</summary>
    private static List<double> Bars(IReadOnlyList<double> barLines, double first, double last, Func<double, double> beatLengthAt)
    {
        var bars = barLines.Where(b => b <= last + 0.001).ToList();
        if (bars.Count >= 2 && bars[0] <= first + 0.001)
        {
            var end = bars[^1] + (bars[^1] - bars[^2]);
            bars.Add(end);
            return bars;
        }

        bars.Clear();
        for (var t = first; t <= last + 4 * beatLengthAt(last) && bars.Count < 5000; t += 4 * beatLengthAt(t))
        {
            bars.Add(t);
        }

        return bars;
    }

    private static int BarOf(List<double> bars, double t)
    {
        var i = bars.BinarySearch(t + 0.0005);
        return (i >= 0 ? i : ~i) - 1;
    }

    /// <summary>
    /// The song's turns, as (bar, strength, section name): the chart's sections when it has
    /// them; else bars where the playing changes (a gap, or a jump in how busy it is) at 4-bar
    /// boundaries; and the start of every 8-bar group as a weak fallback.
    /// </summary>
    private static List<(int Bar, double Strength, string Name)> Turns(List<double> bars, int[] perBar, IReadOnlyList<Section>? sections, int firstBar)
    {
        var turns = new Dictionary<int, (double Strength, string Name)>();
        void Add(int bar, double strength, string name)
        {
            if (bar <= firstBar || bar >= perBar.Length)
            {
                return;
            }

            if (!turns.TryGetValue(bar, out var had) || had.Strength < strength)
            {
                turns[bar] = (strength, name.Length > 0 ? name : had.Name ?? "");
            }
        }

        foreach (var s in sections ?? Array.Empty<Section>())
        {
            var k = BarOf(bars, s.T);
            if (k >= 0 && k + 1 < bars.Count && bars[k + 1] - s.T < s.T - bars[k])
            {
                k++; // nearer the next bar line
            }

            Add(k, 1.0, s.Name);
        }

        if (sections is not { Count: > 0 })
        {
            for (var k = firstBar + 4; k + 4 <= perBar.Length; k += 4)
            {
                double before = perBar.Skip(k - 4).Take(4).Sum(), after = perBar.Skip(k).Take(4).Sum();
                var gap = perBar[k - 1] == 0 && after > 0;
                var change = Math.Abs(after - before) / Math.Max(1, Math.Max(after, before));
                if (gap || change >= 0.35)
                {
                    Add(k, gap ? 0.9 : 0.5 + change * 0.5, "");
                }
            }
        }

        // 8-bar groups, only where the song has no turn of its own for a while.
        var found = turns.Keys.ToList();
        for (var k = firstBar + 8; k < perBar.Length; k += 8)
        {
            if (found.All(t => Math.Abs(t - k) >= 12))
            {
                Add(k, 0.3, "");
            }
        }

        return turns.OrderBy(t => t.Key).Select(t => (t.Key, t.Value.Strength, t.Value.Name)).ToList();
    }

    /// <summary>Choruses, solos, riffs, drops and the like: where a charter puts star power first.</summary>
    private static bool Named(string name)
    {
        var n = name.ToLowerInvariant();
        return new[] { "chorus", "solo", "riff", "drop", "breakdown", "outro", "climax", "hook" }.Any(n.Contains);
    }

    /// <summary>How much busier than the song's average the <paramref name="n"/> bars from <paramref name="from"/> are, as a small bonus.</summary>
    private static double Busy(int[] perBar, int from, int n, double mean)
    {
        if (mean <= 0 || from < 0)
        {
            return 0;
        }

        var span = perBar.Skip(from).Take(n).DefaultIfEmpty(0).Average();
        return Math.Clamp((span / mean - 1) * 0.3, -0.2, 0.3);
    }
}
