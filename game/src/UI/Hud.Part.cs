using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>
/// Part select: after picking a song, a player picks an instrument, then a difficulty. The
/// instruments are columns across the screen (three to six: bass, rhythm and keys only show up
/// when the song's chart has them; columns narrow and type shrinks to fit) with the focus band
/// sliding between them;
/// ones the game can't play yet carry a tag instead. Picking one opens its difficulties inside
/// its own column, and every column stays where it is: with more players, each seat picks in
/// its own column at the same time. With one player the other columns just dim.
/// </summary>
public partial class Hud
{
    private const float PartMaxColumnWidth = 352;
    private const float PartColumnGap = 24;
    private const float PartStageWidth = 1216 - Margin;
    private const int PartMaxColumns = 6;

    /// <summary>The current column width (set by <see cref="LayoutPart"/> for the number of instruments offered).</summary>
    private float PartColumnWidth = PartMaxColumnWidth;
    private int _partLayoutCount = -1;
    private float _partLayoutWidth;
    private const float PartHeight = 440;
    private const float PartDiffTop = 122;
    private const float PartDiffRowHeight = 60;
    private const float PartDiffRowHeightTight = 56; // five rows (a part with Expert+)
    private const int PartMaxRows = 5;

    /// <summary>The current difficulty row height: tighter when a part has five difficulties.</summary>
    private float PartRowHeight => _m.PartRows.Count > 4 ? PartDiffRowHeightTight : PartDiffRowHeight;

    private Control _part = null!;
    private Label _partEyebrow = null!;
    private Label _partTitle = null!;
    private Label _partArtist = null!;
    private Label _partStepText = null!;
    private Control _partDiff = null!;
    private Control _partCta = null!;
    private Label _partDiffEyebrow = null!;
    private FocusBand _partBand = null!, _partDiffBand = null!;
    private readonly List<(MarginContainer Column, Drawn Icon, Label Tag, Label Name, Label Blurb, Label Best)> _partCards = new();
    private readonly List<(Control Row, Label Name, Label Notes, Label Best, Drawn Meter)> _partRows = new();

    private void BuildPart(Control root)
    {
        _part = Group(root);
        Backdrop(_part, 0.86f, 0.82f, 0.6f);

        var header = Col(0);
        var eyebrowRow = Row(12);
        _partEyebrow = Brand.Eyebrow("");
        eyebrowRow.AddChild(_partEyebrow);
        _partStepText = Brand.Text("", Brand.Tracked, 15, Brand.Dim);
        eyebrowRow.AddChild(_partStepText);
        header.AddChild(eyebrowRow);
        _partTitle = Ellipsis(Brand.Text("", Brand.Display, 54), 900);
        Brand.Shadow(_partTitle, 10);
        header.AddChild(_partTitle);
        Place(_part, header, Control.LayoutPreset.TopLeft, new Vector2(Margin, 26));
        _partArtist = Ellipsis(Brand.Text("", Brand.SansBold, 18, Brand.Dim), 420);
        _partArtist.HorizontalAlignment = HorizontalAlignment.Right;
        Place(_part, _partArtist, Control.LayoutPreset.TopRight, new Vector2(-Margin, 84), growLeft: true);
        var rule = new ColorRect { Color = new Color(1, 1, 1, 0.09f), MouseFilter = Control.MouseFilterEnum.Ignore };
        rule.AnchorRight = 1;
        rule.OffsetTop = 120;
        rule.OffsetBottom = 121;
        _part.AddChild(rule);

        var stage = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(PartStageWidth, PartHeight) };
        _partBand = new FocusBand { CutSize = Cut.Xl, Speed = 22 };
        _partBand.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        stage.AddChild(_partBand);
        for (var i = 0; i < PartMaxColumns; i++)
        {
            stage.AddChild(PartColumn(i));
        }

