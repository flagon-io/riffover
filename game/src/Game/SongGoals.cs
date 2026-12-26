using System;
using System.Collections.Generic;
using System.Numerics;

namespace Riffover.Game;

/// <summary>What a run on a song can earn, per part and difficulty. Saved with the best score, so the numbers never change.</summary>
[Flags]
public enum GoalSet
{
    None = 0,
    Finish = 1,
    Accuracy = 2,
    Streak = 4,
    FullCombo = 8,
}

/// <summary>
/// Four goals on every song, at each part and difficulty: finish it, hit 90%, hold a long streak, and the full combo.
/// Each stays earned, whichever run earned it (<see cref="BestScore.Goals"/>).
/// </summary>
public static class SongGoals
{
    public const int AccuracyPct = 90, MinStreak = 25, MaxStreak = 200;

    public static readonly IReadOnlyList<GoalSet> All = new[] { GoalSet.Finish, GoalSet.Accuracy, GoalSet.Streak, GoalSet.FullCombo };

    /// <summary>The streak to hold: a third of the part, 25 to 200 notes in a row. A very short part asks for all but a few of its notes.</summary>
    public static int StreakFor(int notes)
    {
        var third = Math.Clamp(notes / 3 / 5 * 5, MinStreak, MaxStreak);
        return Math.Max(1, Math.Min(third, notes * 3 / 4));
    }

    /// <summary>What a finished run earned.</summary>
    public static GoalSet Of(int accuracyPct, int maxStreak, int notes, bool fullCombo) =>
        GoalSet.Finish
        | (accuracyPct >= AccuracyPct ? GoalSet.Accuracy : 0)
        | (notes > 0 && maxStreak >= StreakFor(notes) ? GoalSet.Streak : 0)
        | (fullCombo ? GoalSet.FullCombo : 0);

    public static int Count(GoalSet goals) => BitOperations.PopCount((uint)goals);

    /// <summary>The goal in a few words. <paramref name="notes"/> is 0 when the streak's length isn't known (a singer's phrases).</summary>
    public static string Text(GoalSet goal, int notes) => goal switch
    {
        GoalSet.Finish => "FINISH IT",
        GoalSet.Accuracy => $"HIT {AccuracyPct}%",
        GoalSet.Streak => notes > 0 ? $"{StreakFor(notes)} IN A ROW" : "LONG STREAK",
        _ => "FULL COMBO",
    };
}
