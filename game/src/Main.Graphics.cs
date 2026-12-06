using System;
using System.Collections.Generic;
using Godot;
using Riffover.Game;
using Riffover.Stage;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Settings → GRAPHICS: a preset (AUTO, LOW, MEDIUM, HIGH; CUSTOM once anything is changed) and each
/// setting on its own. Applied live and saved in settings.json ("graphics"). AUTO measures the GPU's
/// frame time while the stage shows behind the title, picks a preset, and later only steps down,
/// between songs. Gameplay never depends on the frame rate: inputs carry their own timestamps and
/// the song clock is wall-clock time, so a low cap or a slow machine changes how smooth it looks,
/// not when notes are judged.
/// </summary>
public partial class Main
{
    private GraphicsConfig _graphics
    {
        get => _settings.Graphics;
        set => _settings.Graphics = value;
    }

    private AutoGraphics _auto = null!;
    private FramePacer _pacer = null!;
    private GraphicsPreset? _autoWaiting; // AUTO's first pick, held while a song is on
    private string _appliedWindow = "";
    private int _pacedScreen = -1;

    private void InitGraphics()
    {
        _pacer = new FramePacer { Name = "FramePacer" };
        AddChild(_pacer);
        _auto = new AutoGraphics(_graphics.AutoPicked ?? GraphicsPreset.Medium);
        if (_graphics.Preset == GraphicsPreset.Auto)
        {
            _graphics = _graphics.WithPreset(GraphicsPreset.Auto, _graphics.AutoPicked);
        }

        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        _stage.CrowdMode = _settings.CrowdMode;
        ApplyGraphics(save: false);
    }

    /// <summary>Applies every graphics setting (they're all cheap to set again).</summary>
    private void ApplyGraphics(bool save = true)
    {
        var g = _graphics;
        var hz = DisplayServer.ScreenGetRefreshRate();
        _refreshSec = hz > 20 ? 1 / hz : 1 / 60.0;
        var vp = GetViewport();
        vp.Scaling3DMode = g.Fsr && g.RenderScale < 100 ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        vp.Scaling3DScale = g.RenderScale / 100f;
        vp.Msaa3D = g.AntiAliasing switch
        {
            AntiAliasing.Msaa2 => Viewport.Msaa.Msaa2X,
            AntiAliasing.Msaa4 => Viewport.Msaa.Msaa4X,
            _ => Viewport.Msaa.Disabled,
        };
        vp.ScreenSpaceAA = g.AntiAliasing == AntiAliasing.Fxaa ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        _stage.ApplyQuality(g);

        if (_shot == null)
        {
            _pacer.Configure(g.FpsCap, g.VSync, g.Vrr);
        }

        ApplyWindow();
        if (save)
        {
            _settings.Save();
        }
    }

