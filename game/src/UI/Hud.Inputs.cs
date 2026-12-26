using System;
using System.Collections.Generic;
using Godot;
using Riffover.Game;

namespace Riffover.UI;

/// <summary>One player's controller as it's played: where their strike line is on screen, and what's pressed.</summary>
public sealed class InputView
{
    public Vector2 Left, Right;
    public bool Lefty, Drums;
    public Color[] Colors = Array.Empty<Color>();

    /// <summary>Per lane, 1 while held and fading just after.</summary>
    public float[] Lit = Array.Empty<float>();

    /// <summary>A strum just now: 1 down or -1 up, fading to 0.</summary>
    public float Strum;

    /// <summary>Presses that played nothing: extra strums, or taps with no note there.</summary>
    public int Extra;
}

/// <summary>
/// SHOW MY INPUTS: under each player's strike line, the frets they hold in their own colors, the strum bar going up or
/// down, and how many extra presses they've made. Also the results' MY TIMING graph, drawn in the dialog.
/// </summary>
public partial class Hud
{
    private Drawn _inputs = null!;
    private Drawn _timingGraph = null!;
    private Label _timingSays = null!;

    private void BuildInputs(Control root)
    {
        _inputs = Paint(Vector2.Zero, DrawInputs);
        _inputs.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_inputs);
    }

    private void ApplyInputs()
    {
        _inputs.Visible = _m.Inputs.Count > 0;
        if (_inputs.Visible)
        {
            _inputs.QueueRedraw();
        }
    }

    private void DrawInputs(Drawn d)
    {
        foreach (var v in _m.Inputs)
        {
            // As wide as most of the highway there, and never smaller than reads from a couch.
            var width = Math.Clamp((v.Right.X - v.Left.X) * 0.62f, 130, 250);
            var x0 = (v.Left.X + v.Right.X - width) / 2;
            var chip = Math.Clamp(width * 0.11f, 16, 26);
            var y = Math.Min(Math.Max(v.Left.Y, v.Right.Y) + 58, d.Size.Y - chip - 48);
            var box = new Rect2(x0 - 12, y - 10, width + 24, chip + (v.Drums ? 38 : 46));
            Cut.Fill(d, box, Cut.Md, new Color(Brand.Ink, 0.82f));
            Cut.Outline(d, box, Cut.Md, new Color(1, 1, 1, 0.15f));
            var gap = 6f;
            var w = (width - gap * 4) / 5;
            for (var l = 0; l < 5; l++)
            {
                var at = v.Lefty ? 4 - l : l;
                var r = new Rect2(x0 + at * (w + gap), y, w, chip);
                d.DrawRect(r, new Color(v.Colors[l], 0.16f + 0.84f * v.Lit[l]));
                d.DrawRect(r, new Color(v.Colors[l], 0.7f), false, 1.5f);
            }

            var below = y + chip + 7;
            if (!v.Drums)
            {
                // The strum bar: it jumps the way it was pushed.
                var hit = Math.Abs(v.Strum);
                d.DrawRect(new Rect2(x0, below + v.Strum * 3, width, 4), new Color(1, 1, 1, 0.2f + 0.8f * hit));
                below += 9;
            }

            var text = v.Extra == 0 ? "NO EXTRA PRESSES" : $"{v.Extra:N0} EXTRA";
            var ts = Brand.MonoTracked.GetStringSize(text, HorizontalAlignment.Left, -1, 13);
            d.DrawString(Brand.MonoTracked, new Vector2(x0 + (width - ts.X) / 2, below + 13), text, HorizontalAlignment.Left, -1, 13, new Color(1, 1, 1, v.Extra == 0 ? 0.55f : 0.9f));
        }
    }

    // --- MY TIMING ---------------------------------------------------------------------------------------------------

    private void BuildTimingGraph(VBoxContainer col, float width)
    {
        _timingGraph = Paint(new Vector2(width, 176), DrawTiming);
        col.AddChild(_timingGraph);
        _timingSays = Lines(Brand.Text("", Brand.SansBold, 17), width, 3);
        col.AddChild(_timingSays);
    }

    private void ApplyTimingGraph(TimingReport? r)
    {
        _timingGraph.Visible = _timingSays.Visible = r != null;
        if (r != null)
        {
            _timingSays.Text = r.Says;
            _timingSays.VerticalAlignment = VerticalAlignment.Center;
            _timingGraph.QueueRedraw();
        }
    }

    /// <summary>A bar per 5 ms, early on the left. The band is the perfect window; the bright line is where the hits center.</summary>
    private void DrawTiming(Drawn d)
    {
        if (_m.Dialog?.Timing is not { } r)
        {
            return;
        }

        var size = d.Size;
        const float top = 22, axis = 22;
        var baseline = size.Y - axis;
        float X(double ms) => (float)((ms + r.HitMs) / (2.0 * r.HitMs) * size.X);

        d.DrawRect(new Rect2(X(-r.PerfectMs), top, X(r.PerfectMs) - X(-r.PerfectMs), baseline - top), new Color(1, 1, 1, 0.07f));
        var most = 1;
        foreach (var n in r.Bins)
        {
            most = Math.Max(most, n);
        }

        var step = size.X / r.Bins.Count;
        for (var i = 0; i < r.Bins.Count; i++)
        {
            if (r.Bins[i] > 0)
            {
                var h = Math.Max(3, (baseline - top - 6) * r.Bins[i] / most);
                d.DrawRect(new Rect2(i * step + 1, baseline - h, step - 2, h), Brand.Amber);
            }
        }

        d.DrawLine(new Vector2(0, baseline), new Vector2(size.X, baseline), new Color(1, 1, 1, 0.3f));
        d.DrawLine(new Vector2(X(0), top), new Vector2(X(0), baseline + 4), new Color(1, 1, 1, 0.45f));
        var cx = X(Math.Clamp(r.CenterMs, -r.HitMs, r.HitMs));
        d.DrawLine(new Vector2(cx, top - 2), new Vector2(cx, baseline), Colors.White, 2);

        void Label(string text, float x, float y, Color ink)
        {
            var w = Brand.MonoTracked.GetStringSize(text, HorizontalAlignment.Left, -1, 13).X;
            d.DrawString(Brand.MonoTracked, new Vector2(Math.Clamp(x - w / 2, 0, size.X - w), y), text, HorizontalAlignment.Left, -1, 13, ink);
        }

        var center = Math.Abs(r.CenterMs) < 8 ? "ON THE BEAT" : $"{Math.Abs(r.CenterMs)} MS {(r.CenterMs > 0 ? "LATE" : "EARLY")}";
        Label(center, cx, 13, Colors.White);
        var faint = new Color(1, 1, 1, 0.6f);
        Label($"{r.HitMs} EARLY", 0, size.Y - 3, faint);
        Label("PERFECT", X(0), size.Y - 3, faint);
        Label($"{r.HitMs} LATE", size.X, size.Y - 3, faint);
    }
}