        _partDiff = PartDifficultyView();
        stage.AddChild(_partDiff);
        _partSolo = PartSoloView();
        stage.AddChild(_partSolo);
        _partStage = stage;
        Place(_part, stage, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop + 6));
        BuildPartSeats();
    }

    private Control PartColumn(int index)
    {
        var column = new MarginContainer
        {
            Position = new Vector2(index * (PartColumnWidth + PartColumnGap), 0),
            Size = new Vector2(PartColumnWidth, PartHeight),
        };
        column.AddThemeConstantOverride("margin_left", 28);
        column.AddThemeConstantOverride("margin_right", 28);
        column.AddThemeConstantOverride("margin_top", 22);
        column.AddThemeConstantOverride("margin_bottom", 22);
        var col = Col(6);
        var tag = Brand.Text("", Brand.Tracked, 13, Brand.Hot);
        tag.CustomMinimumSize = new Vector2(0, 16);
        col.AddChild(tag);
        var icon = Paint(new Vector2(PartColumnWidth - 56, 170), d => DrawInstrument(d, index));
        col.AddChild(icon);
        col.AddChild(Gap(4));
        var name = Brand.Text("", Brand.Display, 48);
        col.AddChild(name);
        var blurb = Lines(Brand.Text("", Brand.Sans, 17, Brand.Dim), PartColumnWidth - 56, 4);
        col.AddChild(blurb);
        col.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        var best = Lines(Brand.Text("", Brand.Tracked, 13, Brand.Faint), PartColumnWidth - 56, 1);
        col.AddChild(best);
        column.AddChild(col);

        Clickable(column, () => Emit(UiKind.PartActivate, index), () => Emit(UiKind.PartHover, index));
        _partCards.Add((column, icon, tag, name, blurb, best));
        return column;
    }

    private Control PartDifficultyView()
    {
        // Sits inside the picked instrument's column (ApplyPart moves it there), under its name.
        var width = PartColumnWidth - 24;
        var view = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(0, PartDiffTop),
            Size = new Vector2(width, PartHeight - PartDiffTop),
        };
        _partDiffBand = new FocusBand { CutSize = Cut.Md };
        _partDiffBand.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        view.AddChild(_partDiffBand);
        _partDiffEyebrow = Brand.Eyebrow("Difficulty");
        _partDiffEyebrow.Position = new Vector2(28, 0);
        view.AddChild(_partDiffEyebrow);
        for (var i = 0; i < PartMaxRows; i++)
        {
            var row = new Control { Position = new Vector2(0, 26 + i * PartDiffRowHeight), Size = new Vector2(width, PartDiffRowHeight) };
            var name = Brand.Text(i < Difficulties.Length ? Difficulties[i] : "", Brand.Display, 32);
            name.Position = new Vector2(28, 4);
            row.AddChild(name);
            var diff = i;
            var meter = Paint(new Vector2(110, 5), d =>
            {
                var max = 1;
                foreach (var r in _m.PartRows)
                {
                    max = Math.Max(max, r.Notes);
                }

                var notes = diff < _m.PartRows.Count ? _m.PartRows[diff].Notes : 0;
                var kind = diff < _m.PartRows.Count ? _m.PartRows[diff].Kind : diff;
                DrawMeter(d, notes / (float)max, diff == _m.PartDifficulty ? Brand.Ink : DifficultyColors[Math.Clamp(kind, 0, DifficultyColors.Length - 1)]);
            });
            meter.Position = new Vector2(30, 46);
            meter.Size = new Vector2(110, 5);
            row.AddChild(meter);
            var notes = Brand.Text("", Brand.Mono, 14, Brand.Faint);
            notes.Position = new Vector2(150, 38);
            row.AddChild(notes);
            var best = Brand.Text("", Brand.SansBold, 16, Colors.White, HorizontalAlignment.Right);
            best.Position = new Vector2(width - 200, 14);
            best.Size = new Vector2(176, 20);
            row.AddChild(best);
            view.AddChild(row);
            Clickable(row, () => Emit(UiKind.PartActivate, 100 + diff), () => Emit(UiKind.PartHover, 100 + diff));
            _partRows.Add((row, name, notes, best, meter));
        }

        var cta = _partCta = Row(12);
        cta.AddChild(Glyphs.Make("Enter", 26));
        cta.AddChild(Brand.Text("START", Brand.Display, 30, Brand.Amber));
        cta.Position = new Vector2(28, 26 + 4 * PartDiffRowHeight + 14);
        Clickable(cta, () => Emit(UiKind.Play));
        view.AddChild(cta);
        return view;
    }

    /// <summary>
    /// Size the columns for <paramref name="count"/> instruments: as wide as they can be (at most
    /// the three-column width), with smaller type and a stacked difficulty row when narrow.
    /// </summary>
    private void LayoutPart(int count)
    {
        // With player 2 in, their panel takes the right of the screen and the columns share the rest.
        var stageWidth = PartColumnsWidth;
        if (count == _partLayoutCount && stageWidth == _partLayoutWidth)
        {
            return;
        }

        _partLayoutCount = count;
        _partLayoutWidth = stageWidth;
        var n = Math.Clamp(count, 1, PartMaxColumns);
        PartColumnWidth = Math.Min(PartMaxColumnWidth, (stageWidth - PartColumnGap * (n - 1)) / n);
        var compact = PartColumnWidth < 300;
        var pad = compact ? 16 : 28;
        // The focus band is 24 narrower than the column: narrow columns keep their text inside it on the right too.
        var padRight = compact ? pad + 24 : pad;
        var inner = PartColumnWidth - pad - padRight;
        for (var i = 0; i < _partCards.Count; i++)
        {
            var (column, icon, _, name, blurb, best) = _partCards[i];
            column.Position = new Vector2(i * (PartColumnWidth + PartColumnGap), 0);
            column.Size = new Vector2(PartColumnWidth, PartHeight);
            column.AddThemeConstantOverride("margin_left", pad);
            column.AddThemeConstantOverride("margin_right", padRight);
            icon.CustomMinimumSize = new Vector2(inner, compact ? 140 : 170);
            name.AddThemeFontSizeOverride("font_size", compact ? (PartColumnWidth < 200 ? 30 : 38) : 48);
            blurb.AddThemeFontSizeOverride("font_size", compact ? 15 : 17);
            Lines(blurb, inner, compact ? 5 : 4);
            Lines(best, inner, compact ? 2 : 1);
        }

        var width = PartColumnWidth - 24;
        _partDiff.Size = new Vector2(width, PartHeight - PartDiffTop);
        _partDiffEyebrow.Position = new Vector2(pad, 0);
        foreach (var (row, name, notes, best, meter) in _partRows)
        {
            row.Size = new Vector2(width, PartDiffRowHeight);
            name.Position = new Vector2(pad, compact ? 2 : 4);
            name.AddThemeFontSizeOverride("font_size", compact ? 24 : 32);
            notes.Visible = !compact;
            meter.Visible = !compact;
            if (compact)
            {
                // Best score under the name: there's no room beside it.
                best.HorizontalAlignment = HorizontalAlignment.Left;
                best.Position = new Vector2(pad, 32);
                best.Size = new Vector2(width - pad - 8, 18);
                best.AddThemeFontSizeOverride("font_size", 14);
            }
            else
            {
                best.HorizontalAlignment = HorizontalAlignment.Right;
                best.Position = new Vector2(width - 200, 14);
                best.Size = new Vector2(176, 20);
                best.AddThemeFontSizeOverride("font_size", 16);
            }
        }

        _partCta.Position = new Vector2(pad, 26 + 4 * PartDiffRowHeight + 14);
        _partCta.GetChild<Control>(0).Visible = !compact; // the ENTER key cap: no room beside START (the prompt bar still shows it)
    }

    private void ApplyPart()
    {
        var m = _m;
        LayoutPart(m.PartCards.Count);
        ApplyPartSeats();
        var choosing = m.PartStep == 0;
        // One player picking a difficulty gets the whole stage (Hud.PartSolo.cs); with more, each picks in their column.
        var solo = !choosing && m.PartSeats.Count <= 1 && !_partPanelsOnly;
        _partSolo.Visible = solo;
        _partEyebrow.Text = _partPanelsOnly ? "CHOOSE YOUR PARTS" : $"{m.PartPlayer}  ·  CHOOSE YOUR PART".ToUpperInvariant();
        _partStepText.Text = (choosing ? "·  INSTRUMENT" : "·  DIFFICULTY") + (m.ModsLabel.Length > 0 ? $"  ·  {m.ModsLabel}" : "");
        _partTitle.Text = m.Title;
        _partArtist.Text = m.Artist;
        var ink = new Color(0.04f, 0.03f, 0.06f);

        for (var i = 0; i < _partCards.Count; i++)
        {
            var (column, icon, tag, name, blurb, best) = _partCards[i];
            // Re-applied every update: a size set while the old (wider) minimum is still cached gets clamped to it.
            column.Size = new Vector2(PartColumnWidth, PartHeight);
            var c = i < m.PartCards.Count ? m.PartCards[i] : null;
            column.Visible = c != null && !solo;
            if (c == null)
            {
                continue;
            }

            // Every column keeps its place. The picked one trades its art and blurb for the
            // difficulty list; the others dim (later: other players pick in them).
            var picked = !choosing && i == m.PartIndex;
            column.Modulate = new Color(1, 1, 1, choosing || picked ? 1f : 0.28f);
            icon.Visible = !picked;
            blurb.Visible = !picked;
            best.Visible = !picked;
            var lit = choosing && i == m.PartIndex && c.Playable;
            name.Text = c.Name.ToUpperInvariant();
            name.AddThemeColorOverride("font_color", lit ? ink : !c.Playable ? Brand.Faint : !choosing ? Brand.AmberHot : Colors.White);
            blurb.Text = c.Playable ? c.Blurb : c.Soon;
            blurb.AddThemeColorOverride("font_color", lit ? new Color(ink, 0.75f) : Brand.Dim);
            best.Text = c.Best.ToUpperInvariant();
            best.AddThemeColorOverride("font_color", lit ? new Color(ink, 0.75f) : Brand.Faint);
            tag.Text = c.Playable ? "" : c.Ribbon;
            tag.AddThemeColorOverride("font_color", c.Locked ? new Color("ff6aa8") : Brand.AmberHot);
            icon.QueueRedraw();
        }

        if (solo)
        {
            _partBand.Show(null);
            _partDiff.Visible = false;
            _partDiffBand.Show(null);
            ApplyPartSolo();
            return;
        }

        var focused = m.PartIndex < m.PartCards.Count ? m.PartCards[m.PartIndex] : null;
        // Choosing: the amber band is the focus. Picked: a faint panel marks this player's column.
        _partBand.Fill = !choosing ? new Color(1, 1, 1, 0.06f) : focused is { Playable: true } ? Brand.Amber : new Color(1, 1, 1, 0.14f);
        _partBand.Show(focused != null
            ? new Rect2(m.PartIndex * (PartColumnWidth + PartColumnGap), 0, PartColumnWidth - 24, PartHeight)
            : null);

        _partDiff.Visible = !choosing;
        _partDiff.Position = new Vector2(m.PartIndex * (PartColumnWidth + PartColumnGap), PartDiffTop);
        if (choosing)
        {
            _partDiffBand.Show(null);
            return;
        }

        _partDiffEyebrow.Text = (PartColumnWidth < 300 ? "DIFFICULTY" : $"{m.PartPlayer}  ·  DIFFICULTY".ToUpperInvariant()) + (m.PartLine.Length > 0 ? $"  ·  {m.PartLine}" : "");
        var rowHeight = PartRowHeight;
        for (var i = 0; i < _partRows.Count; i++)
        {
            var (row, name, notes, best, meter) = _partRows[i];
            row.Visible = i < m.PartRows.Count;
            if (!row.Visible)
            {
                continue;
            }

            var r = m.PartRows[i];
            row.Position = new Vector2(0, 26 + i * rowHeight);
            row.Size = new Vector2(row.Size.X, rowHeight);
            var on = i == m.PartDifficulty;
            name.Text = r.Name;
            // Expert+ stands apart: its own color even when not focused.
            var special = r.Kind >= 4;
            name.AddThemeColorOverride("font_color", on ? ink : special ? DifficultyColors[Math.Clamp(r.Kind, 0, DifficultyColors.Length - 1)] : Colors.White);
            notes.Text = r.Notes > 0 ? $"{r.Notes} NOTES" : "";
            notes.AddThemeColorOverride("font_color", on ? new Color(ink, 0.75f) : Brand.Faint);
            best.Text = r.Best;
            best.AddThemeColorOverride("font_color", on ? ink : r.Best.Length > 0 ? Colors.White : Brand.Faint);
            meter.QueueRedraw();
        }

        _partDiffBand.Show(new Rect2(0, 26 + m.PartDifficulty * rowHeight + 3, PartColumnWidth - 24, rowHeight - 6));
        // Under the last row, but never past the bottom of the column (narrow columns with READY used to lose its foot).
        var ctaY = Math.Min(26 + m.PartRows.Count * rowHeight + 14, _partDiff.Size.Y - _partCta.GetCombinedMinimumSize().Y - 2);
        _partCta.Position = new Vector2(_partCta.Position.X, ctaY);
        // A band: player 1's pick waits for everyone's.
        var ctaText = _partCta.GetChild<Label>(1);
        // In a room the host's READY turns into START THE SONG once everyone's ready.
        var start = P1Ready && m.PartCanStart;
        ctaText.Text = start ? "START THE SONG" : P1Ready ? "READY" : "START";
        ctaText.AddThemeColorOverride("font_color", P1Ready && !start ? Brand.Green : Brand.Amber);
        _partCta.GetChild<Control>(0).Visible = (!P1Ready || start) && PartColumnWidth >= 300;
    }

    /// <summary>Simple line-art instrument icons, drawn so they scale and tint with state.</summary>
    private void DrawInstrument(Drawn d, int index)
    {
        var card = index < _m.PartCards.Count ? _m.PartCards[index] : null;
        var on = index == _m.PartIndex;
        var lit = on && _m.PartStep == 0 && card is { Playable: true };
        var ink = card is { Playable: false } ? new Color(1, 1, 1, 0.28f) : lit ? new Color(0.04f, 0.03f, 0.06f) : on ? Brand.AmberHot : new Color(1, 1, 1, 0.85f);
        var fill = new Color(ink, ink.A * 0.14f);
        var c = d.Size / 2;
        // The art fits a 236 × 170 box; narrower columns scale it down about the middle.
        var k = Math.Min(1f, Math.Min(d.Size.X / 236f, d.Size.Y / 196f)); // a little air above it, for the tag
        d.DrawSetTransform(c * (1 - k), 0, new Vector2(k, k));
        switch (card?.Icon ?? "guitar")
        {
            case "keys": // a keyboard: white keys, black keys, a panel
                {
                    var board = new Rect2(c + new Vector2(-110, -34), new Vector2(220, 80));
                    d.DrawRect(board, fill);
                    d.DrawRect(board, ink, false, 3);
                    d.DrawRect(new Rect2(c + new Vector2(-100, -24), new Vector2(60, 10)), new Color(ink, ink.A * 0.6f));
                    d.DrawCircle(c + new Vector2(70, -19), 5, new Color(ink, ink.A * 0.6f));
                    d.DrawCircle(c + new Vector2(90, -19), 5, new Color(ink, ink.A * 0.6f));
                    for (var w = 0; w <= 10; w++)
                    {
                        var x = -100 + w * 20f;
                        d.DrawLine(c + new Vector2(x, -4), c + new Vector2(x, 38), ink, 2, true);
                    }

                    d.DrawLine(c + new Vector2(-100, -4), c + new Vector2(100, -4), ink, 2, true);
                    d.DrawLine(c + new Vector2(-100, 38), c + new Vector2(100, 38), ink, 2, true);
                    foreach (var b in new[] { 0, 1, 3, 4, 5, 7, 8 })
                    {
                        d.DrawRect(new Rect2(c + new Vector2(-100 + b * 20 + 13, -4), new Vector2(14, 25)), ink);
                    }
                }

                break;
            case "guitar" or "bass" or "rhythm": // body, sound hole (not on electric shapes), neck, headstock, strings
                var bass = card?.Icon == "bass";
                var electric = card?.Icon != "guitar";
                d.DrawSetTransform(c * (1 - k) + (c + new Vector2(0, 10)) * k, card?.Icon == "rhythm" ? 0.6f : -0.6f, new Vector2(k, k));
                d.DrawCircle(new Vector2(0, 30), 30, fill);
                d.DrawCircle(new Vector2(0, -4), 22, fill);
                d.DrawArc(new Vector2(0, 30), 30, -0.25f, Mathf.Pi + 0.25f, 40, ink, 3, true);
                d.DrawArc(new Vector2(0, -4), 22, Mathf.Pi + 0.6f, Mathf.Tau - 0.6f, 32, ink, 3, true);
                d.DrawLine(new Vector2(-21, 12), new Vector2(-29, 23), ink, 3, true);
                d.DrawLine(new Vector2(21, 12), new Vector2(29, 23), ink, 3, true);
                if (!electric)
                {
                    d.DrawArc(new Vector2(0, 14), 8, 0, Mathf.Tau, 24, ink, 2.5f, true);
                }
                else
                {
                    d.DrawRect(new Rect2(-12, 8, 24, 5), ink); // pickups
                    d.DrawRect(new Rect2(-12, 22, 24, 5), ink);
                }

                var top = bass ? -112 : -86; // a bass has the longer neck
                d.DrawRect(new Rect2(-5, top, 10, -20 - top), fill);
                d.DrawRect(new Rect2(-5, top, 10, -20 - top), ink, false, 2.5f);
                d.DrawRect(new Rect2(-8, top - 18, 16, 18), ink);
                foreach (var s in bass ? new[] { -1.5f, 1.5f } : new[] { -2.5f, 0f, 2.5f })
                {
                    d.DrawLine(new Vector2(s, top), new Vector2(s, 46), new Color(ink, ink.A * 0.6f), 1, true);
                }

                d.DrawRect(new Rect2(-10, 44, 20, 4), ink);
                break;
            case "drums": // kick, two toms, a cymbal on a stand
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
