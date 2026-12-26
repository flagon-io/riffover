using System;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>
/// The crowd meter: how the audience feels about the set, 0 (they've had enough) to 1. Hits fill
/// it, misses and overstrums drain it, and with fail on the song ends when it empties. Tuned so
/// a run at roughly 55% hits holds steady (a bit higher on Expert), a clean run fills it quickly,
/// and a long fall-apart (about 20 misses in a row from the start) fails. Easy is for learning: hitting
/// 40% is enough to finish, a wrong strum costs next to nothing, and it takes about 40 misses in a row to fail.
/// </summary>
public sealed class Health
{
    public const float Start = 0.5f;
    private const float HitGain = 0.02f;
    private const float SurgeHitGain = 0.03f;

    private float _missLoss = 0.025f, _overstrumLoss = 0.015f;

    public float Value { get; private set; } = Start;

    /// <summary>The tour's LOYAL CROWD: misses and stray strums cost half as much.</summary>
    public bool Loyal { get; set; }

    public bool Empty => Value <= 0f;

    public void Reset(Difficulty difficulty)
    {
        Value = Start;
        UseDifficulty(difficulty);
    }

    /// <summary>How much a miss and a wrong strum cost on this difficulty, keeping the meter where it is (a mid-song difficulty change).</summary>
    public void UseDifficulty(Difficulty difficulty)
    {
        _missLoss = difficulty switch
        {
            Difficulty.Easy => 0.012f,
            Difficulty.Medium => 0.022f,
            Difficulty.Hard => 0.025f,
            _ => 0.028f,
        };
        _overstrumLoss = difficulty == Difficulty.Easy ? 0.004f : 0.015f;
    }

    public void Hit(bool surge) => Value = Math.Min(1f, Value + (surge ? SurgeHitGain : HitGain));

    public void Miss() => Value = Math.Max(0f, Value - _missLoss * (Loyal ? 0.5f : 1));

    public void Overstrum() => Value = Math.Max(0f, Value - _overstrumLoss * (Loyal ? 0.5f : 1));
}
