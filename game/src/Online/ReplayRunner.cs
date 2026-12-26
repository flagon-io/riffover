using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Online;

/// <summary>What re-judging a replay gives: the numbers the server stores (it never takes the client's).</summary>
public sealed record ReplayResult
{
    public int Score { get; init; }
    public int Hits { get; init; }
    public int Misses { get; init; }
    public int Perfects { get; init; }
    public int Overstrums { get; init; }
    public int MaxStreak { get; init; }

    /// <summary>Notes that counted (not skipped before the playable start).</summary>
    public int Playable { get; init; }

    /// <summary>Every note in the chart's part.</summary>
    public int Notes { get; init; }

    /// <summary>Hits / (hits + misses), as the game shows it.</summary>
    public double Accuracy { get; init; }

    /// <summary>Every counted note hit, nothing missed, no overstrums.</summary>
    public bool FullCombo { get; init; }

    /// <summary>
    /// Presses that played nothing: taps (tap mode, drums) that hit no note, which the judge doesn't punish.
    /// Strum mode's extra strums are overstrums. A skill signal, and one of the things reviewers look at.
    /// </summary>
    public int GhostInputs { get; init; }

    public int SurgeActivations { get; init; }
    public int SurgePhrases { get; init; }

    /// <summary>Every playable note was hit or missed by the end (the run reached the end of the chart).</summary>
    public bool Resolved { get; init; }

    /// <summary>Timing of each strummed or tapped hit, in seconds (positive = late), for the plausibility checks.</summary>
    public IReadOnlyList<double> Offsets { get; init; } = Array.Empty<double>();
}

/// <summary>
/// Re-judges a replay with the real judge, deterministically: inputs in order, with the judge's Update
/// on a fixed 120 Hz song-time grid (ticks at k/120 s run before any input at or after them), then up to
/// the replay's end. The website's TypeScript port (web/lib/scores/replay.ts) follows these exact steps;
/// tools/fixtures/judge-replays.json pins both to the same results. The live game's own score can differ
/// by a few sustain points (it updates per frame), which is why the server's number is the one kept.
/// </summary>
public static class ReplayRunner
{
    public const int TickHz = 120;

    /// <summary>One input into a judge, as the game made it. False for a tap that played nothing.</summary>
    public static bool Apply(Judge judge, ReplayInput e, bool[] held)
    {
        var t = e.T / 1e6;
        var before = judge.Hits;
        void SetHeld(int mask)
        {
            for (var i = 0; i < held.Length; i++)
            {
                held[i] = (mask >> i & 1) == 1;
            }
        }

        switch (e.Kind)
        {
            case ReplayEvent.Strum:
                SetHeld(e.A);
                judge.Strum(t, (bool[])held.Clone());
                break;
            case ReplayEvent.Frets:
                SetHeld(e.A);
                judge.FretsChanged(t, (bool[])held.Clone());
                break;
            case ReplayEvent.Tap:
                SetHeld(e.B);
                judge.Tap(t, e.A);
                return judge.Hits != before;
            case ReplayEvent.TapOpen:
                SetHeld(e.A);
                judge.TapOpen(t);
                return judge.Hits != before;
            case ReplayEvent.Held:
                SetHeld(e.A);
                break;
            case ReplayEvent.Whammy:
                judge.Whammy = e.A != 0;
                break;
            case ReplayEvent.Surge:
                judge.ActivateSurge();
                break;
        }

        return true;
    }

    /// <param name="scored">Told the score each time it changes, with the song time (for a <see cref="GhostRun"/>).</param>
    public static ReplayResult Run(Replay replay, Action<double, int>? scored = null)
    {
        var chart = replay.Chart.ToChart();
        var judge = new Judge();
        judge.SetLeniency(replay.Leniency, Chart.TryParseDifficulty(replay.Chart.Difficulty, out var d) ? d : Difficulty.Expert, replay.Chart.IsDrums);
        var notes = chart.Parts[replay.Chart.Instrument][replay.Chart.Difficulty];
        var surge = chart.Surge![replay.Chart.Instrument][replay.Chart.Difficulty];
        var playableFrom = replay.PlayableFrom / 1e6;
        judge.Load(notes, playableFrom, chart.BeatLengthAt, hopos: !replay.Chart.IsDrums, chart.HopoThreshold, surge);
        // In the order Main.LoadJudge calls them.
        judge.UseLanes(replay.Chart.LaneMarkers(), trillsAsTaps: !replay.Chart.IsDrums);
        judge.UseSolos(replay.Chart.SoloPhrases());
        if (replay.Chart.IsDrums)
        {
            judge.UseFills(replay.Chart.FillPhrases());
        }

        judge.UseBigRockEnding(replay.Chart.EndingPhrase());

        var offsets = new List<double>();
        var surgePhrases = 0;
        judge.Judged += j =>
        {
            if (j.Kind is JudgementKind.Perfect or JudgementKind.Good && !j.Hopo)
            {
                offsets.Add(j.OffsetSec);
            }
        };
        judge.SurgePhraseCompleted += () => surgePhrases++;
        var activations = 0;
        judge.SurgeChanged += on => activations += on ? 1 : 0; // the player's, and a drum fill's

        var held = new bool[5];
        var ghosts = 0;
        var last = 0;
        var start = replay.Events.Count > 0 ? Math.Min(playableFrom, replay.Events[0].T / 1e6) : playableFrom;
        var end = replay.EndedAt / 1e6;
        var prev = start;
        var k = (long)Math.Ceiling(start * TickHz);

        void AdvanceTo(double t)
        {
            while (true)
            {
                var tick = k / (double)TickHz;
                if (tick > t)
                {
                    return;
                }

                if (tick > prev)
                {
                    judge.Update(tick, tick - prev, held);
                    prev = tick;
                    Note(tick);
                }

                k++;
            }
        }

        void Note(double t)
        {
            if (judge.Score != last)
            {
                last = judge.Score;
                scored?.Invoke(t, last);
            }
        }

        foreach (var e in replay.Events)
        {
            var t = e.T / 1e6;
            AdvanceTo(t);
            ghosts += Apply(judge, e, held) ? 0 : 1;
            Note(t);
        }

        AdvanceTo(end);
        if (end > prev)
        {
            judge.Update(end, end - prev, held);
            Note(end);
        }

        var playable = judge.Notes.Where(n => !n.Skipped).ToList();
        return new ReplayResult
        {
            Score = judge.Score,
            Hits = judge.Hits,
            Misses = judge.Misses,
            Perfects = judge.Perfects,
            Overstrums = judge.Overstrums,
            MaxStreak = judge.MaxStreak,
            Playable = judge.Playable,
            Notes = judge.Notes.Count,
            Accuracy = judge.Accuracy,
            FullCombo = judge.Playable > 0 && judge.Misses == 0 && judge.Overstrums == 0 && judge.Hits == judge.Playable,
            GhostInputs = ghosts,
            SurgeActivations = activations,
            SurgePhrases = surgePhrases,
            Resolved = playable.TrueForAll(n => n.Resolved),
            Offsets = offsets,
        };
    }
}
