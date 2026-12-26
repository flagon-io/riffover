using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>A menu in a dialog over the screen: its rows are the ones menu input goes to while it's open.</summary>
/// <param name="Stepper">Arrows by the eyebrow: ◀ ▶ go to the next one (another player's).</param>
/// <param name="Timing">A graph over the rows (the results' MY TIMING).</param>
/// <param name="Aside">To the left over a barely dimmed screen, for changing something you watch change.</param>
public sealed record MenuDialog(string Eyebrow, string Title, bool Stepper, IReadOnlyList<MenuItem> Items, int Index, bool Aside = false, Game.TimingReport? Timing = null);

/// <summary>
/// A menu in a dialog: a centred panel over the dimmed screen, the confirmation dialog's shape (Hud.Confirm.cs) with an
/// amber edge, a <see cref="MenuView"/> for the choices and the selected one's hint under them. Its rows send the same
/// mouse events as any menu's; the screen underneath gets none, and a click outside the panel goes back.
/// </summary>
public partial class Hud
{
    private const float DialogWidth = 560;

    private Control _dialog = null!;
    private PanelContainer _dialogPanel = null!;
    private Label _dialogEyebrow = null!, _dialogTitle = null!, _dialogHint = null!;
    private MenuView _dialogMenu = null!;
    private ColorRect _dialogDim = null!;
    private CenterContainer _dialogCenter = null!;
    private double _dialogAt;

    private void BuildDialog(Control root)
    {
        _dialog = new Control { MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        _dialog.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _dialog.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
            {
                Emit(UiKind.Back);
                _dialog.AcceptEvent();
            }
        };
        root.AddChild(_dialog);

        var dim = _dialogDim = new ColorRect { Color = new Color(Brand.Ink, 0.74f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _dialog.AddChild(dim);

        var center = _dialogCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        center.OffsetBottom = -BarHeight;
        _dialog.AddChild(center);

        _dialogPanel = new PanelContainer { CustomMinimumSize = new Vector2(DialogWidth, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        var style = Brand.PanelStyle(0.97f, new Color(Brand.Amber, 0.55f));
        style.ContentMarginLeft = style.ContentMarginRight = 36;
        style.ContentMarginTop = 30;
        style.ContentMarginBottom = 28;
        _dialogPanel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(_dialogPanel);

        var inner = DialogWidth - 72;
        var col = Col(0);
        _dialogPanel.AddChild(col);
        _dialogEyebrow = Brand.Eyebrow("", Brand.Amber);
        col.AddChild(_dialogEyebrow);
        col.AddChild(Gap(8));
        _dialogTitle = Brand.Text("", Brand.Display, 38);
        Brand.Shadow(_dialogTitle, 6, 0.6f);
        col.AddChild(_dialogTitle);
        col.AddChild(Gap(14));
        BuildTimingGraph(col, inner); // Hud.Inputs.cs: MY TIMING only
        _dialogMenu = new MenuView(MenuView.Look.Compact, inner);
        WireMenu(_dialogMenu);
        col.AddChild(_dialogMenu);
        col.AddChild(Gap(16));
        _dialogHint = Lines(Brand.Text("", Brand.Sans, 17, Brand.Dim), inner, 2); // always two lines tall, so the panel doesn't resize
        col.AddChild(_dialogHint);
    }

    private void ApplyDialog()
    {
        if (_m.Dialog is not { } d)
        {
            _dialog.Visible = false;
            return;
        }

        if (!_dialog.Visible)
        {
            _dialogAt = _clock;
        }

        _dialog.Visible = true;
        _dialogDim.Color = new Color(Brand.Ink, d.Aside ? 0.15f : 0.74f);
        _dialogCenter.AnchorRight = d.Aside ? 0.37f : 1;
        _pause.Visible &= !d.Aside; // the highway itself is what to watch
        _dialogEyebrow.Text = d.Stepper ? $"◀  {d.Eyebrow.ToUpperInvariant()}  ▶" : d.Eyebrow.ToUpperInvariant();
        _dialogTitle.Text = d.Title;
        ApplyTimingGraph(d.Timing);
        _dialogMenu.Tight = d.Items.Count >= 10;
        _dialogMenu.Apply(d.Items, d.Index);
        _dialogHint.Text = d.Index >= 0 && d.Index < d.Items.Count ? d.Items[d.Index].Hint : "";

        // A quick fade and settle as it opens, like the confirmation dialog.
        var t = (float)Math.Clamp((_clock - _dialogAt) / 0.16, 0, 1);
        var e = 1 - MathF.Pow(1 - t, 3);
        _dialog.Modulate = new Color(1, 1, 1, e);
        _dialogPanel.PivotOffset = _dialogPanel.Size / 2;
        _dialogPanel.Scale = Vector2.One * (0.96f + 0.04f * e) * (d.Aside ? 0.8f : 1);
    }
}
