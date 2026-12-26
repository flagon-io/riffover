using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Stage;

namespace Riffover.Game;

public enum GraphicsPreset
{
    Auto,
    Low,
    Medium,
    High,
    Custom,
}

public enum AntiAliasing
{
    Off,
    Fxaa,
    Msaa2,
    Msaa4,
}

public enum WindowMode
{
    Windowed,
    Borderless,
    Fullscreen,
}

public enum EffectsLevel
{
    Off,
    Reduced,
    Full,
}

/// <summary>
/// Settings → GRAPHICS (persisted in settings.json as "graphics"). The quality settings come from a
/// preset (LOW, MEDIUM, HIGH, or AUTO, which picks one from measured frame times); changing any of
/// them makes it CUSTOM. Display settings (frame rate cap, VSync, window) aren't part of presets.
/// Pure C# (no Godot), so the tests can check presets and AUTO's decisions.
/// </summary>
public sealed record GraphicsConfig
{
    public GraphicsPreset Preset { get; init; } = GraphicsPreset.Auto;

    /// <summary>The preset AUTO settled on (null until it has measured).</summary>
    public GraphicsPreset? AutoPicked { get; init; }

    // Quality (set by presets).
    public int RenderScale { get; init; } = 100;   // percent of the window's resolution the 3D stage renders at
    public bool Fsr { get; init; } = true;          // upscale with AMD FSR 1 (else bilinear) below 100%
    public AntiAliasing AntiAliasing { get; init; } = AntiAliasing.Msaa2;
    public CrowdTier Crowd { get; init; } = CrowdTier.Medium;
    public bool CrowdOutlines { get; init; } = true;
    public bool Beams { get; init; } = true;
    public bool LedDetail { get; init; } = true;
    public bool Glow { get; init; } = true;
    public bool Fog { get; init; } = true;
    public EffectsLevel HighwayEffects { get; init; } = EffectsLevel.Full;

    // Display (never changed by presets).
    public int FpsCap { get; init; }                // 0 = unlimited
    public bool VSync { get; init; } = true;

    /// <summary>
    /// Variable refresh (G-SYNC, FreeSync, VESA Adaptive-Sync), with <see cref="VSync"/> on: each frame goes to the screen
    /// as soon as it's drawn, the frame rate held just under the refresh rate (<see cref="VrrCap"/>) so it never tears or waits.
    /// </summary>
    public bool Vrr { get; init; }

    public WindowMode WindowMode { get; init; } = WindowMode.Windowed;
    public string Resolution { get; init; } = "";   // windowed size, "1600x900"; "" = as it opens

    /// <summary>The monitor to open on, counted from 1; 0 for wherever the OS puts it. One that isn't plugged in is ignored.</summary>
    public int Monitor { get; init; }

    /// <summary>
    /// The monitor to keep when the player hasn't just picked one but the window is on another (dragged there): the one it's
    /// on, so F11 or a new size doesn't send it back. A chosen monitor that's unplugged is kept for when it returns.
    /// </summary>
    public static int MonitorAfterMove(int chosen, int on, int count) => chosen > 0 && chosen <= count && on >= 1 && on <= count ? on : chosen;

    public static readonly int[] RenderScales = { 50, 58, 67, 75, 85, 100 };
    public static readonly int[] FpsCaps = { 30, 60, 120, 144, 0 };
    public static readonly string[] Resolutions = { "", "1280x720", "1600x900", "1920x1080", "2560x1440", "3840x2160" };

    /// <summary>
    /// The frame rate cap for variable refresh on a screen of <paramref name="refreshHz"/>: a little under it, so frames
    /// always land inside the screen's range (refresh − refresh²/3600: 60 → 59, 144 → 138, 240 → 224).
    /// </summary>
    public static int VrrCap(double refreshHz)
    {
        var hz = refreshHz > 20 ? refreshHz : 60;
        return (int)Math.Floor(hz - hz * hz / 3600);
    }

    /// <summary>The quality settings of a preset (Auto and Custom read as Medium, AUTO's starting point).</summary>
    public static GraphicsConfig For(GraphicsPreset preset) => preset switch
    {
        GraphicsPreset.Low => new GraphicsConfig
        {
            RenderScale = 67, Fsr = true, AntiAliasing = AntiAliasing.Off, Crowd = CrowdTier.Low, CrowdOutlines = false,
            Beams = false, LedDetail = false, Glow = false, Fog = true, HighwayEffects = EffectsLevel.Reduced,
        },
        GraphicsPreset.High => new GraphicsConfig
        {
            RenderScale = 100, Fsr = true, AntiAliasing = AntiAliasing.Msaa4, Crowd = CrowdTier.High, CrowdOutlines = true,
            Beams = true, LedDetail = true, Glow = true, Fog = true, HighwayEffects = EffectsLevel.Full,
        },
        _ => new GraphicsConfig
        {
            RenderScale = 100, Fsr = true, AntiAliasing = AntiAliasing.Fxaa, Crowd = CrowdTier.Medium, CrowdOutlines = true,
            Beams = true, LedDetail = false, Glow = true, Fog = true, HighwayEffects = EffectsLevel.Full,
        },
    };

    /// <summary>This config with a preset's quality settings (display settings kept).</summary>
    public GraphicsConfig WithPreset(GraphicsPreset preset, GraphicsPreset? autoPicked = null)
    {
        var q = For(preset == GraphicsPreset.Auto ? autoPicked ?? GraphicsPreset.Medium : preset);
        return q with
        {
            Preset = preset,
            AutoPicked = preset == GraphicsPreset.Auto ? autoPicked : AutoPicked,
            FpsCap = FpsCap,
            VSync = VSync,
            Vrr = Vrr,
            WindowMode = WindowMode,
            Resolution = Resolution,
            Monitor = Monitor,
        };
    }

