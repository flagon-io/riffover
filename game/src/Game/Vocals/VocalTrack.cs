using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game.Vocals;

/// <summary>One note on the vocal track: where it sits (0-1 across and up), and how it's going.</summary>
/// <param name="X0">Its start across the track, 0 at the left edge (it can run off either side).</param>
/// <param name="X1">Its end.</param>
/// <param name="Y">Its pitch, 0 at the bottom of the track, 1 at the top.</param>
/// <param name="FromY">A slide's start pitch (the note before it), else <paramref name="Y"/>.</param>
/// <param name="Fill">The share of it sung in tune so far, 0-1.</param>
public readonly record struct VocalTrackNote(int Index, double X0, double X1, double Y, double FromY, bool Spoken, bool Slide, double Fill, NoteMark Mark);

/// <summary>A syllable of a lyric line: what to show, whether it runs into the next, and whether it's sung yet.</summary>
public readonly record struct VocalSyllable(string Text, bool JoinsNext, VocalSyllableState State);

public enum VocalSyllableState
{
    Upcoming,
    Singing,
    Sung,
}

/// <summary>Everything the vocal track draws at one moment (<see cref="VocalTrack.At"/>).</summary>
public sealed class VocalTrackView
{
    /// <summary>Where "now" is across the track: notes reach it as they're due.</summary>
    public double NowX { get; init; }

    /// <summary>The pitch range shown, bottom and top, as MIDI notes.</summary>
    public double Low { get; init; }
    public double High { get; init; }

    public List<VocalTrackNote> Notes { get; } = new();

    /// <summary>The song's other vocal lines in view (harmonies around the line being sung), drawn faintly as a guide.</summary>
    public List<VocalTrackNote> Guides { get; } = new();

    /// <summary>For each of <see cref="Guides"/>, which of the lines passed in it's from (another singer may be on it).</summary>
    public List<int> GuideOf { get; } = new();

    /// <summary>Phrase ends in view, across the track (a faint line marks each).</summary>
    public List<double> PhraseEnds { get; } = new();

    /// <summary>The line being sung (or the next one, between lines), and the one after it.</summary>
    public List<VocalSyllable> Line { get; } = new();
    public string NextLine { get; init; } = "";

    /// <summary>The sung pitch, 0-1 up the track, moved by octaves to sit nearest the note due now; null when not singing.</summary>
    public double? CursorY { get; init; }

    /// <summary>How close the sung pitch is to the note due now: 1 dead on, 0 a semitone or more past the tolerance; null with no note due.</summary>
    public double? CursorOnPitch { get; init; }

    /// <summary>The phrase being sung, filled 0-1 (its live meter), or null between phrases.</summary>
    public double? PhraseFill { get; init; }
}

/// <summary>
/// Lays out the vocal track: a strip that scrolls right to left with the song, notes as bars at
/// their pitch (spoken ones marked apart, slides joined to the note before), "now" a fifth of the
/// way in, the lyric line under it with sung syllables lit, and the singer's pitch as a cursor at
/// "now". The pitch range follows the line being sung and the next one (at least an octave and a
/// half, so a line never fills the strip edge to edge). Engine-free: the HUD draws what this says.
/// </summary>
public static class VocalTrack
{
    /// <summary>Seconds shown ahead of "now" and behind it.</summary>
    public const double Ahead = 4.0, Behind = 1.0;

    public const double MinSpan = 18;

    public static double NowX => Behind / (Ahead + Behind);

