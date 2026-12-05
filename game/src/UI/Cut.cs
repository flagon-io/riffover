using System;
using Godot;

namespace Riffover.UI;

/// <summary>
/// Riffover's signature shape, shared with the website (web/app/globals.css, "The cut"): a near-rectangle
/// with its top-left and bottom-right corners cut off at 45°. The focus band, part cards, keycaps, HUD boxes,
/// buttons and toasts all use it.
///
/// Sizes are small and proportional, never chunky (at the 1280x720 layout): <see cref="Xs"/> for keycaps and
/// tags, <see cref="Sm"/> for buttons and fields, <see cref="Md"/> for compact bands and HUD boxes,
/// <see cref="Lg"/> for big menu bands and panels, <see cref="Xl"/> for the part cards. A corner that sits
/// against something (a band running off the screen's edge, a slab with an accent edge) stays square.
///
/// The accent is the chip: the cut-off piece, echoed as a small detached triangle tucked into the bottom-right
/// corner, about half the cut's size, so a clear gap runs between it and the cut. It marks what's live: the focus band, the primary button, a toast.
/// </summary>
public static class Cut
{
    public const float Xs = 4, Sm = 8, Md = 10, Lg = 14, Xl = 18;

    /// <summary>The least gap between a shape's cut and its chip, measured square to the cut.</summary>
    public const float ChipGap = 2f;

    /// <summary>The chip's legs as a share of the cut: about half, so it reads as a piece set apart, not a groove.</summary>
    public const float ChipShare = 0.55f;

    /// <summary>The outline of a cut rect, clockwise from the top-left; a cut of 0 leaves that corner square.</summary>
    public static Vector2[] Points(Rect2 r, float tl, float br)
    {
        tl = Math.Clamp(tl, 0, Math.Min(r.Size.X, r.Size.Y));
        br = Math.Clamp(br, 0, Math.Min(r.Size.X, r.Size.Y));
        var (x0, y0, x1, y1) = (r.Position.X, r.Position.Y, r.End.X, r.End.Y);
        var pts = new System.Collections.Generic.List<Vector2>(6);
        if (tl > 0)
        {
            pts.Add(new Vector2(x0, y0 + tl));
            pts.Add(new Vector2(x0 + tl, y0));
        }
        else
        {
            pts.Add(new Vector2(x0, y0));
        }

        pts.Add(new Vector2(x1, y0));
        if (br > 0)
        {
            pts.Add(new Vector2(x1, y1 - br));
            pts.Add(new Vector2(x1 - br, y1));
        }
        else
        {
            pts.Add(new Vector2(x1, y1));
        }

        pts.Add(new Vector2(x0, y1));
        return pts.ToArray();
    }

    /// <summary>The same shape grown by d on every side, its cuts kept parallel (for glows and rings).</summary>
    public static Rect2 Grow(Rect2 r, float d, ref float tl, ref float br)
    {
        // Moving a 45° cut out by d square to itself lengthens it by d(2 - √2) along each edge.
        const float k = 2 - 1.41421356f;
        if (tl > 0)
        {
            tl += d * k;
        }

        if (br > 0)
        {
            br += d * k;
        }

        return r.Grow(d);
    }

    public static void Fill(CanvasItem ci, Rect2 r, float cut, Color color, bool flushTl = false, bool flushBr = false)
    {
        if (r.Size.X <= 0 || r.Size.Y <= 0)
        {
            return;
        }

        ci.DrawColoredPolygon(Points(r, flushTl ? 0 : cut, flushBr ? 0 : cut), color);
    }

    /// <summary>A crisp line along the inside of the shape, cuts included.</summary>
    public static void Outline(CanvasItem ci, Rect2 r, float cut, Color color, float width = 1, bool flushTl = false, bool flushBr = false)
    {
        var tl = flushTl ? 0 : cut;
        var br = flushBr ? 0 : cut;
        var inner = Grow(r, -width / 2, ref tl, ref br);
        var pts = Points(inner, tl, br);
        var closed = new Vector2[pts.Length + 1];
        pts.CopyTo(closed, 0);
        closed[^1] = pts[0];
        ci.DrawPolyline(closed, color, width, true);
    }

    /// <summary>The chip: the cut-off piece of a shape's bottom-right corner, a hairline gap out from the cut.</summary>
    public static void Chip(CanvasItem ci, Rect2 r, float cut, Color color, Vector2 nudge = default)
    {
        var k = Math.Min(cut - ChipGap * 1.41421356f, cut * ChipShare);
        if (k <= 1)
        {
            return;
        }

        var e = r.End + nudge;
        ci.DrawColoredPolygon(new[] { new Vector2(e.X, e.Y - k), e, new Vector2(e.X - k, e.Y) }, color);
    }

    /// <summary>
    /// A StyleBoxFlat in the cut shape: Godot draws a one-step corner as a straight 45° bevel, border included.
    /// </summary>
    public static StyleBoxFlat Box(Color bg, float cut, Color? border = null, int borderWidth = 1, bool flushTl = false, bool flushBr = false)
    {
        var s = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border ?? bg,
            CornerDetail = 1,
            AntiAliasing = true,
            CornerRadiusTopLeft = flushTl ? 0 : (int)cut,
            CornerRadiusBottomRight = flushBr ? 0 : (int)cut,
        };
        if (border != null)
        {
            s.SetBorderWidthAll(borderWidth);
        }

        return s;
    }

    /// <summary>Draws the chip past a control's bottom-right corner, after it draws itself (a primary button, a toast).</summary>
    public static void AddChip(Control c, float cut, Func<Color?> color)
    {
        c.Draw += () =>
        {
            if (color() is { } col)
            {
                Chip(c, new Rect2(Vector2.Zero, c.Size), cut, col);
            }
        };
    }
}
