using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>
/// Part select's difficulty step with one player: the picked instrument as a card on the left
/// (its art, name and blurb), and its difficulties as wide rows across the rest of the stage,
/// each with a bar for how many notes it has against the hardest, the count, and the best score.
/// The other instruments leave the screen instead of dimming over the stage. With more players
/// each seat picks inside its own column instead (<see cref="ApplyPart"/>).
/// </summary>
public partial class Hud
{
    private const float SoloCardWidth = 352;
    private const float SoloGap = 40;
    private const float SoloRowHeight = 72;
    private const float SoloRowHeightTight = 62;
    private const float SoloRowsTop = 44;

    private Control _partSolo = null!;
    private FocusBand _soloCardBand = null!, _soloRowBand = null!;
    private Drawn _soloIcon = null!, _soloGoals = null!;
    private Label _soloName = null!, _soloBlurb = null!, _soloEyebrow = null!, _soloGoalsLine = null!;
    private readonly List<(Control Row, Label Name, Label Notes, Label Best, Drawn Meter)> _soloRows = new();

    private float SoloRowsWidth => PartStageWidth - SoloCardWidth - SoloGap;

    private float SoloRowHeightNow => _m.PartRows.Count > 4 ? SoloRowHeightTight : SoloRowHeight;

    private Control PartSoloView()
    {
        var view = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Size = new Vector2(PartStageWidth, PartHeight), Visible = false };

        _soloCardBand = new FocusBand { CutSize = Cut.Xl, Fill = new Color(1, 1, 1, 0.06f) };
        _soloCardBand.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        view.AddChild(_soloCardBand);
        var card = new MarginContainer { Size = new Vector2(SoloCardWidth, PartHeight), MouseFilter = Control.MouseFilterEnum.Ignore };
        card.AddThemeConstantOverride("margin_left", 28);
        card.AddThemeConstantOverride("margin_right", 28);
        card.AddThemeConstantOverride("margin_top", 38);
        card.AddThemeConstantOverride("margin_bottom", 26);
        var col = Col(6);
        _soloIcon = Paint(new Vector2(SoloCardWidth - 56, 170), d => DrawInstrument(d, _m.PartIndex));
        col.AddChild(_soloIcon);
        col.AddChild(Gap(4));
        _soloName = Brand.Text("", Brand.Display, 48, Brand.AmberHot);
        col.AddChild(_soloName);
        _soloBlurb = Lines(Brand.Text("", Brand.Sans, 17, Brand.Dim), SoloCardWidth - 56, 4);
        col.AddChild(_soloBlurb);
        card.AddChild(col);
        view.AddChild(card);
        Clickable(card, () => Emit(UiKind.Back));