    /// <summary>The same quality settings as a preset's?</summary>
    public bool QualityEquals(GraphicsConfig o) =>
        RenderScale == o.RenderScale && Fsr == o.Fsr && AntiAliasing == o.AntiAliasing && Crowd == o.Crowd && CrowdOutlines == o.CrowdOutlines
        && Beams == o.Beams && LedDetail == o.LedDetail && Glow == o.Glow && Fog == o.Fog && HighwayEffects == o.HighwayEffects;

    /// <summary>After the player changes one quality setting: CUSTOM, unless it now matches a preset exactly.</summary>
    public GraphicsConfig Changed()
    {
        var effective = Preset == GraphicsPreset.Auto ? AutoPicked ?? GraphicsPreset.Medium : Preset;
        if (Preset is not GraphicsPreset.Custom && QualityEquals(For(effective)))
        {
            return this;
        }

        foreach (var p in new[] { GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.High })
        {
            if (QualityEquals(For(p)))
            {
                return this with { Preset = p };
            }
        }

        return this with { Preset = GraphicsPreset.Custom };
    }

    /// <summary>Repairs values from a hand-edited or older settings file.</summary>
    public GraphicsConfig Sanitized() => this with
    {
        RenderScale = RenderScales.OrderBy(s => Math.Abs(s - RenderScale)).First(),
        FpsCap = FpsCaps.Contains(FpsCap) ? FpsCap : 0,
        Resolution = Resolutions.Contains(Resolution) ? Resolution : "",
        Monitor = Math.Clamp(Monitor, 0, 16),
        WindowMode = Enum.IsDefined(WindowMode) ? WindowMode : WindowMode.Windowed,
    };
}

/// <summary>
/// AUTO: picks a preset from the GPU's frame times. It starts on MEDIUM, measures the first few
/// seconds the stage is on screen, and moves to LOW or HIGH if MEDIUM is clearly too heavy or
/// light. After that it only ever steps down, when frames have been slow for a long stretch, and
/// only applies the change outside songs (the caller asks <see cref="Pending"/> between songs), so
/// nothing changes under the player mid-song.
/// </summary>
public sealed class AutoGraphics
{
    /// <summary>The frame budget: 60 fps with headroom for the rest of the frame.</summary>
    public const double BudgetMs = 1000.0 / 60;

    private const int WarmupFrames = 60;     // shader compiles, the first frames after loading
    private const int SampleFrames = 180;    // ~3 s at 60 fps
    private const double SlowSeconds = 8;    // slow for this long (while playing) before stepping down

    private readonly List<double> _samples = new();
    private int _seen;
    private double _slowFor;

    public GraphicsPreset Current { get; private set; }

    /// <summary>True once the first pick is made.</summary>
    public bool Settled { get; private set; }

    /// <summary>A step down waiting to be applied between songs.</summary>
    public GraphicsPreset? Pending { get; private set; }

    public AutoGraphics(GraphicsPreset start = GraphicsPreset.Medium, bool settled = false)
    {
        Current = start;
        Settled = settled;
    }

    /// <summary>
    /// One frame's GPU time in ms (and its wall-clock length in seconds). Returns a preset to switch to
    /// right away (only for the first pick, made in the menus), or null.
    /// </summary>
    public GraphicsPreset? Frame(double gpuMs, double dt)
    {
        if (gpuMs <= 0)
        {
            return null;
        }

        if (!Settled)
        {
            if (++_seen <= WarmupFrames)
            {
                return null;
            }

            _samples.Add(gpuMs);
            if (_samples.Count < SampleFrames)
            {
                return null;
            }

            Settled = true;
            var typical = Percentile(_samples, 0.75);
            var pick = Pick(Current, typical);
            Current = pick;
            return pick;
        }

        // Settled: watch for a long slow stretch and queue one step down.
        if (Current == GraphicsPreset.Low || Pending != null)
        {
            return null;
        }

        _slowFor = gpuMs > BudgetMs * 0.95 ? _slowFor + dt : Math.Max(0, _slowFor - dt * 0.5);
        if (_slowFor >= SlowSeconds)
        {
            Pending = Current == GraphicsPreset.High ? GraphicsPreset.Medium : GraphicsPreset.Low;
            _slowFor = 0;
        }

        return null;
    }

    /// <summary>Takes the queued step down (call between songs).</summary>
    public GraphicsPreset? TakePending()
    {
        var p = Pending;
        if (p != null)
        {
            Current = p.Value;
            Pending = null;
        }

        return p;
    }

    /// <summary>
    /// From the GPU time measured at <paramref name="at"/>: High if Medium costs under 45% of a 60 fps
    /// frame (High's crowd and MSAA roughly double the stage's cost), Low if it costs over 85%.
    /// </summary>
    public static GraphicsPreset Pick(GraphicsPreset at, double gpuMs)
    {
        var budget = BudgetMs;
        return at switch
        {
            GraphicsPreset.Medium when gpuMs < budget * 0.45 => GraphicsPreset.High,
            GraphicsPreset.Medium when gpuMs > budget * 0.85 => GraphicsPreset.Low,
            GraphicsPreset.High when gpuMs > budget * 0.85 => GraphicsPreset.Medium,
            GraphicsPreset.Low when gpuMs < budget * 0.3 => GraphicsPreset.Medium,
            _ => at,
        };
    }

    private static double Percentile(List<double> xs, double q)
    {
        var s = xs.OrderBy(x => x).ToList();
        return s[Math.Clamp((int)(q * (s.Count - 1)), 0, s.Count - 1)];
    }
}
