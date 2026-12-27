using System;
using Godot;

namespace Riffover.UI;

/// <summary>
/// "SETTING THE STAGE": covers the window from the first frame until the stage can be drawn without a hitch
/// (Boot.cs, Main.Warmup.cs), then fades away. The five fret colors light up in turn, so it's plain the game is working.
/// </summary>
public partial class LoadingScreen : CanvasLayer
{
    private const double FadeSec = 0.35;

    /// <summary>After this long, say why it's taking a while.</summary>
    private const double SlowSec = 4;

    /// <summary>The one that's up, or null.</summary>
    public static LoadingScreen? Current { get; private set; }

    private Control _root = null!;
    private Drawn _dots = null!;
    private Label _slow = null!;
    private double _clock;
    private double _leaving = -1;

    public override void _EnterTree() => Current = this;

    public override void _ExitTree()
    {
        if (Current == this)
        {
            Current = null;
        }
    }

    public override void _Ready()
    {
        Layer = 100; // over the whole HUD
        ProcessMode = ProcessModeEnum.Always;
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var back = new ColorRect { Color = Brand.Ink, MouseFilter = Control.MouseFilterEnum.Ignore };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(back);

        Line(Brand.Text("SETTING THE STAGE", Brand.Display, 52, Brand.Paper, HorizontalAlignment.Center), -72, 72);
        _dots = new Drawn { MouseFilter = Control.MouseFilterEnum.Ignore, Paint = DrawDots };
        Line(_dots, 18, 28);
        _slow = Brand.Text("The first start gets your graphics card ready, so it takes the longest. The next one is quicker.", Brand.Sans, 18, Brand.Dim, HorizontalAlignment.Center);
        _slow.Modulate = Colors.Transparent;
        Line(_slow, 72, 28);
    }

    /// <summary>A full-width row, this far below the middle of the window.</summary>
    private void Line(Control c, float y, float height)
    {
        c.SetAnchorsPreset(Control.LayoutPreset.HcenterWide);
        (c.OffsetLeft, c.OffsetRight, c.OffsetTop, c.OffsetBottom) = (0, 0, y, y + height);
        _root.AddChild(c);
    }

    /// <summary>The stage is ready: fade out, then go.</summary>
    public void Leave()
    {
        if (_leaving < 0)
        {
            _leaving = _clock;
            _root.MouseFilter = Control.MouseFilterEnum.Ignore;
        }
    }

    public override void _Process(double delta)
    {
        _clock += Math.Min(delta, 0.1); // after a slow frame it carries on from where it was
        _dots.QueueRedraw();
        _slow.Modulate = new Color(1, 1, 1, (float)Math.Clamp((_clock - SlowSec) / 0.5, 0, 1));
        if (_leaving < 0)
        {
            return;
        }

        var left = 1 - (_clock - _leaving) / FadeSec;
        if (left <= 0)
        {
            QueueFree();
            return;
        }

        _root.Modulate = new Color(1, 1, 1, (float)left);
    }

    private void DrawDots(Drawn d)
    {
        const float gap = 38, radius = 8;
        for (var i = 0; i < Stage.StageScene.LaneColors.Length; i++)
        {
            // A slow wave from green to orange and round again: no flashing.
            var wave = 0.5f + 0.5f * MathF.Sin((float)_clock * 3.2f - i * 0.8f);
            var c = Stage.StageScene.LaneColors[i];
            d.DrawCircle(new Vector2(d.Size.X / 2 + (i - 2) * gap, d.Size.Y / 2), radius * (0.8f + 0.2f * wave), new Color(c.R, c.G, c.B, 0.25f + 0.75f * wave), antialiased: true);
        }
    }
}
