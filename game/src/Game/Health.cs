using System;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>
/// The crowd meter: how the audience feels about the set, 0 (they've had enough) to 1. Hits fill
/// it, misses and overstrums drain it, and with fail on the song ends when it empties. Tuned so
/// a run at roughly 55% hits holds steady (a bit lower on Easy, a bit higher on Expert), a clean
/// run fills it quickly, and a long fall-apart (about 20 misses in a row from the start) fails.
/// </summary>
public sealed class Health
{
    public const float Start = 0.5f;
    private const float HitGain = 0.02f;
    private const float SurgeHitGain = 0.03f;
    private const float OverstrumLoss = 0.015f;

    private float _missLoss = 0.025f;

    public float Value { get; private set; } = Start;

    public bool Empty => Value <= 0f;

    public void Reset(Difficulty difficulty)
    {
        Value = Start;
        UseDifficulty(difficulty);
    }

    /// <summary>How much a miss costs on this difficulty, keeping the meter where it is (a mid-song difficulty change).</summary>
    public void UseDifficulty(Difficulty difficulty)
    {
        _missLoss = difficulty switch
        {
            Difficulty.Easy => 0.018f,
            Difficulty.Medium => 0.022f,
            Difficulty.Hard => 0.025f,
            _ => 0.028f,
        };
    }

    public void Hit(bool surge) => Value = Math.Min(1f, Value + (surge ? SurgeHitGain : HitGain));

    public void Miss() => Value = Math.Max(0f, Value - _missLoss);

    public void Overstrum() => Value = Math.Max(0f, Value - OverstrumLoss);
}
