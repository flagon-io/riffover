using System;
using Godot;

namespace Riffover.UI;

/// <summary>
/// The website's design language (web/app/globals.css): Anton for display type, Instrument Sans
/// for UI text, ink/night/panel backgrounds, amber and hot-pink accents, lane colors.
/// </summary>
public static class Brand
{
    public static readonly Color Ink = new("06040a");
    public static readonly Color Night = new("0d0a14");
    public static readonly Color Panel = new("15111d");
    public static readonly Color Paper = new("f2f0ec");
    public static readonly Color Amber = new("ffb22e");
    public static readonly Color AmberHot = new("ffc85c");
    public static readonly Color Hot = new("ff2e88");
    public static readonly Color Violet = new("8b5cf6");
    public static readonly Color Green = new("3ddc84");

    /// <summary>
    /// Each seat's color in a band: amber for player 1, hot pink for player 2, then violet and cyan
    /// (Expert+'s violet and a blue from the gems), all bright enough for type on the dark stage.
    /// </summary>
    private static readonly Color[] SeatInks = { AmberHot, Hot, new("b36bff"), new("3fd0ff") };

    public static Color SeatInk(int seat) => SeatInks[Math.Clamp(seat, 0, SeatInks.Length - 1)];

    /// <summary>A seat's stars and fills: player 1's are the deeper amber.</summary>
    public static Color SeatFill(int seat) => seat == 0 ? Amber : SeatInk(seat);

    /// <summary>Destructive actions: the confirmation dialog's edge and its DELETE button.</summary>
    public static readonly Color Danger = new("ff4d5e");
    public static readonly Color Dim = new(1, 1, 1, 0.62f);
    public static readonly Color Faint = new(1, 1, 1, 0.4f);

    private static Font? _display;
    private static Font? _sans;
    private static Font? _sansBold;

    /// <summary>Anton: tall condensed display face for titles and numbers.</summary>
    public static Font Display => _display ??= GD.Load<FontFile>("res://assets/fonts/Anton-Regular.ttf");

    public static Font Sans => _sans ??= SansWeight(500);

    public static Font SansBold => _sansBold ??= SansWeight(700);

    private static Font? _tracked;
    private static Font? _mono;

    /// <summary>Geist Mono, the site's font-mono: scores and counters (tabular digits).</summary>
    public static Font Mono => _mono ??= GD.Load<FontFile>("res://assets/fonts/GeistMono.woff2");

    private static Font? _monoTracked;

    /// <summary>Mono with wide tracking, for the site's tiny "SCORE"/"STREAK" labels.</summary>
    public static Font MonoTracked => _monoTracked ??= new FontVariation { BaseFont = Mono, SpacingGlyph = 2 };

    /// <summary>The site's HUD box (web/components/stage): border-white/15, bg-black/55, in the small cut.</summary>
    public static StyleBoxFlat HudBox()
    {
        var s = Cut.Box(new Color(0, 0, 0, 0.55f), Cut.Sm, new Color(1, 1, 1, 0.15f));
        s.ContentMarginLeft = 14;
        s.ContentMarginRight = 14;
        s.ContentMarginTop = 7;
        s.ContentMarginBottom = 7;
        return s;
    }

    /// <summary>Bold sans with wide letter spacing, for eyebrows and keycaps.</summary>
    public static Font Tracked => _tracked ??= new FontVariation { BaseFont = SansBold, SpacingGlyph = 3 };

    private static Font SansWeight(int weight)
    {
        var file = GD.Load<FontFile>("res://assets/fonts/InstrumentSans.ttf");
        var v = new FontVariation { BaseFont = file };
        v.VariationOpentype = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), weight } };
        return v;
    }

    /// <summary>Rasterizes an SVG from the project at a given pixel width (crisp at any size).</summary>
    /// The SVG has to ship as a file: its .import says importer="keep", or the export leaves only the
    /// imported texture and this reads an empty string. Missing, it warns and draws nothing instead of erroring.
    public static ImageTexture? SvgTexture(string resPath, float width)
    {
        var svg = FileAccess.GetFileAsString(resPath);
        if (string.IsNullOrEmpty(svg))
        {
            GD.PushWarning($"{resPath} isn't in this build (set its importer to keep).");
            return null;
        }

        var probe = new Image();
        probe.LoadSvgFromString(svg, 1f);
        var scale = width / Math.Max(1, probe.GetWidth());
        var img = new Image();
        img.LoadSvgFromString(svg, scale);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>A dark panel in the large cut, with a hairline border along every edge and both cuts.</summary>
    public static StyleBoxFlat PanelStyle(float alpha = 0.82f, Color? border = null, float cut = Cut.Lg)
    {
        var s = Cut.Box(new Color(Night, alpha), cut, border ?? new Color(1, 1, 1, 0.09f));
        s.ShadowColor = new Color(0, 0, 0, 0.55f);
        s.ShadowSize = 24;
        s.ContentMarginLeft = 22;
        s.ContentMarginRight = 22;
        s.ContentMarginTop = 18;
        s.ContentMarginBottom = 18;
        return s;
    }

    /// <summary>A button or tag in the small cut (the site's buttons and chips).</summary>
    public static StyleBoxFlat Pill(Color bg, Color? border = null)
    {
        var s = Cut.Box(bg, Cut.Sm, border ?? bg);
        s.ContentMarginLeft = 12;
        s.ContentMarginRight = 12;
        s.ContentMarginTop = 4;
        s.ContentMarginBottom = 4;
        return s;
    }

    public static Label Text(string text, Font font, int size, Color? color = null, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = new Label { Text = text, HorizontalAlignment = align, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontOverride("font", font);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? Colors.White);
        return l;
    }

    /// <summary>Small all-caps tracked label, like the site's Eyebrow component.</summary>
    public static Label Eyebrow(string text, Color? color = null, int size = 13)
    {
        return Text(text.ToUpperInvariant(), Tracked, size, color ?? Amber);
    }

    public static void Shadow(Label l, int size = 8, float alpha = 0.85f)
    {
        l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, alpha));
        l.AddThemeConstantOverride("outline_size", size);
    }
}
