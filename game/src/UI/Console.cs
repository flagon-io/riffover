using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>
/// One button prompt in the bar along the bottom of every menu: a glyph and what it does.
/// Key is a keyboard key ("Enter", "Esc", "↑↓") or a fret/pad button: green, red, yellow,
/// blue, orange, yellow/blue, strum, start, select.
/// </summary>
public sealed record Prompt(string Key, string Label);

/// <summary>
/// The focus highlight shared by every list: a solid amber band with a slanted right edge that
/// slides to the focused row. It can bleed past its left edge so a list's band runs off the side
/// of the screen, like a console front end.
/// </summary>
public partial class FocusBand : Control
{
    private Rect2 _target;
    private Rect2 _cur;
    private bool _has;
    private bool _snap = true;

    // Frames left to jump straight to the target: rows are still being laid out after a screen opens.
    private int _settle = 3;

    /// <summary>How far past the target's left edge the band reaches.</summary>
    public float Bleed;

    /// <summary>Horizontal lean of the right edge, in pixels.</summary>
    public float Slant = 16f;

    public Color Fill = Brand.Amber;

    /// <summary>Seconds-ish it takes to settle (higher is snappier).</summary>
    public float Speed = 26f;

    public FocusBand()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>Moves the band to a rect in this control's coordinates; null hides it.</summary>
    public void Show(Rect2? rect)
    {
        if (rect is not { } r)
        {
            _has = false;
            _snap = true;
            QueueRedraw();
            return;
        }

        _target = r;
        if (!_has || _snap || _settle > 0)
        {
            _cur = r;
            _snap = false;
        }

        _has = true;
    }

    /// <summary>The next Show jumps instead of sliding (a screen just opened).</summary>
    public void Snap()
    {
        _snap = true;
        _settle = 3;
    }

    public override void _Process(double delta)
    {
        // A screen that was hidden opens with the band already in place, not sliding in from where it was.
        if (!IsVisibleInTree())
        {
            _settle = 3;
            return;
        }

        if (!_has)
        {
            return;
        }

        var k = _settle > 0 ? 1f : 1f - MathF.Exp(-(float)delta * Speed);
        _settle = Math.Max(0, _settle - 1);
        _cur = new Rect2(_cur.Position.Lerp(_target.Position, k), _cur.Size.Lerp(_target.Size, k));
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_has)
        {
            return;
        }

        var x0 = _cur.Position.X - Bleed;
        var x1 = _cur.End.X;
        var y0 = _cur.Position.Y;
        var y1 = _cur.End.Y;
        var s = Slant;

        // A soft glow, then the band, then a bright sheen along its top edge.
        for (var i = 3; i >= 1; i--)
        {
            var g = i * 4f;
            DrawColoredPolygon(new[] { new Vector2(x0, y0 - g), new Vector2(x1 + s + g, y0 - g), new Vector2(x1 + g, y1 + g), new Vector2(x0, y1 + g) },
                new Color(Fill, 0.05f * Fill.A));
        }

        DrawColoredPolygon(new[] { new Vector2(x0, y0), new Vector2(x1 + s, y0), new Vector2(x1, y1), new Vector2(x0, y1) }, Fill);
        DrawColoredPolygon(new[] { new Vector2(x0, y0), new Vector2(x1 + s, y0), new Vector2(x1 + s - 2 * s / Math.Max(1, y1 - y0), y0 + 2), new Vector2(x0, y0 + 2) },
            new Color(1, 1, 1, 0.35f * Fill.A));
    }
}

/// <summary>
/// A one-line label in a fixed-width box. It never resizes anything: text that doesn't fit is cut
/// with an ellipsis, or, while Active (focused), scrolls back and forth so all of it can be read.
/// </summary>
public partial class Marquee : Control
{
    private const float Speed = 70f;
    private const double Hold = 1.4;
    private double _t;

    public Label Label { get; }

    /// <summary>Scroll when the text overflows; otherwise it's ellipsized.</summary>
    public bool Active;

    public Marquee(Label label, float width)
    {
        Label = label;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(width, 0);
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddChild(label);
    }

    public string Text
    {
        get => Label.Text;
        set
        {
            if (Label.Text != value)
            {
                Label.Text = value;
                _t = 0;
            }
        }
    }

    public override Vector2 _GetMinimumSize() => new(0, Label.GetCombinedMinimumSize().Y);

    private float TextWidth()
    {
        var font = Label.GetThemeFont("font");
        var size = Label.GetThemeFontSize("font_size");
        return font.GetStringSize(Label.Text, HorizontalAlignment.Left, -1, size).X + Label.GetThemeConstant("outline_size") + 2;
    }

