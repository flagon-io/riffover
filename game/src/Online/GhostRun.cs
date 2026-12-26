using System;
using System.Collections.Generic;

namespace Riffover.Online;

/// <summary>
/// A past run to race: its score at every moment of the song, from judging its replay again
/// (<see cref="ReplayRunner"/>). Engine-free, and safe to build off the main thread.
/// </summary>
public sealed class GhostRun
{
    private readonly double[] _times;
    private readonly int[] _scores;

    public GhostRun(string name, IReadOnlyList<(double T, int Score)> steps)
    {
        Name = name;
        _times = new double[steps.Count];
        _scores = new int[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            (_times[i], _scores[i]) = steps[i];
        }
    }

    /// <summary>Whose run it is, as the stage says it: "YOUR BEST".</summary>
    public string Name { get; }

    public int Final => _scores.Length == 0 ? 0 : _scores[^1];

    public static GhostRun From(Replay replay, string name)
    {
        var steps = new List<(double, int)>();
        ReplayRunner.Run(replay, (t, score) => steps.Add((t, score)));
        return new GhostRun(name, steps);
    }

    /// <summary>The run's score at a song time: 0 before its first note, its final score after its last.</summary>
    public int At(double t)
    {
        var i = Array.BinarySearch(_times, t);
        if (i < 0)
        {
            i = ~i - 1;
        }

        while (i >= 0 && i + 1 < _times.Length && _times[i + 1] <= t)
        {
            i++; // several changes at one moment: the last one
        }

        return i < 0 ? 0 : _scores[i];
    }
}
