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
        ProcessRailsSeats();
        _railMult.Visible = _m.RailsKnown && !_m.Recording && !_m.Editing; // RECORD and the editor score nothing
        if (!_railMult.Visible)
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

    private void DrawRailMult(Drawn d) => DrawRailMult(d, _m.Multiplier, _m.Streak, _m.SurgeActive, _railMultAt);

    /// <summary>The tile for one seat's multiplier (the other seats' are in Hud.Players.cs).</summary>
    private void DrawRailMult(Drawn d, int multiplier, int streak, bool surge, double steppedAt)
    {
        var m = _m;
        var baseMult = Math.Clamp(surge ? multiplier / 2 : multiplier, 1, 4);
        var full = baseMult >= 4;
        var ink = surge ? SurgeBlue : Brand.Amber;

        // A pop when the multiplier steps up (it has no banner of its own): it grows, and its outline flashes.
        var pt = (float)Math.Clamp((_clock - steppedAt) / 0.3, 0, 1);
        var flash = (1 - pt) * (1 - pt);
        var pop = 1 + 0.16f * flash;
        d.DrawSetTransform(new Vector2(MultW, MultH) / 2 * (1 - pop), 0, new Vector2(pop, pop));

        var box = new Rect2(0, 0, MultW, MultH);
        Cut.Fill(d, box, Cut.Md, new Color(Brand.Ink, 0.78f).Lerp(new Color(ink, 0.35f), flash * 0.6f));
        Cut.Outline(d, box, Cut.Md, (full || surge ? new Color(ink, 0.7f) : new Color(1, 1, 1, 0.15f)).Lerp(ink, flash));
        if (full || surge)
        {
            Cut.Chip(d, box, Cut.Md, ink); // live: the top step, or Surge doubling it
        }

        var font = Brand.Display;
        var text = $"{Math.Clamp(multiplier, 1, 8)}×";
        var ts = font.GetStringSize(text, HorizontalAlignment.Left, -1, 30);
        d.DrawString(font, new Vector2((MultW - ts.X) / 2, 37), text, HorizontalAlignment.Left, -1, 30, ink);

        // The streak's progress to the next step: ten notches, all lit at the top step.
        var lit = full ? 10 : streak % 10;
        const float pad = 10, gap = 2;
        var w = (MultW - pad * 2 - gap * 9) / 10;
        for (var i = 0; i < 10; i++)
        {
            var r = new Rect2(pad + i * (w + gap), 46, w, 6);
            d.DrawRect(r, i < lit ? ink : new Color(1, 1, 1, 0.16f));
        }

        d.DrawSetTransform(Vector2.Zero);
        if (m.NoFail && !m.Editing)
        {
            // The crowd rail can't end the song: say so beside it.
            const string nf = "NO FAIL";
            var ns = Brand.MonoTracked.GetStringSize(nf, HorizontalAlignment.Left, -1, 10);
            d.DrawString(Brand.MonoTracked, new Vector2(MultW - ns.X, MultH + 16), nf, HorizontalAlignment.Left, -1, 10, new Color(1, 1, 1, 0.6f));
        }
    }
}