    /// <param name="guides">The song's other vocal lines, shown faintly around this one; they don't move the pitch range.</param>
    public static VocalTrackView At(VocalPart part, double now, VocalJudge? judge = null, IReadOnlyList<VocalPart>? guides = null)
    {
        var notes = part.Notes;
        var from = now - Behind;
        var to = now + Ahead;
        var span = Ahead + Behind;

        // The line due: the phrase holding "now", else the next to start.
        var phrases = Phrases(part);
        var current = phrases.FindIndex(p => p.End + 0.15 >= now);
        var line = current >= 0 ? phrases[current] : default;
        var next = current >= 0 && current + 1 < phrases.Count ? phrases[current + 1] : default;

        // Pitch range: the sung notes of this line and the next (or what's in view when there are none).
        var ranged = notes.Where(n => !n.Spoken && ((current >= 0 && Inside(n, line)) || (next.Notes != null && Inside(n, next)))).Select(n => (double)n.Pitch).ToList();
        if (ranged.Count == 0)
        {
            ranged = notes.Where(n => !n.Spoken && n.T + n.Len >= from && n.T <= to).Select(n => (double)n.Pitch).ToList();
        }

        if (ranged.Count == 0 && guides != null)
        {
            // A harmony resting while the others sing: frame the lines around it, so the guides sit where they belong.
            ranged = guides.Where(g => !ReferenceEquals(g, part)).SelectMany(g => g.Notes)
                .Where(n => !n.Spoken && n.T + n.Len >= from && n.T <= to).Select(n => (double)n.Pitch).ToList();
        }

        var lo = ranged.Count > 0 ? ranged.Min() : 55;
        var hi = ranged.Count > 0 ? ranged.Max() : 67;
        var mid = (lo + hi) / 2;
        var half = Math.Max(MinSpan, hi - lo + 6) / 2;
        var low = mid - half;
        var high = mid + half;
        double Y(double pitch) => Math.Clamp((pitch - low) / (high - low), 0, 1);

        var view = new VocalTrackView
        {
            NowX = NowX,
            Low = low,
            High = high,
            NextLine = next.Notes != null ? Text(part, next) : "",
            PhraseFill = judge?.CurrentPhrase is { } p ? judge.Fill(p) : null,
            CursorY = Cursor(judge, part, now, Y, out var onPitch),
            CursorOnPitch = onPitch,
        };

        for (var i = 0; i < notes.Count; i++)
        {
            var n = notes[i];
            if (n.T + n.Len < from || n.T > to)
            {
                continue;
            }

            var y = n.Spoken ? 0.5 : Y(n.Pitch);
            var fromY = n.Slide && i > 0 && !notes[i - 1].Spoken ? Y(notes[i - 1].Pitch) : y;
            view.Notes.Add(new VocalTrackNote(i, (n.T - from) / span, (n.T + n.Len - from) / span, y, fromY, n.Spoken, n.Slide,
                judge?.NoteFill(i) ?? 0, judge?.Mark(i) ?? NoteMark.Pending));
        }

        for (var gi = 0; gi < (guides?.Count ?? 0); gi++)
        {
            var g = guides![gi];
            if (ReferenceEquals(g, part))
            {
                continue;
            }

            for (var i = 0; i < g.Notes.Count; i++)
            {
                var n = g.Notes[i];
                if (n.Spoken || n.T + n.Len < from || n.T > to)
                {
                    continue;
                }

                var y = (n.Pitch - low) / (high - low);
                if (y < -0.05 || y > 1.05)
                {
                    continue; // off the strip: a guide doesn't stretch the range to fit
                }

                var fromY = n.Slide && i > 0 && !g.Notes[i - 1].Spoken ? Y(g.Notes[i - 1].Pitch) : Y(n.Pitch);
                view.Guides.Add(new VocalTrackNote(i, (n.T - from) / span, (n.T + n.Len - from) / span, Y(n.Pitch), fromY, false, n.Slide, 0, NoteMark.Pending));
                view.GuideOf.Add(gi);
            }
        }

        foreach (var ph in phrases)
        {
            if (ph.End >= from && ph.End <= to)
            {
                view.PhraseEnds.Add((ph.End - from) / span);
            }
        }

        if (current >= 0)
        {
            foreach (var i in line.Notes)
            {
                var n = notes[i];
                if (n.Slide)
                {
                    continue; // a slide carries the syllable before it on
                }

                // A syllable is being sung through its slides too.
                var end = n.T + n.Len;
                for (var k = i + 1; k < notes.Count && notes[k].Slide; k++)
                {
                    end = notes[k].T + notes[k].Len;
                }

                var state = now >= end ? VocalSyllableState.Sung : now >= n.T ? VocalSyllableState.Singing : VocalSyllableState.Upcoming;
                view.Line.Add(new VocalSyllable(n.Display, n.JoinsNext, state));
            }
        }

        return view;
    }

    /// <summary>A phrase's lyric as one line: syllables joined where the chart joins them.</summary>
    public static string Text(VocalPart part, (double Start, double End, List<int> Notes) phrase)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var i in phrase.Notes)
        {
            var n = part.Notes[i];
            if (n.Slide)
            {
                continue;
            }

            sb.Append(n.Display);
            if (!n.JoinsNext)
            {
                sb.Append(' ');
            }
        }

        return sb.ToString().Trim();
    }

    private static bool Inside(VocalNote n, (double Start, double End, List<int> Notes) phrase) => n.T >= phrase.Start - 1e-6 && n.T < phrase.End;

    /// <summary>The part's lyric lines (its phrases, or runs split at long rests), each with its notes.</summary>
    public static List<(double Start, double End, List<int> Notes)> Phrases(VocalPart part) => LinesOf.GetValue(part, p =>
    {
        var judge = new VocalJudge();
        judge.Load(p, Difficulty.Expert);
        return judge.Phrases.Select(x => (x.Start, x.End, x.Notes.ToList())).ToList();
    });

    /// <summary>Each part's lines, worked out once (a part's notes don't change while it's sung).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<VocalPart, List<(double Start, double End, List<int> Notes)>> LinesOf = new();

    private static double? Cursor(VocalJudge? judge, VocalPart part, double now, Func<double, double> y, out double? onPitch)
    {
        onPitch = null;
        if (judge?.LastReading is not { Voiced: true } r || now - r.T > 0.15)
        {
            return null;
        }

        // Show it in the octave nearest the note due now (or the last one before it), as the judge forgives octaves.
        var notes = part.Notes;
        var due = -1;
        for (var i = 0; i < notes.Count && notes[i].T - VocalJudge.NoteGrace <= now; i++)
        {
            if (!notes[i].Spoken)
            {
                due = i;
            }
        }

        var sung = r.Midi;
        if (due >= 0)
        {
            var target = judge.TargetAt(due, Math.Clamp(now, notes[due].T, notes[due].T + notes[due].Len));
            sung -= 12 * Math.Round((sung - target) / 12);
            if (now <= notes[due].T + notes[due].Len + VocalJudge.NoteGrace)
            {
                onPitch = judge.PitchCredit(r.Midi, target);
            }
        }

        return y(sung);
    }
}
