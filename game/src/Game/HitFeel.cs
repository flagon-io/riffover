using System;
using System.Text.RegularExpressions;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>
/// HIT FEEL: how the judge treats a player's hands, for a worn strum bar, slower fingers, or a taste of their own. Its
/// numbers in ms, or a preset, or a friend's by <see cref="Code"/>. The website judges a replay with the standard feel, so
/// a run with any other is kept on this PC with its own bests (<see cref="RunMods.Feel"/>). No Godot here: unit tested.
/// </summary>
public sealed record HitFeel
{
    public static readonly HitFeel Standard = new();

    /// <summary>How early or late a hit still counts, or 0 for TIMING WINDOW's own (by difficulty).</summary>
    public int HitMs { get; init; }

    /// <summary>Frets may go down this long after the strum and still make the hit.</summary>
    public int StrumMs { get; init; } = 70;

    /// <summary>Letting go of a sustain for less than this doesn't end it.</summary>
    public int ReleaseMs { get; init; } = 90;

    /// <summary>A second strum this soon after a hit is the bar bouncing, not an extra strum.</summary>
    public int BounceMs { get; init; } = 100;

    public const int HitMin = 30, HitMax = 150, StrumMax = 150, ReleaseMax = 300, BounceMax = 200, Step = 5;

    public static readonly (string Name, HitFeel Feel, string Hint)[] Presets =
    {
        ("STANDARD", Standard, "How Riffover plays out of the box, and the only one that goes on the leaderboards."),
        ("EASYGOING", new HitFeel { HitMs = 110, StrumMs = 100, ReleaseMs = 180, BounceMs = 120 }, "More room for everything: hits, late frets and sustains."),
        ("SHARP", new HitFeel { HitMs = 50, StrumMs = 40, ReleaseMs = 50, BounceMs = 60 }, "Little room for anything. For clean hands."),
        ("WORN GUITAR", new HitFeel { StrumMs = 90, ReleaseMs = 200, BounceMs = 150 }, "For an old guitar: a strum bar that hits twice and frets that let go for a moment."),
    };

    public bool IsStandard => this == Standard;

    /// <summary>The preset with these numbers, or -1 for the player's own.</summary>
    public int Preset => Array.FindIndex(Presets, p => p.Feel == this);

    public string Name => Preset is >= 0 and var i ? Presets[i].Name : "YOUR OWN";

    /// <summary>Up or down a step. Below its smallest, the hit window goes back to TIMING WINDOW's.</summary>
    public HitFeel StepHit(int dir, int standardMs) => this with
    {
        HitMs = HitMs == 0 ? Math.Clamp(Snap(standardMs) + Math.Sign(dir) * Step, HitMin, HitMax)
            : HitMs + Math.Sign(dir) * Step is var next && next < HitMin ? 0 : Math.Min(next, HitMax),
    };

    public HitFeel StepStrum(int dir) => this with { StrumMs = Math.Clamp(StrumMs + Math.Sign(dir) * Step, 0, StrumMax) };

    public HitFeel StepRelease(int dir) => this with { ReleaseMs = Math.Clamp(ReleaseMs + Math.Sign(dir) * 2 * Step, 0, ReleaseMax) };

    public HitFeel StepBounce(int dir) => this with { BounceMs = Math.Clamp(BounceMs + Math.Sign(dir) * Step, 0, BounceMax) };

    /// <summary>Only the hit window means anything on drums, and a singer has none of it.</summary>
    public HitFeel For(Instrument instrument) => instrument switch
    {
        Instrument.Vocals => Standard,
        Instrument.Drums => Standard with { HitMs = HitMs },
        _ => this,
    };

    /// <summary>To share: "FEEL-110-100-180-120" (hit, late frets, sustains, double strums). A hit window of 0 is by difficulty.</summary>
    public string Code => $"FEEL-{HitMs}-{StrumMs}-{ReleaseMs}-{BounceMs}";

    /// <summary>The first code in some text (a whole chat message is fine), its numbers kept in range; null without one.</summary>
    public static HitFeel? Parse(string? text)
    {
        var m = Regex.Match(text ?? "", @"\bFEEL-(\d{1,3})-(\d{1,3})-(\d{1,3})-(\d{1,3})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return m.Success ? new HitFeel { HitMs = N(1), StrumMs = N(2), ReleaseMs = N(3), BounceMs = N(4) }.Clean() : null;
        int N(int g) => int.Parse(m.Groups[g].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>In range and on a step, whatever a code or an edited settings file says.</summary>
    public HitFeel Clean() => new()
    {
        HitMs = HitMs <= 0 ? 0 : Math.Clamp(Snap(HitMs), HitMin, HitMax),
        StrumMs = Math.Clamp(Snap(StrumMs), 0, StrumMax),
        ReleaseMs = Math.Clamp(Snap(ReleaseMs), 0, ReleaseMax),
        BounceMs = Math.Clamp(Snap(BounceMs), 0, BounceMax),
    };

    private static int Snap(int ms) => (int)Math.Round(ms / (double)Step, MidpointRounding.AwayFromZero) * Step;
}
