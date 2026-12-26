using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Charts.Learn;

/// <summary>What the bass plays: when each note starts (recording time, attack latency already taken off), how sure it is, and its pitch (MIDI).</summary>
public sealed record BassLine(double[] Times, double[] Strengths, double[] Pitches)
{
    public static readonly BassLine None = new(Array.Empty<double>(), Array.Empty<double>(), Array.Empty<double>());
}

/// <summary>
/// The bass line from the mixed recording. The bass is nearly alone below 260 Hz, so its pitch can be followed there
/// (autocorrelation, every 12 ms), which the guitar's can't in a full mix. A note starts where the band gets louder, where
/// the pitch moves, or at an onset of the whole mix with a pitch under it; a sound with no pitch is the kick drum and is
/// left out. Placing notes and frets is then <see cref="ChartRules"/>'s job, as for the guitar. Scored with tools/eval
/// (<c>--bass</c>).
/// </summary>
public static class BassCharter
{
    private const double LowHz = 38, HighHz = 260;          // the band listened to
    private const double LowestHz = 40, HighestHz = 200;    // the notes looked for: a bass's open low E is 41 Hz
    private const int Decimate = 8, Hop = 32;               // 2756 Hz is plenty for this band; a frame is 11.6 ms
    private const double WindowSec = 0.075;
    private const double Clear = 0.5;                       // autocorrelation peak that counts as a pitch
    private const double MinPitched = 0.35;                 // share of a note's first frames that must have one, and the same one
    private const double Steady = 1;                        // semitones
    private const double MinRise = 0.05;                    // of the strongest rises, for an onset heard in the mix
    private const int NoteFrames = 8;

    /// <summary>Fewer notes than this on expert isn't a bass line.</summary>
    public const int FewestNotes = 40;

    /// <summary>
    /// Measured against hand-made bass parts: no chords, fewer holds than guitar (the low band rings on under everything),
    /// and lanes that keep to the same place in the line's range for longer. Two bars are the same riff more readily,
    /// because one pitch per note is all there is to compare.
    /// </summary>
    public static readonly ChartRules.PartStyle Style = new(Chords: false, LaneWindow: 32, HoldBeats: 0.75, SameRiff: 0.8);

    /// <summary>A pitch as the pitch-class profile the charting rules compare sounds by; one between two semitones counts as some of both.</summary>
    public static double[] PitchClass(double pitch)
    {
        var profile = new double[12];
        double low = Math.Floor(pitch), part = pitch - low;
        int c = (((int)low % 12) + 12) % 12;
        double norm = Math.Sqrt((1 - part) * (1 - part) + part * part);
        profile[c] = (1 - part) / norm;
        profile[(c + 1) % 12] = part / norm;
        return profile;
    }

    private sealed record Track(double[] Pitch, double[] Clarity, double[] Rise, double FrameSec);

    /// <param name="mixOnsets">Onsets of the whole mix, attack latency taken off.</param>
    public static BassLine Detect(double[] y, double sr, IReadOnlyList<double> mixOnsets, IReadOnlyList<double> mixStrengths, CancellationToken ct = default)
    {
        if (Follow(y, sr, ct) is not { } track)
        {
            return BassLine.None;
        }

        var own = OwnOnsets(track);
        var notes = new List<(double T, double Strength, double Pitch)>();
        var sorted = mixStrengths.OrderBy(s => s).ToArray();
        for (int i = 0; i < mixOnsets.Count; i++)
        {
            int f = (int)Math.Round(mixOnsets[i] / track.FrameSec);
            var (pitch, pitched) = PitchAfter(track, f);
            double rise = 0;
            for (int k = Math.Max(0, f - 3); k <= Math.Min(track.Rise.Length - 1, f + 3); k++)
            {
                rise = Math.Max(rise, track.Rise[k]);
            }

            if (pitched >= MinPitched && rise >= MinRise)
            {
                double rank = (double)NumpyCompat.SearchSortedLeft(sorted, mixStrengths[i]) / sorted.Length;
                notes.Add((mixOnsets[i], 0.5 * rank + 0.5 * rise * (0.5 + pitched / 2), pitch));
            }
        }

        var fromMix = notes.Select(n => n.T).ToArray();
        foreach (var (f, rise) in own)
        {
            double t = Math.Max(0, f * track.FrameSec - 0.004);
            int at = NumpyCompat.SearchSortedLeft(fromMix, t - 0.045);
            if (at < fromMix.Length && fromMix[at] < t + 0.045)
            {
                continue; // the mix heard it too
            }

            var (pitch, pitched) = PitchAfter(track, f);
            if (pitched >= MinPitched)
            {
                notes.Add((t, 0.5 * rise * (0.5 + pitched / 2), pitch));
            }
        }

        // One pitch from start to end is a tuned kick drum, not a bass.
        var pitches = notes.Select(n => n.Pitch).OrderBy(p => p).ToArray();
        if (pitches.Length == 0 || pitches.Count(p => Math.Abs(p - pitches[pitches.Length / 2]) < 0.7) > pitches.Length * 0.97)
        {
            return BassLine.None;
        }

        notes.Sort((a, b) => a.T.CompareTo(b.T));
        return new BassLine(notes.Select(n => n.T).ToArray(), notes.Select(n => n.Strength).ToArray(), notes.Select(n => n.Pitch).ToArray());
    }

