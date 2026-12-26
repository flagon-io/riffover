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
    private int _appliedMonitor;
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
        static string Key(GraphicsConfig c) => $"{c.WindowMode}|{c.Resolution}|{c.Monitor}";
        var g = _graphics;
        var key = Key(g);
        if (key == _appliedWindow || _shot != null)
        {
            return;
        }

        var first = _appliedWindow.Length == 0;
        if (!first && g.Monitor == _appliedMonitor)
        {
            g = _graphics = g with { Monitor = GraphicsConfig.MonitorAfterMove(g.Monitor, DisplayServer.WindowGetCurrentScreen() + 1, DisplayServer.GetScreenCount()) };
            key = Key(g);
        }

        _appliedWindow = key;
        _appliedMonitor = g.Monitor;
        if (g.Monitor > 0 && g.Monitor <= DisplayServer.GetScreenCount() && DisplayServer.WindowGetCurrentScreen() != g.Monitor - 1)
        {
            // Out of fullscreen first: moving a fullscreen window keeps the old monitor's size.
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetCurrentScreen(g.Monitor - 1);
        }
        else if (first && g.WindowMode == Game.WindowMode.Windowed && g.Resolution.Length == 0)
        {
            return; // as the project opens it
        }

        switch (g.WindowMode)
        {
            case Game.WindowMode.Fullscreen:
                _fullMode = g.WindowMode;
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.ExclusiveFullscreen);
                break;
            case Game.WindowMode.Borderless:
                _fullMode = g.WindowMode;
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                break;
            default:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                var usable = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
                var wanted = g.Resolution.Split('x') is [var w, var h] && int.TryParse(w, out var width) && int.TryParse(h, out var height)
                    ? new Vector2I(width, height)
                    : new Vector2I(1280, 720); // AUTO: the size the project opens at
                var size = new Vector2I(Math.Min(wanted.X, usable.Size.X), Math.Min(wanted.Y, usable.Size.Y));
                DisplayServer.WindowSetSize(size);
                DisplayServer.WindowSetPosition(usable.Position + (usable.Size - size) / 2);
                break;
        }

        GD.Print($"[display] {g.WindowMode} on monitor {DisplayServer.WindowGetCurrentScreen() + 1} of {DisplayServer.GetScreenCount()}");
    }

    /// <summary>The way of filling the screen F11 goes back to: the last one used.</summary>
    private Game.WindowMode _fullMode = Game.WindowMode.Borderless;

    private void SetWindowMode(Game.WindowMode mode)
    {
        _graphics = _graphics with { WindowMode = mode };
        ApplyGraphics();
    }

    /// <summary>F11 / Alt+Enter: windowed, and the way of filling the screen used last. Remembered.</summary>
    private void ToggleFullscreen() =>
        SetWindowMode(_graphics.WindowMode == Game.WindowMode.Windowed ? _fullMode : Game.WindowMode.Windowed);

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
            "How the stage and crowd look: presets from LOW for older laptops to HIGH, or set each part yourself. Fullscreen and VSync are under DISPLAY."), EnterGraphicsPage);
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
                    var next = presets[Wrap(i < 0 ? (d > 0 ? 0 : -1) : i + d, presets.Length)];
                    if (next == GraphicsPreset.Auto)
                    {
                        _auto = new AutoGraphics(_graphics.AutoPicked ?? GraphicsPreset.Medium);
                    }

                    _graphics = g.WithPreset(next, g.AutoPicked);
                    ApplyGraphics();
                }),
            new("scale", new MenuItem("RENDER SCALE", g.RenderScale == 100 ? "100%" : $"{g.RenderScale}%{(g.Fsr ? " · FSR" : "")}",
                    "Draws the stage at fewer pixels and scales it up to your screen. The biggest boost on slow graphics; menus and text stay sharp.", Adjustable: true),
                Adjust: d => Set(g with { RenderScale = StepIn(GraphicsConfig.RenderScales, g.RenderScale, d) })),
            new("fsr", new MenuItem("UPSCALING", g.Fsr ? "FSR 1" : "BILINEAR",
                    "How the stage is scaled up below 100%: AMD FSR 1 sharpens it back up, bilinear is softer and a little cheaper.", Adjustable: true),
                () => Set(g with { Fsr = !g.Fsr }), _ => Set(g with { Fsr = !g.Fsr })),
            new("aa", new MenuItem("ANTI-ALIASING", g.AntiAliasing switch { AntiAliasing.Fxaa => "FXAA", AntiAliasing.Msaa2 => "MSAA 2X", AntiAliasing.Msaa4 => "MSAA 4X", _ => "OFF" },
                    "Smooths jagged edges. FXAA is nearly free; MSAA is sharper and costs more.", Adjustable: true),
                Adjust: d => Set(g with { AntiAliasing = (AntiAliasing)Wrap((int)g.AntiAliasing + d, 4) })),
            new("crowdsize", new MenuItem("CROWD", $"{g.Crowd.ToString().ToUpperInvariant()} · {counts[g.Crowd]}",
                    "How many people are in the audience.", Adjustable: true),
                Adjust: d => Set(g with { Crowd = (CrowdTier)Wrap((int)g.Crowd + d, 3) })),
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
                Adjust: d => Set(g with { HighwayEffects = (EffectsLevel)Wrap((int)g.HighwayEffects + d, 3) })),
        };
        list.Insert(list.FindIndex(e => e.Id == "crowdsize") + 1, CrowdModeEntry());
        list.Add(new("back", new MenuItem("BACK"), GraphicsBack));
        return list;
    }

    /// <summary>◀ ▶ on a short list goes around: pressing a row over and over reaches every choice instead of sticking at the last.</summary>
    private static int Wrap(int i, int count) => (i % count + count) % count;

    private static T StepIn<T>(T[] values, T current, int d)
    {
        var i = Array.IndexOf(values, current);
        return values[Wrap((i < 0 ? 0 : i) + d, values.Length)];
    }

    // --- Settings → DISPLAY --------------------------------------------------------

    /// <summary>The ways to show the game, in the order they're offered.</summary>
    private static readonly (Game.WindowMode Mode, string Label, string Hint)[] WindowModes =
    {
        (Game.WindowMode.Fullscreen, "FULLSCREEN", "The whole screen, just for the game. Best for a TV, and for the least delay."),
        (Game.WindowMode.Borderless, "BORDERLESS", "Fills the screen, and lets you switch to other apps and monitors quickly."),
        (Game.WindowMode.Windowed, "WINDOWED", "In a window you can move and resize."),
    };

    private List<MenuEntry> DisplayEntries()
    {
        var g = _graphics;
        void Set(GraphicsConfig next)
        {
            _graphics = next;
            ApplyGraphics();
        }

        var at = Math.Max(0, Array.FindIndex(WindowModes, w => w.Mode == g.WindowMode));
        void StepMode(int d) => SetWindowMode(WindowModes[Wrap(at + d, WindowModes.Length)].Mode);
        var list = new List<MenuEntry>
        {
            new("window", new MenuItem("SCREEN MODE", WindowModes[at].Label, WindowModes[at].Hint + " F11 switches between a window and the full screen any time.", Adjustable: true),
                () => StepMode(1), StepMode),
        };
        if (MonitorEntry() is { } monitor)
        {
            list.Add(monitor);
        }

        if (g.WindowMode == Game.WindowMode.Windowed)
        {
            list.Add(new("resolution", new MenuItem("WINDOW SIZE", g.Resolution.Length == 0 ? "AUTO" : g.Resolution.Replace("x", " × "),
                    "The window's size. Fullscreen and borderless use your screen's own resolution.", Adjustable: true),
                Adjust: d => Set(g with { Resolution = StepIn(GraphicsConfig.Resolutions, g.Resolution, d) })));
        }

        list.Add(SyncEntry(g, Set));
        list.Add(new("fps", new MenuItem("FRAME RATE CAP", g.FpsCap == 0 ? "UNLIMITED" : $"{g.FpsCap} FPS",
                "Caps how often the screen is drawn, to save power or keep fans quiet. Timing is judged the same at any frame rate.", Adjustable: true),
            Adjust: d => Set(g with { FpsCap = StepIn(GraphicsConfig.FpsCaps, g.FpsCap, d) })));
        return list;
    }

    /// <summary>MONITOR, with more than one plugged in: the game moves there as it's picked.</summary>
    private MenuEntry? MonitorEntry()
    {
        var count = DisplayServer.GetScreenCount();
        if (count < 2)
        {
            return null;
        }

        var on = Math.Clamp(DisplayServer.WindowGetCurrentScreen(), 0, count - 1);
        var size = DisplayServer.ScreenGetSize(on);
        void Step(int d)
        {
            _graphics = _graphics with { Monitor = Wrap(on + d, count) + 1 };
            (_appliedWindow, _appliedMonitor) = ("moving", -1); // go there even if it's the last one picked: the window may have been dragged off it
            ApplyGraphics();
        }

        return new MenuEntry("monitor", new MenuItem("MONITOR", $"{on + 1} OF {count}  ·  {size.X} × {size.Y}",
            "Which screen or TV the game is on. It moves as you pick, and opens there next time.", Adjustable: true), () => Step(1), Step);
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
                var next = CrowdModes[Wrap(i + d, CrowdModes.Length)].Mode;
                _settings.CrowdMode = next;
                _stage.CrowdMode = next;
                _settings.Save();
            });
    }
}
