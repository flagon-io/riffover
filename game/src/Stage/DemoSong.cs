using System;
using System.Collections.Generic;

namespace Riffover.Stage;

/// <summary>
/// The website's decorative "song" (web/components/stage/chart.ts + song.ts): a deterministic,
/// looping procedural chart that plays itself. Drives the stage on menus so it's always alive.
/// </summary>
public sealed class DemoSong
{
    public const double Bpm = 126;
    public const double Beat = 60.0 / Bpm;
    private const int LoopBeats = 32;
    public const double Loop = LoopBeats * Beat;

    /// <summary>A demo note. Open notes sit on the centre lane; the later notes of a fast run are HOPOs (white-hot caps), as on the website (chart.ts); the demo has no taps.</summary>
    public readonly record struct DemoNote(double T, int Lane, double Len, bool Open = false, bool Hopo = false);

    public static readonly IReadOnlyList<DemoNote> Chart = BuildChart(7);

    public double Time { get; private set; }

    /// <summary>0..1 within the current beat, 0 on the beat.</summary>
    public double BeatPhase => (Time / Beat) % 1.0;

    public event Action<int>? Hit;

    /// <summary>An open note was played.</summary>
    public event Action? HitOpen;

    private readonly double[] _holdUntil = new double[5];

    public DemoSong(double startAt = 0) => Time = startAt;

    /// <summary>
    /// The meters the demo shows on the highway's rails at a time, on a two-loop cycle (64 beats), the
    /// same as the website's (song.ts, demoMeters): Surge charges a quarter at a time from completed
    /// phrases, tops up with the whammy, turns on and drains at the game's rate; the crowd swells and dips.
    /// </summary>
    public static (float Crowd, float Surge, bool SurgeOn) Meters(double t)
    {
        var b = ((t / Beat) % 64 + 64) % 64;
        var crowd = (float)(0.62 + 0.28 * Math.Sin(b / 64 * Math.Tau + 1.2));
        const double topped = 0.75 + 0.06 * 4 * Beat; // three phrases, then four beats of whammy
        double surge = b switch
        {
            < 8 => 0,
            < 16 => 0.25,
            < 24 => 0.5,
            < 26 => 0.75,
            < 30 => 0.75 + 0.06 * (b - 26) * Beat,
            < 34 => topped,
            _ => Math.Max(0, topped - (b - 34) / 32),
        };
        return (crowd, (float)surge, b >= 34 && surge > 0);
    }

    public bool IsHeld(int lane) => Time < _holdUntil[lane];

    public void Advance(double dt)
    {
        var prev = Time;
        var now = prev + Math.Min(dt, 1.0 / 20);
        Time = now;

        var k = (int)Math.Floor(now / Loop);
        for (var loop = k - 1; loop <= k; loop++)
        {
            var origin = loop * Loop;
            foreach (var n in Chart)
            {
                var t = origin + n.T;
                if (t > prev && t <= now)
                {
                    _holdUntil[n.Lane] = t + n.Len;
                    if (n.Open)
                    {
                        HitOpen?.Invoke();
                    }
                    else
                    {
                        Hit?.Invoke(n.Lane);
                    }
                }
            }
        }
    }

    /// <summary>Notes from the loops around now, in absolute demo time.</summary>
    public IEnumerable<DemoNote> NotesNear()
    {
        var k = (int)Math.Floor(Time / Loop);
        for (var loop = k - 1; loop <= k + 1; loop++)
        {
            foreach (var n in Chart)
            {
                yield return n with { T = loop * Loop + n.T };
            }
        }
    }

    private static List<DemoNote> BuildChart(uint seed)
    {
        var rand = Mulberry32(seed);
        var notes = new List<DemoNote>();
        var lane = 2;
        double beat = 1;
        double lastOpen = 0;
        int[] steps = { -1, 0, 1, 1, -1, 2, -2 };
        while (beat < LoopBeats - 1)
        {
            var barPos = beat % 4;
            var roll = rand();
            lane = Math.Clamp(lane + steps[(int)Math.Floor(rand() * 7)], 0, 4);

            if (barPos == 0 && roll < 0.35)
            {
                var other = lane >= 3 ? lane - 2 : lane + 2;
                var len = rand() < 0.5 ? Beat * (1 + Math.Floor(rand() * 2)) : 0;
                notes.Add(new DemoNote(beat * Beat, lane, len));
                notes.Add(new DemoNote(beat * Beat, other, len));
                beat += len > 0 ? len / Beat + 0.5 : 1;
            }
            else if (roll < 0.14)
            {
                var len = Beat * (1 + rand() * 1.5);
                notes.Add(new DemoNote(beat * Beat, lane, len));
                beat += len / Beat + 0.5;
            }
            else if (roll < 0.3)
            {
                var dir = lane > 2 ? -1 : 1;
                for (var i = 0; i < 4; i++)
                {
                    notes.Add(new DemoNote((beat + i * 0.25) * Beat, Math.Clamp(lane + dir * i, 0, 4), 0, Hopo: i > 0));
                }

                beat += 1;
            }
            else
            {
                // A lone note at least two bars after the last open note is an open note.
                var open = beat - lastOpen >= 8;
                if (open)
                {
                    lastOpen = beat;
                }

                notes.Add(new DemoNote(beat * Beat, open ? 2 : lane, 0, Open: open));
                beat += rand() < 0.65 ? 0.5 : 1;
            }
        }

        notes.Sort((a, b) => a.T.CompareTo(b.T));
        return notes;
    }

    /// <summary>Same PRNG as the web chart, so the demo plays the same riff.</summary>
    private static Func<double> Mulberry32(uint seed)
    {
        var s = seed;
        return () =>
        {
            unchecked
            {
                s += 0x6d2b79f5;
                var r = (s ^ (s >> 15)) * (1 | s);
                r = (r + ((r ^ (r >> 7)) * (61 | r))) ^ r;
                return ((r ^ (r >> 14)) & 0xffffffffu) / 4294967296.0;
            }
        };
    }
}