    /// <summary>The low band's pitch, how clear it is, and how fast it gets louder (1 = as fast as this song's strongest), per frame.</summary>
    private static Track? Follow(double[] y, double sr, CancellationToken ct)
    {
        var band = DrumCharter.BandPass(y, sr, LowHz, HighHz);
        double rate = sr / Decimate;
        var x = new double[band.Length / Decimate];
        for (int i = 0; i < x.Length; i++)
        {
            x[i] = band[i * Decimate];
        }

        int frames = x.Length / Hop, window = (int)(WindowSec * rate);
        int shortest = (int)(rate / HighestHz), longest = (int)(rate / LowestHz);
        if (frames < 32)
        {
            return null;
        }

        var pitch = new double[frames];
        var clarity = new double[frames];
        Parallel.For(0, frames, new ParallelOptions { CancellationToken = ct }, () => new double[longest + 2], (f, _, match) =>
        {
            int a = f * Hop;
            if (a + window + longest + 1 >= x.Length)
            {
                return match;
            }

            double here = 0, there = 0;
            for (int k = 0; k < window; k++)
            {
                here += x[a + k] * x[a + k];
                there += x[a + shortest - 1 + k] * x[a + shortest - 1 + k];
            }

            double best = 0;
            for (int lag = shortest - 1; lag <= longest + 1; lag++)
            {
                double sum = 0;
                for (int k = 0; k < window; k++)
                {
                    sum += x[a + k] * x[a + lag + k];
                }

                match[lag] = sum / Math.Sqrt(here * there + 1e-12);
                there = Math.Max(0, there + x[a + lag + window] * x[a + lag + window] - x[a + lag] * x[a + lag]);
                best = lag >= shortest && lag <= longest ? Math.Max(best, match[lag]) : best;
            }

            // The shortest period that fits nearly as well as the best: twice the period always fits too.
            for (int lag = shortest; lag <= longest; lag++)
            {
                if (match[lag] >= best * 0.9 && match[lag] >= match[lag - 1] && match[lag] >= match[lag + 1])
                {
                    double bend = match[lag - 1] - 2 * match[lag] + match[lag + 1];
                    double shift = Math.Abs(bend) > 1e-9 ? 0.5 * (match[lag - 1] - match[lag + 1]) / bend : 0;
                    pitch[f] = 69 + 12 * Math.Log2(rate / (lag + shift) / 440);
                    clarity[f] = match[lag];
                    break;
                }
            }

            return match;
        }, _ => { });

        var level = new double[frames];
        for (int f = 0; f < frames; f++)
        {
            double sum = 0;
            for (int k = 0; k < Hop; k++)
            {
                sum += x[f * Hop + k] * x[f * Hop + k];
            }

            level[f] = Math.Log10(sum / Hop + 1e-9);
        }

        var rise = new double[frames];
        for (int f = 2; f < frames; f++)
        {
            rise[f] = Math.Max(0, (level[f] + level[Math.Min(f + 1, frames - 1)] - level[f - 1] - level[f - 2]) / 2);
        }

        var rises = rise.Where(v => v > 0).OrderBy(v => v).ToArray();
        if (rises.Length < 8)
        {
            return null;
        }

        double top = rises[(int)(rises.Length * 0.99)];
        for (int f = 0; f < frames; f++)
        {
            rise[f] = Math.Min(1, rise[f] / top);
        }

        return new Track(pitch, clarity, rise, Hop / rate);
    }

    /// <summary>Notes heard in the band itself, by frame: where it gets louder, and where a steady pitch moves without that (a slide or a hammer-on).</summary>
    private static SortedDictionary<int, double> OwnOnsets(Track track)
    {
        var found = new SortedDictionary<int, double>();
        foreach (int f in Spectral.PeakPickGreedy(track.Rise, 2, 2, 8, 8, 0.12, 6))
        {
            found[f] = track.Rise[f];
        }

        for (int f = 8; f < track.Pitch.Length - 10; f++)
        {
            var (before, sureBefore) = PitchIn(track, f - 7, 6);
            var (after, sureAfter) = PitchIn(track, f + 1, 7);
            double move = Math.Abs(after - before);
            if (!(sureBefore > 0.8 && sureAfter > 0.8 && move > 0.8 && move < 11.2)) // an octave is more often a wrong reading than a move
            {
                continue;
            }

            if (Enumerable.Range(f - 7, 16).Any(found.ContainsKey))
            {
                continue;
            }

            int at = Enumerable.Range(f - 4, 10).FirstOrDefault(k => Math.Abs(track.Pitch[k] - after) < 0.6, f);
            found[at] = 0.35;
            f += 6;
        }

        return found;
    }

    private static (double Pitch, double Sure) PitchAfter(Track track, int f) => PitchIn(track, f + 1, NoteFrames);

    /// <summary>The middle pitch of some frames, and the share of them that hold it.</summary>
    private static (double Pitch, double Sure) PitchIn(Track track, int from, int count)
    {
        Span<double> heard = stackalloc double[count];
        int n = 0;
        for (int k = Math.Max(0, from); k < Math.Min(track.Pitch.Length, from + count); k++)
        {
            if (track.Clarity[k] >= Clear)
            {
                heard[n++] = track.Pitch[k];
            }
        }

        if (n == 0)
        {
            return (double.NaN, 0);
        }

        heard = heard[..n];
        heard.Sort();
        double middle = heard[n / 2];
        int steady = 0;
        foreach (double p in heard)
        {
            steady += Math.Abs(p - middle) < Steady ? 1 : 0; // a kick's pitch falls all the way through
        }

        return (middle, (double)steady / count);
    }
}
