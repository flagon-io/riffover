using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>
/// Part select: after picking a song, a player picks an instrument, then a difficulty. Instruments
/// the game can't play yet are shown behind a "coming soon" ribbon. Laid out for one player's
/// column today; the eyebrow names the seat so more players can get their own columns later.
/// </summary>
public partial class Hud
{
    private const float PartCardWidth = 300;
    private const float PartCardHeight = 380;

    private Control _part = null!;
    private Label _partEyebrow = null!;
    private Label _partTitle = null!;
    private Label _partArtist = null!;
    private Label _partStepText = null!;
    private PanelContainer _partDiffCard = null!;
    private Label _partDiffEyebrow = null!;
    private readonly List<(PanelContainer Panel, Drawn Icon, Label Name, Label Blurb, Label Best, Drawn Ribbon)> _partCards = new();
    private readonly List<(PanelContainer Panel, Label Name, Label Notes, Label Best)> _partRows = new();

    private void BuildPart(Control root)
    {
        _part = Group(root);

        var header = Col(0);
        var eyebrowRow = Row(12);
        _partEyebrow = Brand.Eyebrow("");
        eyebrowRow.AddChild(_partEyebrow);
        _partStepText = Brand.Text("", Brand.Tracked, 13, Brand.Dim);
        eyebrowRow.AddChild(_partStepText);
        header.AddChild(eyebrowRow);
        _partTitle = Ellipsis(Brand.Text("", Brand.Display, 56), 900);
        Brand.Shadow(_partTitle, 10);
        header.AddChild(_partTitle);
        _partArtist = Ellipsis(Brand.Text("", Brand.Sans, 19, Brand.Dim), 900);
        header.AddChild(_partArtist);
        Place(_part, header, Control.LayoutPreset.TopLeft, new Vector2(64, 36));

        var back = BackButton();
        Place(_part, back, Control.LayoutPreset.TopRight, new Vector2(-64, 52), growLeft: true);

        var row = Row(24);
        for (var i = 0; i < 3; i++)
        {
            row.AddChild(PartCardView(i));
        }

        _partDiffCard = PartDifficultyView();
        row.AddChild(_partDiffCard);
        Place(_part, row, Control.LayoutPreset.TopLeft, new Vector2(64, 190));
    }