        var rows = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Position = new Vector2(SoloCardWidth + SoloGap, 0), Size = new Vector2(SoloRowsWidth, PartHeight) };
        _soloRowBand = new FocusBand { CutSize = Cut.Md };
        _soloRowBand.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        rows.AddChild(_soloRowBand);
        _soloEyebrow = Brand.Eyebrow("Difficulty");
        _soloEyebrow.Position = new Vector2(28, 12);
        rows.AddChild(_soloEyebrow);
        for (var i = 0; i < PartMaxRows; i++)
        {
            var diff = i;
            var row = new Control { Size = new Vector2(SoloRowsWidth, SoloRowHeight) };
            var name = Brand.Text("", Brand.Display, 40);
            name.Position = new Vector2(28, 8);
            row.AddChild(name);
            var meter = Paint(new Vector2(180, 6), d =>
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
            meter.Size = new Vector2(180, 6);
            row.AddChild(meter);
            var notes = Brand.Text("", Brand.Mono, 15, Brand.Faint);
            row.AddChild(notes);
            var best = Brand.Text("", Brand.SansBold, 17, Colors.White, HorizontalAlignment.Right);
            best.Size = new Vector2(190, 24);
            row.AddChild(best);
            rows.AddChild(row);
            Clickable(row, () => Emit(UiKind.PartActivate, 100 + diff), () => Emit(UiKind.PartHover, 100 + diff));
            _soloRows.Add((row, name, notes, best, meter));
        }

        _soloGoalsLine = Brand.Text("", Brand.Tracked, 13, Brand.Faint);
        rows.AddChild(_soloGoalsLine);
        _soloGoals = Paint(new Vector2(SoloRowsWidth, 26), d => DrawGoals(d, _m.PartGoals, 4));
        rows.AddChild(_soloGoals);

        view.AddChild(rows);
        return view;
    }

    private void ApplyPartSolo()
    {
        var m = _m;
        var ink = new Color(0.04f, 0.03f, 0.06f);
        var card = m.PartIndex < m.PartCards.Count ? m.PartCards[m.PartIndex] : null;
        _soloName.Text = card?.Name.ToUpperInvariant() ?? "";
        _soloBlurb.Text = card?.Blurb ?? "";
        _soloIcon.QueueRedraw();
        _soloCardBand.Show(new Rect2(0, 0, SoloCardWidth - 24, PartHeight));
        _soloEyebrow.Text = $"{m.PartPlayer}  ·  DIFFICULTY".ToUpperInvariant() + (m.PartLine.Length > 0 ? $"  ·  {m.PartLine}" : "");

        var height = SoloRowHeightNow;
        for (var i = 0; i < _soloRows.Count; i++)
        {
            var (row, name, notes, best, meter) = _soloRows[i];
            row.Visible = i < m.PartRows.Count;
            if (!row.Visible)
            {
                continue;
            }

            var r = m.PartRows[i];
            var on = i == m.PartDifficulty;
            row.Position = new Vector2(0, SoloRowsTop + i * height);
            row.Size = new Vector2(SoloRowsWidth, height);
            var middle = height / 2;
            name.Text = r.Name;
            name.Position = new Vector2(28, middle - 28);
            var color = DifficultyColors[Math.Clamp(r.Kind, 0, DifficultyColors.Length - 1)];
            name.AddThemeColorOverride("font_color", on ? ink : r.Kind >= 4 ? color : Colors.White);
            meter.Position = new Vector2(214, middle - 3);
            meter.QueueRedraw();
            notes.Position = new Vector2(410, middle - 10);
            notes.Text = r.Notes > 0 ? $"{r.Notes:N0} NOTES" : "";
            notes.AddThemeColorOverride("font_color", on ? new Color(ink, 0.7f) : Brand.Faint);
            best.Position = new Vector2(SoloRowsWidth - 24 - 28 - 190, middle - (r.Best.Length > 0 ? 12 : 7));
            best.Text = r.Best.Length > 0 ? r.Best : "NOT PLAYED YET";
            best.AddThemeFontOverride("font", r.Best.Length > 0 ? Brand.SansBold : Brand.Tracked);
            best.AddThemeFontSizeOverride("font_size", r.Best.Length > 0 ? 17 : 13);
            best.AddThemeColorOverride("font_color", on ? (r.Best.Length > 0 ? ink : new Color(ink, 0.75f)) : r.Best.Length > 0 ? Colors.White : Brand.Faint);
        }

        var under = SoloRowsTop + m.PartRows.Count * height + 18;
        _soloGoalsLine.Position = new Vector2(28, under);
        _soloGoalsLine.Text = m.PartGoals.Count == 0 ? "" : $"GOALS ON {(m.PartDifficulty < m.PartRows.Count ? m.PartRows[m.PartDifficulty].Name : "")}  ·  {GoalsMet(m.PartGoals)}";
        _soloGoals.Position = new Vector2(28, under + 24);
        _soloGoals.Size = new Vector2(SoloRowsWidth - 52, 26);
        _soloGoals.QueueRedraw();

        _soloRowBand.Show(new Rect2(0, SoloRowsTop + m.PartDifficulty * height + 4, SoloRowsWidth - 24, height - 8));
    }
}