    public override void _Process(double delta)
    {
        var full = TextWidth();
        var overflow = full - Size.X;
        if (!Active || overflow <= 1 || !IsVisibleInTree())
        {
            _t = 0;
            if (!Label.ClipText)
            {
                Label.ClipText = true;
                Label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            }

            Label.Position = Vector2.Zero;
            Label.Size = Size;
            return;
        }

        _t += delta;
        Label.ClipText = false;
        Label.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
        Label.Size = new Vector2(full, Size.Y);

        // Hold, scroll to the end, hold, scroll back.
        var travel = overflow / Speed;
        var cycle = 2 * (Hold + travel);
        var t = _t % cycle;
        float x;
        if (t < Hold)
        {
            x = 0;
        }
        else if (t < Hold + travel)
        {
            x = (float)Ease((t - Hold) / travel) * overflow;
        }
        else if (t < 2 * Hold + travel)
        {
            x = overflow;
        }
        else
        {
            x = (1 - (float)Ease((t - 2 * Hold - travel) / travel)) * overflow;
        }

        Label.Position = new Vector2(-x, 0);
    }

    private static double Ease(double t) => t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2;
}

/// <summary>
/// Console-style button glyphs: keycaps for keys, colored gems for frets and pad buttons (the
/// five fret colors match an Xbox pad's A B Y X and LB, so one glyph reads for both).
/// </summary>
public static class Glyphs
{
    private static readonly Dictionary<string, (int Lane, string Letter)> Frets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["green"] = (0, "A"),
        ["red"] = (1, "B"),
        ["yellow"] = (2, "Y"),
        ["blue"] = (3, "X"),
        ["orange"] = (4, "LB"),
    };

    private static string KeyText(string key) => key.ToLowerInvariant() switch
    {
        "strum" => "▲▼",
        "start" => "START",
        "select" => "SELECT",
        _ => key.ToUpperInvariant(),
    };

    /// <summary>A control that draws the glyph for one key at the given height.</summary>
    public static Control Make(string key, float height = 24)
    {
        var parts = key.Split('/');
        if (parts.Length > 1 && Array.TrueForAll(parts, p => Frets.ContainsKey(p)))
        {
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 3);
            foreach (var p in parts)
            {
                row.AddChild(Make(p, height));
            }

            return row;
        }

        var d = new Drawn { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        if (Frets.TryGetValue(key, out var fret))
        {
            var w = fret.Letter.Length > 1 ? height * 1.5f : height;
            d.CustomMinimumSize = new Vector2(w, height);
            d.Paint = c => Gem(c, Stage.StageScene.LaneColors[fret.Lane], fret.Letter);
            return d;
        }

        var text = KeyText(key);
        var fontSize = (int)(height * 0.5f);
        var width = Brand.Tracked.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize).X + height * 0.7f;
        d.CustomMinimumSize = new Vector2(Math.Max(height, width), height);
        d.Paint = c => Cap(c, text, fontSize);
        return d;
    }

    private static void Gem(Drawn d, Color color, string letter)
    {
        var size = d.Size;
        var r = size.Y / 2;
        var rect = new Rect2(Vector2.Zero, size);
        var box = new StyleBoxFlat { BgColor = color };
        box.SetCornerRadiusAll((int)r);
        d.DrawStyleBox(box, rect);
        var fontSize = (int)(size.Y * (letter.Length > 1 ? 0.42f : 0.55f));
        var font = Brand.SansBold;
        var asc = font.GetAscent(fontSize) - font.GetDescent(fontSize);
        d.DrawString(font, new Vector2(0, size.Y / 2 + asc / 2 - 1), letter, HorizontalAlignment.Center, size.X, fontSize, new Color(0, 0, 0, 0.85f));
    }

    private static void Cap(Drawn d, string text, int fontSize)
    {
        var rect = new Rect2(Vector2.Zero, d.Size);
        var box = new StyleBoxFlat { BgColor = new Color(Brand.Paper, 0.92f) };
        box.SetCornerRadiusAll(4);
        box.BorderWidthBottom = 2;
        box.BorderColor = new Color(0.55f, 0.53f, 0.6f);
        d.DrawStyleBox(box, rect);
        var font = Brand.Tracked;
        var asc = font.GetAscent(fontSize) - font.GetDescent(fontSize);
        d.DrawString(font, new Vector2(1, d.Size.Y / 2 + asc / 2 - 1), text, HorizontalAlignment.Center, d.Size.X, fontSize, Brand.Ink);
    }
}
