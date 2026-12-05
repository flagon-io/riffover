using System;
using Godot;

namespace Riffover.UI;

/// <summary>
/// The multiplier beside the highway: a small tile left of the crowd rail's cap, at the strike line,
/// so the 1×–4× step and the streak's progress to the next one read without looking away from the
/// notes. The crowd and Surge meters themselves are on the highway's rails (StageScene.Rails.cs).
/// </summary>
public partial class Hud
{
    private const float MultW = 74, MultH = 62;
    private Drawn _railMult = null!;
    private int _railMultShown = 1;
    private double _railMultAt = -10;

    private void BuildRailHud()
    {
        _railMult = Paint(new Vector2(MultW, MultH + 22), DrawRailMult);
        _railMult.Visible = false;
        _scoreHud.AddChild(_railMult);
    }

    /// <summary>Follows the highway: the tile's right edge stays clear of the crowd rail's cap.</summary>
    private void ProcessRails()
    {
        _railMult.Visible = _m.RailsKnown;
        if (!_m.RailsKnown)
        {
            return;
        }

        if (_m.Multiplier != _railMultShown)
        {
            _railMultAt = _m.Multiplier > _railMultShown ? _clock : -10;
            _railMultShown = _m.Multiplier;
        }

        var size = _railMult.CustomMinimumSize;
        _railMult.Size = size;
        _railMult.Position = new Vector2(_m.RailCapLeft.X - 30 - MultW, _m.RailCapLeft.Y - 4 - MultH / 2).Round();
        _railMult.QueueRedraw();
    }

    private void DrawRailMult(Drawn d)
    {
        var m = _m;
        var surge = m.SurgeActive;
        var baseMult = Math.Clamp(surge ? m.Multiplier / 2 : m.Multiplier, 1, 4);
        var full = baseMult >= 4;
        var ink = surge ? SurgeBlue : Brand.Amber;

        // A small pop when the multiplier steps up.
        var pt = (float)Math.Clamp((_clock - _railMultAt) / 0.25, 0, 1);
        var pop = 1 + 0.1f * (1 - pt) * (1 - pt);
        d.DrawSetTransform(new Vector2(MultW, MultH) / 2 * (1 - pop), 0, new Vector2(pop, pop));

        var box = new Rect2(0, 0, MultW, MultH);
        const float cut = 10;
        d.DrawColoredPolygon(CutShape(box, cut), new Color(Brand.Ink, 0.78f));
        DrawCutOutline(d, box, cut, full || surge ? new Color(ink, 0.7f) : new Color(1, 1, 1, 0.15f));
        if (full || surge)
        {
            // The chip marks it live: the top step, or Surge doubling it.
            var k = cut * 0.55f;
            d.DrawColoredPolygon(new[] { new Vector2(MultW, MultH - k), new Vector2(MultW, MultH), new Vector2(MultW - k, MultH) }, ink);
        }

        var font = Brand.Display;
        var text = $"{Math.Clamp(m.Multiplier, 1, 8)}×";
        var ts = font.GetStringSize(text, HorizontalAlignment.Left, -1, 30);
        d.DrawString(font, new Vector2((MultW - ts.X) / 2, 37), text, HorizontalAlignment.Left, -1, 30, ink);

        // The streak's progress to the next step: ten notches, all lit at the top step.
        var lit = full ? 10 : m.Streak % 10;
        const float pad = 10, gap = 2;
        var w = (MultW - pad * 2 - gap * 9) / 10;
        for (var i = 0; i < 10; i++)
        {
            var r = new Rect2(pad + i * (w + gap), 46, w, 6);
            d.DrawRect(r, i < lit ? ink : new Color(1, 1, 1, 0.16f));
        }

        d.DrawSetTransform(Vector2.Zero);
        if (m.NoFail)
        {
            // The crowd rail can't end the song: say so beside it.
            const string nf = "NO FAIL";
            var ns = Brand.MonoTracked.GetStringSize(nf, HorizontalAlignment.Left, -1, 10);
            d.DrawString(Brand.MonoTracked, new Vector2(MultW - ns.X, MultH + 16), nf, HorizontalAlignment.Left, -1, 10, new Color(1, 1, 1, 0.6f));
        }
    }

    /// <summary>Riffover's cut: a rect with its top-left and bottom-right corners cut off at 45°.</summary>
    private static Vector2[] CutShape(Rect2 r, float c) => new[]
    {
        new Vector2(r.Position.X, r.Position.Y + c), new Vector2(r.Position.X + c, r.Position.Y), new Vector2(r.End.X, r.Position.Y),
        new Vector2(r.End.X, r.End.Y - c), new Vector2(r.End.X - c, r.End.Y), new Vector2(r.Position.X, r.End.Y),
    };

    private static void DrawCutOutline(Drawn d, Rect2 r, float c, Color color)
    {
        var inner = r.Grow(-0.5f);
        var pts = CutShape(inner, c - 0.3f);
        var closed = new Vector2[pts.Length + 1];
        pts.CopyTo(closed, 0);
        closed[^1] = pts[0];
        d.DrawPolyline(closed, color, 1, true);
    }
}
