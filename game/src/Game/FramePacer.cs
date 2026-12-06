using System;
using Godot;

namespace Riffover.Game;

/// <summary>
/// Keeps input timing independent of the frame rate. Godot reads the OS's input once per main-loop
/// iteration and stamps it then, so if the loop only ran at the frame rate, a 30 fps cap would stamp
/// presses up to 33 ms late. Instead the loop always runs at <see cref="InputHz"/> and this node, which
/// processes last, draws a frame only when one is due (the cap, or the screen's refresh with VSync).
/// VSync uses mailbox presentation where the driver has it, so drawing never blocks the loop.
/// Variable refresh (G-SYNC, FreeSync) presents each frame in order as soon as it's drawn, paced just
/// under the screen's refresh rate (<see cref="GraphicsConfig.VrrCap"/>), so the screen refreshes when
/// a frame arrives: no tearing, and no wait for the next fixed refresh.
/// The stage skips its per-frame work on iterations that don't draw (<see cref="DrawThisFrame"/>).
/// </summary>
public partial class FramePacer : Node
{
    /// <summary>How often input is read, whatever the frame rate.</summary>
    public const int InputHz = 240;

    /// <summary>True on main-loop iterations that end with a drawn frame.</summary>
    public static bool DrawThisFrame { get; private set; } = true;

    private double _interval; // seconds between frames; 0 = every iteration (the engine's own loop)
    private double _next;
    private bool _paced;
    private bool _precise;
    private double _target;

    /// <summary>
    /// While a song is on: read input at <see cref="InputHz"/>. Otherwise (menus) the loop runs at the
    /// frame rate, which saves power.
    /// </summary>
    public bool Precise
    {
        get => _precise;
        set
        {
            if (_precise == value)
            {
                return;
            }

            _precise = value;
            ApplyLoopRate();
        }
    }

    private void ApplyLoopRate() =>
        Engine.MaxFps = !_paced ? 0 : _precise ? Math.Max(InputHz, (int)Math.Ceiling(_target)) : (int)Math.Ceiling(_target);

    public FramePacer()
    {
        ProcessPriority = int.MaxValue; // after everything else has updated
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>Applies a frame rate cap (0 = none), VSync, and variable refresh (with VSync).</summary>
    public void Configure(int fpsCap, bool vsync, bool vrr = false)
    {
        var refresh = DisplayServer.ScreenGetRefreshRate();
        if (refresh <= 0)
        {
            refresh = 60;
        }

        vrr = vrr && vsync;
        var top = vrr ? GraphicsConfig.VrrCap(refresh) : refresh;
        var target = fpsCap > 0 ? fpsCap : vsync ? top : 0;
        if (vsync && fpsCap > 0)
        {
            target = Math.Min(fpsCap, top);
        }

        _paced = target > 0;
        _target = target;
        _interval = _paced ? 1.0 / target : 0;
        // Variable refresh wants every frame shown in order the moment it's ready (FIFO under the cap never queues);
        // fixed VSync uses mailbox so a late frame never holds up the loop.
        DisplayServer.WindowSetVsyncMode(!vsync ? DisplayServer.VSyncMode.Disabled
            : vrr ? DisplayServer.VSyncMode.Enabled
            : _paced ? DisplayServer.VSyncMode.Mailbox : DisplayServer.VSyncMode.Enabled);
        ApplyLoopRate();
        RenderingServer.RenderLoopEnabled = !_paced;
        _next = Time.GetTicksUsec() / 1e6;
        DrawThisFrame = true;
    }

    /// <summary>Called first thing each iteration (from Main): decides whether this one draws.</summary>
    public void BeginIteration()
    {
        if (!_paced)
        {
            DrawThisFrame = true;
            return;
        }

        var now = Time.GetTicksUsec() / 1e6;
        DrawThisFrame = now >= _next - 0.0005;
        if (DrawThisFrame)
        {
            // Stay on the grid; if we fell far behind (a hitch), restart from now.
            _next = now - _next > _interval ? now + _interval : _next + _interval;
        }
    }

    public override void _Process(double delta)
    {
        if (_paced && DrawThisFrame)
        {
            RenderingServer.ForceDraw(true);
        }
    }
}
