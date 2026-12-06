using System;
using System.Collections.Generic;

namespace Riffover.Game;

/// <summary>
/// Settings → AUTO SURGE (off by default): turns a player's Surge on for them once it's ready, for
/// players who can't tilt or press Select. Good enough, not perfect: it picks the start of the
/// busiest stretch coming up, so Surge doesn't drain over a gap, and never sits on a ready meter.
///   - Ready, it looks <see cref="LookAhead"/> s ahead and scores each upcoming note as a start by
///     how many notes follow within <see cref="Window"/> s. It fires just before the next note when
///     that note starts the busiest stretch (or nearly: <see cref="GoodEnough"/> of the best), and
///     that stretch isn't thin (at least <see cref="MinNotes"/> notes).
///   - It never waits more than <see cref="MaxWait"/> s of song time after Surge got ready, nor with
///     the meter full: then it fires on the next note.
///   - Drums: Surge goes on by hitting a fill's last note. With one coming within
///     <see cref="MaxWait"/> s it waits for that note, and if the player didn't turn Surge on with
///     it, fires just after it (<see cref="FillGrace"/>), the fill's moment.
///   - Never with no notes left, inside a big rock ending, or (the caller's job) outside play:
///     the count-in, a pause.
/// One per player: each highway's Surge is its own. Firing goes through the same path as Select or
/// tilt (Main's TryActivateSurge), so the replay records an ordinary activation.
/// </summary>
public sealed class AutoSurge
{
    public const double LookAhead = 4.0;
    public const double Window = 1.5;
    public const double MaxWait = 8.0;
    public const double Lead = 0.12;      // fire this long before the note it starts on
    public const double FillGrace = 0.1;
    public const int MinNotes = 4;
    public const double GoodEnough = 0.85;

    private double _readySince = double.NaN;
    private readonly List<double> _times = new();

    /// <summary>
    /// Each frame of play for this player: true when Surge should go on now. <paramref name="now"/>
    /// is song time (it stops while paused, so a pause doesn't count as waiting).
    /// </summary>
    public bool Tick(Judge judge, double now)
    {
        if (!judge.SurgeReady)
        {
            _readySince = double.NaN;
            return false;
        }

        if (double.IsNaN(_readySince) || now < _readySince)
        {
            _readySince = now; // just got ready (or the song was rewound)
        }

        if (judge.InEnding(now))
        {
            return false;
        }

        // The notes still to come within reach: chord starts (a chord counts once), and the next fill's last note.
        _times.Clear();
        double? fill = null;
        foreach (var n in judge.Notes)
        {
            if (n.Skipped || n.T < now - (n.Activation ? FillGrace + 0.4 : 0.05))
            {
                continue;
            }

            if (n.T > now + MaxWait)
            {
                break;
            }

            if (n.Activation && fill == null)
            {
                fill = n.T;
            }

            if (n.T >= now && !judge.InEnding(n.T) && (_times.Count == 0 || n.T - _times[^1] > 0.02))
            {
                _times.Add(n.T);
            }
        }

        if (fill is { } f)
        {
            return now >= f + FillGrace; // the fill's moment, if hitting its last note didn't already do it
        }

        return Decide(now, now - _readySince, judge.SurgeMeter, _times);
    }

    /// <summary>
    /// The choice itself: <paramref name="upcoming"/> are the note (chord) times from now on, sorted;
    /// <paramref name="waited"/> is how long Surge has been ready.
    /// </summary>
    public static bool Decide(double now, double waited, float meter, IReadOnlyList<double> upcoming)
    {
        if (upcoming.Count == 0)
        {
            return false; // nothing left to play
        }

        var next = upcoming[0];
        if (next - now > Lead)
        {
            return false; // fire on a note, never into a gap
        }

        if (meter >= 0.999f || waited >= MaxWait)
        {
            return true; // don't sit on it
        }

        var here = Busy(upcoming, 0);
        var best = here;
        for (var i = 1; i < upcoming.Count && upcoming[i] <= now + LookAhead; i++)
        {
            best = Math.Max(best, Busy(upcoming, i));
        }

        return here >= MinNotes && here >= best * GoodEnough;
    }

    /// <summary>How many notes start within <see cref="Window"/> of note <paramref name="i"/>, it included.</summary>
    private static int Busy(IReadOnlyList<double> times, int i)
    {
        var count = 0;
        for (var j = i; j < times.Count && times[j] < times[i] + Window; j++)
        {
            count++;
        }

        return count;
    }
}