    private void ApplyWindow()
    {
        var g = _graphics;
        var key = $"{g.WindowMode}|{g.Resolution}";
        if (key == _appliedWindow || _shot != null)
        {
            return;
        }

        var first = _appliedWindow.Length == 0;
        _appliedWindow = key;
        if (first && g.WindowMode == Game.WindowMode.Windowed && g.Resolution.Length == 0)
        {
            return; // as the project opens it
        }

        switch (g.WindowMode)
        {
            case Game.WindowMode.Fullscreen:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.ExclusiveFullscreen);
                break;
            case Game.WindowMode.Borderless:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                break;
            default:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                if (g.Resolution.Split('x') is [var w, var h] && int.TryParse(w, out var width) && int.TryParse(h, out var height))
                {
                    var screen = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
                    var size = new Vector2I(Math.Min(width, screen.Size.X), Math.Min(height, screen.Size.Y));
                    DisplayServer.WindowSetSize(size);
                    DisplayServer.WindowSetPosition(screen.Position + (screen.Size - size) / 2);
                }

                break;
        }
    }

    /// <summary>F11 / Alt+Enter: windowed and borderless fullscreen, remembered.</summary>
    private void ToggleFullscreen()
    {
        _graphics = _graphics with { WindowMode = _graphics.WindowMode == Game.WindowMode.Windowed ? Game.WindowMode.Borderless : Game.WindowMode.Windowed };
        ApplyGraphics();
    }

    /// <summary>Each frame: AUTO's measurements, and applying its decisions when nothing is playing.</summary>
    private void TickGraphics(double delta)
    {
        // Moved to another screen: its refresh rate paces VSync and variable refresh.
        var screen = DisplayServer.WindowGetCurrentScreen();
        if (screen != _pacedScreen && _shot == null)
        {
            var first = _pacedScreen < 0;
            _pacedScreen = screen;
            if (!first)
            {
                ApplyGraphics(save: false);
            }
        }

        if (_graphics.Preset != GraphicsPreset.Auto || _shot != null)
        {
            return;
        }

        var live = _phase is Phase.Intro or Phase.Playing or Phase.Paused;
        var gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid());
        var focused = DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Minimized;
        if (focused && _auto.Frame(gpu, delta) is { } pick)
        {
            _autoWaiting = pick;
        }

        if (live)
        {
            return; // never change anything under the player mid-song
        }

        var apply = _autoWaiting ?? _auto.TakePending();
        _autoWaiting = null;
        if (apply is { } p && p != _graphics.AutoPicked)
        {
            GD.Print($"[graphics] AUTO picked {p}");
            _graphics = _graphics.WithPreset(GraphicsPreset.Auto, p);
            ApplyGraphics();
        }
        else if (apply is { } same && _graphics.AutoPicked == null)
        {
            _graphics = _graphics with { AutoPicked = same };
            _settings.Save();
        }
    }

    // --- The GRAPHICS page -------------------------------------------------------

    private void EnterGraphicsPage()
    {
        _phase = Phase.Settings;
        _settingsPage = SettingsPage.Graphics;
        _menuSel.Remove(Phase.Settings);
    }

    private void GraphicsBack()
    {
        _crowd.MenuBack();
        _settingsPage = SettingsPage.Main;
        _menuSel[Phase.Settings] = "graphics";
    }

    private static string PresetLabel(GraphicsPreset p) => p.ToString().ToUpperInvariant();

    private MenuEntry GraphicsEntry()
    {
        var g = _graphics;
        var value = g.Preset == GraphicsPreset.Auto ? $"AUTO · {PresetLabel(g.AutoPicked ?? _auto.Current)}" : PresetLabel(g.Preset);
        return new MenuEntry("graphics", new MenuItem("GRAPHICS", value,
            "Presets for your PC, from LOW for older laptops to HIGH, or set each part yourself."), EnterGraphicsPage);
    }

    private static string OnOff(bool on) => on ? "ON" : "OFF";

    private List<MenuEntry> GraphicsMenu()
    {
        var g = _graphics;

        // One quality setting changed: apply it, and the preset becomes CUSTOM (or the preset it now matches).
        void Set(GraphicsConfig next)
        {
            _graphics = next.Changed();
            ApplyGraphics();
        }

        void SetDisplay(GraphicsConfig next)
        {
            _graphics = next;
            ApplyGraphics();
        }

        static T Step<T>(T[] values, T current, int d)
        {
            var i = Array.IndexOf(values, current);
            return values[Math.Clamp((i < 0 ? 0 : i) + d, 0, values.Length - 1)];
        }

        var presets = new[] { GraphicsPreset.Auto, GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.High };
        var presetValue = g.Preset == GraphicsPreset.Auto ? $"AUTO · {PresetLabel(g.AutoPicked ?? _auto.Current)}" : PresetLabel(g.Preset);
        var counts = new Dictionary<CrowdTier, int>();
        foreach (var t in Enum.GetValues<CrowdTier>())
        {
            counts[t] = CrowdModel.Layout(t).Count;
        }

        var list = new List<MenuEntry>
        {
            new("preset", new MenuItem("PRESET", presetValue, g.Preset switch
                {
                    GraphicsPreset.Auto => "Measures your PC while the stage plays and picks LOW, MEDIUM or HIGH. If songs run slow for a while it steps down, between songs.",
                    GraphicsPreset.Low => "For older laptops and integrated graphics: a smaller crowd, no light beams or glow, and the stage drawn at 67% and sharpened back up.",
                    GraphicsPreset.Medium => "For most PCs, including recent laptops' integrated graphics: a full crowd with outlines, beams and glow.",
                    GraphicsPreset.High => "For gaming PCs: the biggest crowd, LED wall detail and the smoothest edges.",
                    _ => "Your own mix. Pick a preset to start from one again.",
                }, Adjustable: true),
                Adjust: d =>
                {
                    var i = Array.IndexOf(presets, g.Preset);
                    var next = presets[Math.Clamp((i < 0 ? (d > 0 ? 0 : presets.Length) : i) + d, 0, presets.Length - 1)];
                    if (next == GraphicsPreset.Auto)
                    {
                        _auto = new AutoGraphics(_graphics.AutoPicked ?? GraphicsPreset.Medium);
                    }

                    SetDisplay(g.WithPreset(next, g.AutoPicked));
                }),
            new("scale", new MenuItem("RENDER SCALE", g.RenderScale == 100 ? "100%" : $"{g.RenderScale}%{(g.Fsr ? " · FSR" : "")}",
                    "Draws the stage at fewer pixels and scales it up to your screen. The biggest boost on slow graphics; menus and text stay sharp.", Adjustable: true),
                Adjust: d => Set(g with { RenderScale = Step(GraphicsConfig.RenderScales, g.RenderScale, d) })),
            new("fsr", new MenuItem("UPSCALING", g.Fsr ? "FSR 1" : "BILINEAR",
                    "How the stage is scaled up below 100%: AMD FSR 1 sharpens it back up, bilinear is softer and a little cheaper.", Adjustable: true),
                () => Set(g with { Fsr = !g.Fsr }), _ => Set(g with { Fsr = !g.Fsr })),
            new("aa", new MenuItem("ANTI-ALIASING", g.AntiAliasing switch { AntiAliasing.Fxaa => "FXAA", AntiAliasing.Msaa2 => "MSAA 2X", AntiAliasing.Msaa4 => "MSAA 4X", _ => "OFF" },
                    "Smooths jagged edges. FXAA is nearly free; MSAA is sharper and costs more.", Adjustable: true),
                Adjust: d => Set(g with { AntiAliasing = (AntiAliasing)Math.Clamp((int)g.AntiAliasing + d, 0, 3) })),
            new("crowdsize", new MenuItem("CROWD", $"{g.Crowd.ToString().ToUpperInvariant()} · {counts[g.Crowd]}",
                    "How many people are in the audience.", Adjustable: true),
                Adjust: d => Set(g with { Crowd = (CrowdTier)Math.Clamp((int)g.Crowd + d, 0, 2) })),
            new("outlines", new MenuItem("CROWD OUTLINES", OnOff(g.CrowdOutlines), "Thin ink outlines around the audience. Draws the crowd twice.", Adjustable: true),
                () => Set(g with { CrowdOutlines = !g.CrowdOutlines }), _ => Set(g with { CrowdOutlines = !g.CrowdOutlines })),
            new("beams", new MenuItem("LIGHT BEAMS", OnOff(g.Beams), "The moving spotlight beams over the stage.", Adjustable: true),
                () => Set(g with { Beams = !g.Beams }), _ => Set(g with { Beams = !g.Beams })),
            new("led", new MenuItem("LED WALLS", g.LedDetail ? "DETAILED" : "SIMPLE", "Beat rings and sparkle on the screens behind the stage.", Adjustable: true),
                () => Set(g with { LedDetail = !g.LedDetail }), _ => Set(g with { LedDetail = !g.LedDetail })),
            new("glow", new MenuItem("GLOW", OnOff(g.Glow), "Bloom around lights, notes and flames.", Adjustable: true),
                () => Set(g with { Glow = !g.Glow }), _ => Set(g with { Glow = !g.Glow })),
            new("fog", new MenuItem("HAZE", OnOff(g.Fog), "Stage haze that fades the room into the dark.", Adjustable: true),
                () => Set(g with { Fog = !g.Fog }), _ => Set(g with { Fog = !g.Fog })),
            new("effects", new MenuItem("HIGHWAY EFFECTS", g.HighwayEffects.ToString().ToUpperInvariant(), "Sparks when you hit notes, and dust drifting in the lights.", Adjustable: true),
                Adjust: d => Set(g with { HighwayEffects = (EffectsLevel)Math.Clamp((int)g.HighwayEffects + d, 0, 2) })),
            new("fps", new MenuItem("FRAME RATE CAP", g.FpsCap == 0 ? "UNLIMITED" : $"{g.FpsCap} FPS",
                    "Caps how often the screen is drawn, to save power or keep fans quiet. Timing is judged the same at any frame rate.", Adjustable: true),
                Adjust: d => SetDisplay(g with { FpsCap = Step(GraphicsConfig.FpsCaps, g.FpsCap, d) })),
            SyncEntry(g, SetDisplay),
            new("window", new MenuItem("WINDOW", g.WindowMode.ToString().ToUpperInvariant(),
                    "Windowed, borderless (a window that fills the screen) or exclusive fullscreen. F11 switches too.", Adjustable: true),
                Adjust: d => SetDisplay(g with { WindowMode = (Game.WindowMode)Math.Clamp((int)g.WindowMode + d, 0, 2) })),
        };
        if (g.WindowMode == Game.WindowMode.Windowed)
        {
            list.Add(new("resolution", new MenuItem("WINDOW SIZE", g.Resolution.Length == 0 ? "AUTO" : g.Resolution.Replace("x", " × "),
                    "The window's size. Fullscreen and borderless use your screen's own resolution.", Adjustable: true),
                Adjust: d => SetDisplay(g with { Resolution = Step(GraphicsConfig.Resolutions, g.Resolution, d) })));
        }

        list.Add(new("back", new MenuItem("BACK"), GraphicsBack));
        return list;
    }

    /// <summary>How frames meet the screen: off, VSync, or variable refresh (G-SYNC, FreeSync).</summary>
    private static readonly (bool VSync, bool Vrr, string Label)[] SyncModes = { (false, false, "OFF"), (true, false, "VSYNC"), (true, true, "VARIABLE REFRESH") };

    private static MenuEntry SyncEntry(GraphicsConfig g, Action<GraphicsConfig> set)
    {
        var i = g.VSync ? g.Vrr ? 2 : 1 : 0;
        var hz = DisplayServer.ScreenGetRefreshRate();
        var hint = i switch
        {
            2 => $"For G-SYNC and FreeSync screens: each frame shows the moment it's drawn, held to {GraphicsConfig.VrrCap(hz)} FPS just under your "
                + $"{Math.Round(hz > 20 ? hz : 60)} Hz screen. No tearing, no waiting. Best in fullscreen, with it on in your graphics driver.",
            1 => "Waits for your screen: no tearing. With a G-SYNC or FreeSync screen, VARIABLE REFRESH is smoother and quicker.",
            _ => "Draws as fast as it can (or at the cap): no waiting, some tearing.",
        };
        void Step(int d)
        {
            var next = SyncModes[(i + d + SyncModes.Length) % SyncModes.Length];
            set(g with { VSync = next.VSync, Vrr = next.Vrr });
        }

        return new MenuEntry("vsync", new MenuItem("SYNC", SyncModes[i].Label, hint, Adjustable: true), () => Step(1), Step);
    }

    private static readonly (CrowdProgression Mode, string Label, string Hint)[] CrowdModes =
    {
        (CrowdProgression.Ripple, "FROM THE FRONT", "The front rows go first; as you keep it up, the energy (and the phones) spread back through the room."),
        (CrowdProgression.Together, "ALL TOGETHER", "The whole room rises and falls with you at once."),
        (CrowdProgression.Bursts, "BIG MOMENTS", "They stay fairly calm, then erupt at big moments: streaks, Surge, solos and the end."),
    };

    private MenuEntry CrowdModeEntry()
    {
        var i = Math.Max(0, Array.FindIndex(CrowdModes, m => m.Mode == _settings.CrowdMode));
        return new MenuEntry("crowdmode", new MenuItem("CROWD REACTS", CrowdModes[i].Label, CrowdModes[i].Hint, Adjustable: true),
            Adjust: d =>
            {
                var next = CrowdModes[Math.Clamp(i + d, 0, CrowdModes.Length - 1)].Mode;
                _settings.CrowdMode = next;
                _stage.CrowdMode = next;
                _settings.Save();
            });
    }
}
