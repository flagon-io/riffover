using System;

namespace Riffover.Stage;

/// <summary>
/// The timing of Surge's look on the highway (StageScene.Surge.cs), in plain C# so the tests can hold
/// it to its promises: the activation front's run, how the effect weakens as the meter drains, and
/// the flicker near the end, which never dips more than <see cref="MaxDipsPerSecond"/> times a
/// second and never goes dark (photosensitivity: no strobing at large scale).
/// The website's stage mirrors these numbers (see StageScene.Surge.cs for the whole look).
/// </summary>
public static class SurgeLook
{
    /// <summary>How fast the activation front runs up the highway, world units a second (the notes come at 10).</summary>
    public const float WaveSpeed = 42f;

    /// <summary>How long the front lasts, seconds: by then it's off the far end.</summary>
    public const float WaveLife = 0.7f;

    /// <summary>Below this much meter left, the effect starts to falter.</summary>
    public const float LowMeter = 0.15f;

    /// <summary>The flicker's dips: at most this many a second.</summary>
    public const float MaxDipsPerSecond = 2.5f;

    /// <summary>The flicker never takes the effect below this share of its strength.</summary>
    public const float DipFloor = 0.45f;

    /// <summary>Eases the effect toward on (quick, so the activation lands) or off (a softer fade).</summary>
    public static float Ease(float shown, bool on, float dt) =>
        on ? Math.Min(1f, shown + dt * 6f) : Math.Max(0f, shown - dt * 2.5f);

    /// <summary>
    /// The effect's strength while on: full with half the meter or more, easing down to 55% as it
    /// empties, times the flicker near the end.
    /// </summary>
    public static float Strength(float shown, float meter, double time, int quality)
    {
        var drain = 0.55f + 0.45f * Smooth(0f, 0.3f, meter);
        return shown * drain * Stutter(time, meter, quality);
    }

    /// <summary>The bolts that leap along the rails on the beat: never closer together than this, seconds (both rails counted).</summary>
    public const float StrikeGap = 1f / MaxDipsPerSecond;

    /// <summary>
    /// Whether a bolt strikes now: a beat went by since the last frame, and the last strike is at
    /// least <see cref="StrikeGap"/> old (a fast song strikes on every other beat). A jump in the
    /// song (a seek, a loop) strikes nothing.
    /// </summary>
    public static bool Strikes(double beatBefore, double beat, float sinceLast) =>
        sinceLast >= StrikeGap && beat > beatBefore && beat - beatBefore < 1 && Math.Floor(beat) > Math.Floor(beatBefore);

    /// <summary>How bright a strike still is: it lands at 1 and burns out in about half a second.</summary>
    public static float Strike(float age) => age < 0 ? 0f : MathF.Exp(-age * 6f);

    /// <summary>How much power is left to show, 0..1: the fire sinks and the current thins as the meter drains.</summary>
    public static float Arcs(float meter) => 0.3f + 0.7f * Smooth(0f, 0.4f, meter);

    /// <summary>
    /// Near the end, the effect falters: in each 0.4 s slot (2.5 a second at most) it may dip, a
    /// smooth dip over the first third of the slot, deeper the closer the meter is to empty, never
    /// below <see cref="DipFloor"/>. Off (quality 0, highway effects off) it never flickers.
    /// </summary>
    public static float Stutter(double time, float meter, int quality)
    {
        if (quality <= 0 || meter >= LowMeter || meter <= 0)
        {
            return 1f;
        }

        var slotLen = 1.0 / MaxDipsPerSecond;
        var slot = Math.Floor(time / slotLen);
        var phase = (float)(time / slotLen - slot);
        var near = 1f - meter / LowMeter;             // 0 at LowMeter, 1 at empty
        if (Hash(slot) > 0.35f + 0.6f * near)
        {
            return 1f; // this slot doesn't dip (most do, near the very end)
        }

        var dip = phase < 1f / 3f ? MathF.Pow(MathF.Sin(MathF.PI * phase * 3f), 2) : 0f;
        return 1f - (1f - DipFloor) * near * dip;
    }

    /// <summary>The activation front: its distance up the highway and strength, or (-1, 0) once it's gone.</summary>
    public static (float Distance, float Strength) Wave(float age)
    {
        if (age < 0 || age >= WaveLife)
        {
            return (-1f, 0f);
        }

        return (age * WaveSpeed, 1f - Smooth(0.15f, WaveLife, age));
    }

    /// <summary>The strike line's white flash at activation (a quarter of a second).</summary>
    public static float Flash(float age) => age < 0 ? 0 : MathF.Exp(-age * 9f);

    private static float Smooth(float e0, float e1, float x)
    {
        var t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private static float Hash(double n)
    {
        var x = Math.Sin(n * 127.1 + 11.3) * 43758.5453;
        return (float)(x - Math.Floor(x));
    }
}