    private PanelContainer PartCardView(int index)
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(PartCardWidth, PartCardHeight), ClipContents = true };
        var col = Col(8);
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        var icon = Paint(new Vector2(PartCardWidth - 40, 150), d => DrawInstrument(d, index));
        col.AddChild(icon);
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        var name = Brand.Text("", Brand.Display, 40);
        col.AddChild(name);
        var blurb = Wrap(Brand.Text("", Brand.Sans, 15, Brand.Dim), PartCardWidth - 48);
        col.AddChild(blurb);
        var spacer = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        col.AddChild(spacer);
        var best = Wrap(Brand.Text("", Brand.SansBold, 13, Brand.Faint), PartCardWidth - 48);
        col.AddChild(best);
        panel.AddChild(col);

        // Overlays the whole card (a PanelContainer stacks its children); clipped to the card.
        var ribbon = Paint(Vector2.Zero, d => DrawRibbon(d, index));
        panel.AddChild(ribbon);

        Clickable(panel, () => Emit(UiKind.PartActivate, index), () => Emit(UiKind.PartHover, index));
        _partCards.Add((panel, icon, name, blurb, best, ribbon));
        return panel;
    }

    private PanelContainer PartDifficultyView()
    {
        var card = Card(560, 0.86f);
        card.CustomMinimumSize = new Vector2(560, PartCardHeight);
        var col = Col(8);
        _partDiffEyebrow = Brand.Eyebrow("Difficulty");
        col.AddChild(_partDiffEyebrow);
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        for (var i = 0; i < 4; i++)
        {
            var panel = new PanelContainer();
            var r = Row(10);
            var name = Brand.Text(Difficulties[i], Brand.Display, 28);
            name.CustomMinimumSize = new Vector2(160, 0);
            name.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(name);
            var notes = Brand.Text("", Brand.Mono, 13, Brand.Faint);
            notes.CustomMinimumSize = new Vector2(110, 0);
            notes.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(notes);
            var best = Brand.Text("", Brand.SansBold, 15, Colors.White, HorizontalAlignment.Right);
            best.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            best.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(best);
            panel.AddChild(r);
            col.AddChild(panel);
            var diff = i;
            Clickable(panel, () => Emit(UiKind.PartActivate, 100 + diff), () => Emit(UiKind.PartHover, 100 + diff));
            _partRows.Add((panel, name, notes, best));
        }

        var spacer = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        col.AddChild(spacer);
        var cta = Row(10);
        cta.AddChild(KeyCap("ENTER"));
        cta.AddChild(Brand.Text("START", Brand.Display, 26, Brand.Amber));
        cta.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        Clickable(cta, () => Emit(UiKind.Play));
        col.AddChild(cta);
        card.AddChild(col);
        return card;
    }

    private void ApplyPart()
    {
        var m = _m;
        var choosing = m.PartStep == 0;
        _partEyebrow.Text = $"{m.PartPlayer}  ·  CHOOSE YOUR PART".ToUpperInvariant();
        _partStepText.Text = choosing ? "·  INSTRUMENT" : "·  DIFFICULTY";
        _partTitle.Text = m.Title;
        _partArtist.Text = m.Artist;

        for (var i = 0; i < _partCards.Count; i++)
        {
            var (panel, icon, name, blurb, best, ribbon) = _partCards[i];
            var c = i < m.PartCards.Count ? m.PartCards[i] : null;
            panel.Visible = c != null && (choosing || i == m.PartIndex);
            if (c == null)
            {
                continue;
            }

            var on = i == m.PartIndex;
            name.Text = c.Name.ToUpperInvariant();
            name.AddThemeColorOverride("font_color", !c.Playable ? Brand.Faint : on ? Brand.AmberHot : Colors.White);
            blurb.Text = c.Playable ? c.Blurb : c.Soon;
            best.Text = c.Best;
            var border = on
                ? c.Playable ? new Color(Brand.Amber, 0.9f) : new Color(1, 1, 1, 0.45f)
                : new Color(1, 1, 1, 0.06f);
            var style = Brand.PanelStyle(on ? 0.92f : 0.82f, border, 16);
            style.BorderWidthLeft = style.BorderWidthRight = style.BorderWidthTop = style.BorderWidthBottom = on ? 2 : 1;
            style.ContentMarginLeft = style.ContentMarginRight = 24;
            style.ContentMarginTop = style.ContentMarginBottom = 20;
            panel.AddThemeStyleboxOverride("panel", style);
            icon.QueueRedraw();
            ribbon.QueueRedraw();
        }

        _partDiffCard.Visible = !choosing;
        if (choosing)
        {
            return;
        }

        _partDiffEyebrow.Text = m.PartIndex < m.PartCards.Count ? $"{m.PartCards[m.PartIndex].Name} difficulty" : "Difficulty";
        for (var i = 0; i < _partRows.Count; i++)
        {
            var (panel, name, notes, best) = _partRows[i];
            var r = i < m.PartRows.Count ? m.PartRows[i] : new PartRow(Difficulties[i], 0, "");
            var on = i == m.PartDifficulty;
            name.AddThemeColorOverride("font_color", on ? Brand.AmberHot : Colors.White);
            notes.Text = r.Notes > 0 ? $"{r.Notes} NOTES" : "";
            best.Text = r.Best;
            best.AddThemeColorOverride("font_color", r.Best.Length > 0 && r.Best != "—" ? Colors.White : Brand.Faint);
            var style = Brand.PanelStyle(on ? 0.75f : 0.3f, on ? new Color(Brand.Amber, 0.85f) : new Color(1, 1, 1, 0.05f), 10);
            style.ShadowSize = 0;
            style.ContentMarginLeft = style.ContentMarginRight = 16;
            style.ContentMarginTop = style.ContentMarginBottom = 10;
            panel.AddThemeStyleboxOverride("panel", style);
        }
    }

    /// <summary>A diagonal "COMING SOON" band across the card's top-right corner, on locked instruments.</summary>
    private void DrawRibbon(Drawn d, int index)
    {
        if (index >= _m.PartCards.Count || _m.PartCards[index] is not { Playable: false, Ribbon.Length: > 0 } card)
        {
            return;
        }

        const float band = 300;
        // The overlay sits inside the card's content margins (24, 20): reach out to the card's corner.
        d.DrawSetTransform(new Vector2(d.Size.X + 24 - 60, -20 + 60), Mathf.Pi / 4);
        d.DrawRect(new Rect2(-band / 2, -17, band, 34), card.Locked ? new Color(Brand.Hot, 0.95f) : new Color(Brand.Amber, 0.95f));
        d.DrawRect(new Rect2(-band / 2, -17, band, 2), new Color(1, 1, 1, 0.35f));
        d.DrawString(Brand.Tracked, new Vector2(-band / 2, 6), card.Ribbon, HorizontalAlignment.Center, band, card.Ribbon.Length > 12 ? 12 : 14, card.Locked ? Colors.White : Colors.Black);
        d.DrawSetTransform(Vector2.Zero, 0);
    }

    /// <summary>Simple line-art instrument icons, drawn so they scale and tint with state.</summary>
    private void DrawInstrument(Drawn d, int index)
    {
        var card = index < _m.PartCards.Count ? _m.PartCards[index] : null;
        var on = index == _m.PartIndex;
        var ink = card is { Playable: false } ? new Color(1, 1, 1, 0.28f) : on ? Brand.AmberHot : new Color(1, 1, 1, 0.85f);
        var fill = new Color(ink, ink.A * 0.14f);
        var c = d.Size / 2;
        switch (index)
        {
            case 0: // guitar: body, sound hole, neck, headstock, strings
                d.DrawSetTransform(c + new Vector2(0, 10), -0.6f);
                d.DrawCircle(new Vector2(0, 30), 30, fill);
                d.DrawCircle(new Vector2(0, -4), 22, fill);
                d.DrawArc(new Vector2(0, 30), 30, -0.25f, Mathf.Pi + 0.25f, 40, ink, 3, true);
                d.DrawArc(new Vector2(0, -4), 22, Mathf.Pi + 0.6f, Mathf.Tau - 0.6f, 32, ink, 3, true);
                d.DrawLine(new Vector2(-21, 12), new Vector2(-29, 23), ink, 3, true);
                d.DrawLine(new Vector2(21, 12), new Vector2(29, 23), ink, 3, true);
                d.DrawArc(new Vector2(0, 14), 8, 0, Mathf.Tau, 24, ink, 2.5f, true);
                d.DrawRect(new Rect2(-5, -86, 10, 66), fill);
                d.DrawRect(new Rect2(-5, -86, 10, 66), ink, false, 2.5f);
                d.DrawRect(new Rect2(-8, -104, 16, 18), ink);
                for (var s = -1; s <= 1; s++)
                {
                    d.DrawLine(new Vector2(s * 2.5f, -86), new Vector2(s * 2.5f, 46), new Color(ink, ink.A * 0.6f), 1, true);
                }

                d.DrawRect(new Rect2(-10, 44, 20, 4), ink);
                break;
            case 1: // drums: kick, two toms, a cymbal on a stand
                d.DrawCircle(c + new Vector2(0, 26), 36, fill);
                d.DrawArc(c + new Vector2(0, 26), 36, 0, Mathf.Tau, 48, ink, 3, true);
                d.DrawArc(c + new Vector2(0, 26), 12, 0, Mathf.Tau, 24, new Color(ink, ink.A * 0.6f), 2, true);
                Ellipse(d, c + new Vector2(-30, -22), 22, 9, ink, fill);
                Ellipse(d, c + new Vector2(30, -22), 22, 9, ink, fill);
                d.DrawLine(c + new Vector2(-52, -22), c + new Vector2(-52, -6), ink, 3, true);
                d.DrawLine(c + new Vector2(-8, -22), c + new Vector2(-8, -6), ink, 3, true);
                d.DrawLine(c + new Vector2(8, -22), c + new Vector2(8, -6), ink, 3, true);
                d.DrawLine(c + new Vector2(52, -22), c + new Vector2(52, -6), ink, 3, true);
                Ellipse(d, c + new Vector2(-30, -6), 22, 9, ink, null, Mathf.Pi);
                Ellipse(d, c + new Vector2(30, -6), 22, 9, ink, null, Mathf.Pi);
                d.DrawLine(c + new Vector2(84, 62), c + new Vector2(84, -50), ink, 2.5f, true);
                Ellipse(d, c + new Vector2(84, -52), 30, 6, ink, fill);
                break;
            default: // microphone: grille, body, stand
                d.DrawCircle(c + new Vector2(0, -34), 24, fill);
                d.DrawArc(c + new Vector2(0, -34), 24, 0, Mathf.Tau, 40, ink, 3, true);
                for (var g = -2; g <= 2; g++)
                {
                    var y = g * 8f;
                    var half = Mathf.Sqrt(24 * 24 - y * y) - 3;
                    d.DrawLine(c + new Vector2(-half, -34 + y), c + new Vector2(half, -34 + y), new Color(ink, ink.A * 0.5f), 1.5f, true);
                }

                var body = new[] { c + new Vector2(-14, -10), c + new Vector2(14, -10), c + new Vector2(8, 46), c + new Vector2(-8, 46) };
                d.DrawColoredPolygon(body, fill);
                d.DrawPolyline(new[] { body[0], body[1], body[2], body[3], body[0] }, ink, 3, true);
                d.DrawLine(c + new Vector2(0, 46), c + new Vector2(0, 66), ink, 3, true);
                d.DrawLine(c + new Vector2(-22, 68), c + new Vector2(22, 68), ink, 3, true);
                break;
        }

        d.DrawSetTransform(Vector2.Zero, 0);
    }

    private static void Ellipse(Drawn d, Vector2 center, float rx, float ry, Color ink, Color? fill, float sweep = Mathf.Tau)
    {
        const int n = 40;
        var pts = new Vector2[n + 1];
        for (var i = 0; i <= n; i++)
        {
            var a = sweep * i / n;
            pts[i] = center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
        }

        if (fill is { } f && sweep >= Mathf.Tau)
        {
            d.DrawColoredPolygon(pts[..n], f);
        }

        d.DrawPolyline(pts, ink, 3, true);
    }
}
