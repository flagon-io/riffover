using System;
using Godot;

namespace Riffover.UI;

/// <summary>The confirmation dialog as the HUD shows it (Main.Confirm.cs builds it from a <see cref="Riffover.Game.ConfirmQuestion"/>).</summary>
/// <param name="OnAction">The action's button is selected (false: CANCEL).</param>
/// <param name="Input">What's typed, when it asks for text (null: it doesn't).</param>
/// <param name="Tall">The text is a note: a tall field that wraps.</param>
/// <param name="Danger">A warning (red), or a question asking for text (amber).</param>
public sealed record ConfirmView(string Eyebrow, string Title, string Body, string Note, string Action, bool OnAction,
    string? Input = null, string Placeholder = "", string Error = "", bool Busy = false, bool Danger = true, bool Tall = false);

/// <summary>The mouse on the confirmation dialog.</summary>
public enum ConfirmPointerKind
{
    HoverCancel,
    HoverAction,
    Cancel,
    Action,

    /// <summary>A click on the dimmed screen around the panel: cancels.</summary>
    Outside,
}

/// <summary>
/// The confirmation dialog: a centred panel over the dimmed screen, in the large cut with a danger-red edge, its title
/// in the display face, what happens in plain words, and two buttons, CANCEL then the action (red). It sits under the
/// prompt bar (which says what Green or Enter does now) and the toast, and stops the mouse from reaching the screen
/// underneath. Asking for text (a room code, a username), the edge and the action are amber, and a field sits under
/// the words with a blinking caret, then what was wrong with what was sent.
/// </summary>
public partial class Hud
{
    private const float ConfirmWidth = 660;

    /// <summary>The mouse on the dialog. Main maps it onto the same actions as keys and frets.</summary>
    public event Action<ConfirmPointerKind>? ConfirmPointer;

    private Control _confirm = null!;
    private PanelContainer _confirmPanel = null!;
    private Label _confirmEyebrow = null!, _confirmTitle = null!, _confirmBody = null!, _confirmNote = null!;
    private PanelContainer _confirmCancel = null!, _confirmAction = null!;
    private Label _confirmCancelText = null!, _confirmActionText = null!;
    private PanelContainer _confirmField = null!;
    private Label _confirmInput = null!, _confirmError = null!;
    private StyleBoxFlat _confirmStyle = null!;
    private double _confirmAt;
    private (bool OnAction, bool Danger)? _confirmStyled;

    private void BuildConfirm(Control root)
    {
        // The layer stops the mouse: nothing underneath is hovered or clicked while it's open.
        _confirm = new Control { MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        _confirm.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _confirm.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
            {
                ConfirmPointer?.Invoke(ConfirmPointerKind.Outside);
                _confirm.AcceptEvent();
            }
        };
        root.AddChild(_confirm);

        var dim = new ColorRect { Color = new Color(Brand.Ink, 0.74f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _confirm.AddChild(dim);

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        center.OffsetBottom = -BarHeight; // centred in the space above the prompt bar
        _confirm.AddChild(center);

        _confirmPanel = new PanelContainer { CustomMinimumSize = new Vector2(ConfirmWidth, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        var style = _confirmStyle = Brand.PanelStyle(0.97f, new Color(Brand.Danger, 0.55f));
        style.ContentMarginLeft = style.ContentMarginRight = 36;
        style.ContentMarginTop = 30;
        style.ContentMarginBottom = 28;
        _confirmPanel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(_confirmPanel);

        var inner = ConfirmWidth - 72;
        var col = Col(0);
        _confirmPanel.AddChild(col);
        _confirmEyebrow = Brand.Eyebrow("", Brand.Danger);
        col.AddChild(_confirmEyebrow);
        col.AddChild(Gap(8));
        _confirmTitle = Wrap(Brand.Text("", Brand.Display, 38), inner);
        _confirmTitle.MaxLinesVisible = 2; // a long name wraps once, then is cut; a short one takes one line
        Brand.Shadow(_confirmTitle, 6, 0.6f);
        col.AddChild(_confirmTitle);
        col.AddChild(Gap(10));
        _confirmBody = Wrap(Brand.Text("", Brand.Sans, 18, Brand.Paper), inner);
        col.AddChild(_confirmBody);
        col.AddChild(Gap(8));
        _confirmNote = Wrap(Brand.Text("", Brand.Sans, 17, Brand.Dim), inner);
        col.AddChild(_confirmNote);

        _confirmField = new PanelContainer { CustomMinimumSize = new Vector2(inner, 0), Visible = false };
        var field = Brand.Pill(new Color(0, 0, 0, 0.4f), new Color(Brand.Amber, 0.7f));
        field.ContentMarginLeft = field.ContentMarginRight = 20;
        field.ContentMarginTop = field.ContentMarginBottom = 12;
        _confirmField.AddThemeStyleboxOverride("panel", field);
        _confirmInput = Brand.Text("", Brand.MonoTracked, 28, Brand.Paper);
        _confirmInput.ClipText = true;
        _confirmField.AddChild(_confirmInput);
        col.AddChild(Gap(14));
        col.AddChild(_confirmField);
        _confirmError = Wrap(Brand.Text("", Brand.Sans, 17, Brand.Danger.Lightened(0.2f)), inner);
        col.AddChild(_confirmError);
        col.AddChild(Gap(24));

        var buttons = Row(14);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        col.AddChild(buttons);
        (_confirmCancel, _confirmCancelText) = ConfirmButton(buttons, "CANCEL", ConfirmPointerKind.Cancel, ConfirmPointerKind.HoverCancel);
        (_confirmAction, _confirmActionText) = ConfirmButton(buttons, "DELETE", ConfirmPointerKind.Action, ConfirmPointerKind.HoverAction);
    }

    private (PanelContainer Box, Label Text) ConfirmButton(Control parent, string text, ConfirmPointerKind click, ConfirmPointerKind hover)
    {
        var box = new PanelContainer { CustomMinimumSize = new Vector2(176, 0) };
        var label = Brand.Text(text, Brand.Tracked, 17, align: HorizontalAlignment.Center);
        box.AddChild(label);
        Clickable(box, () => ConfirmPointer?.Invoke(click), () => ConfirmPointer?.Invoke(hover));
        parent.AddChild(box);
        return (box, label);
    }

    private static StyleBoxFlat ConfirmButtonStyle(Color bg, Color border)
    {
        var s = Brand.Pill(bg, border);
        s.ContentMarginLeft = s.ContentMarginRight = 24;
        s.ContentMarginTop = s.ContentMarginBottom = 11;
        return s;
    }

    private void ApplyConfirm()
    {
        var c = _m.Confirm;
        if (c == null)
        {
            _confirm.Visible = false;
            return;
        }

        if (!_confirm.Visible)
        {
            _confirmAt = _clock;
            _confirmStyled = null;
        }

        _confirm.Visible = true;
        _confirmEyebrow.Text = c.Eyebrow.ToUpperInvariant();
        _confirmTitle.Text = c.Title;
        _confirmBody.Text = c.Body;
        _confirmNote.Text = c.Note;
        _confirmNote.Visible = c.Note.Length > 0;
        _confirmActionText.Text = c.Busy ? "…" : c.Action;
        _confirmField.Visible = c.Input != null;
        if (c.Input != null)
        {
            var caret = !c.Busy && (int)(_clock * 2) % 2 == 0 ? "_" : " ";
            _confirmInput.Text = c.Input.Length > 0 || c.Busy ? c.Input + caret : $"{caret}{c.Placeholder}";
            // A code or a name is one big line; a note wraps in a taller field, in the reading face.
            _confirmInput.AutowrapMode = c.Tall ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
            _confirmInput.AddThemeFontOverride("font", c.Tall ? Brand.Sans : Brand.MonoTracked);
            _confirmInput.AddThemeFontSizeOverride("font_size", c.Tall ? 18 : 28);
            _confirmInput.CustomMinimumSize = new Vector2(c.Tall ? ConfirmWidth - 72 - 40 : 0, c.Tall ? 104 : 0);
            _confirmInput.AddThemeColorOverride("font_color", c.Input.Length > 0 ? Brand.Paper : Brand.Faint);
        }

        _confirmError.Text = c.Error;
        _confirmError.Visible = c.Error.Length > 0;
        if (_confirmStyled != (c.OnAction, c.Danger))
        {
            // Selected: filled (CANCEL in paper, the action in red, or amber when asking for text). Not selected: an outline.
            _confirmStyled = (c.OnAction, c.Danger);
            var tone = c.Danger ? Brand.Danger : Brand.Amber;
            _confirmStyle.BorderColor = new Color(tone, 0.55f);
            _confirmEyebrow.AddThemeColorOverride("font_color", tone);
            _confirmCancel.AddThemeStyleboxOverride("panel", c.OnAction
                ? ConfirmButtonStyle(new Color(0, 0, 0, 0.25f), new Color(1, 1, 1, 0.28f))
                : ConfirmButtonStyle(Brand.Paper, Brand.Paper));
            _confirmCancelText.AddThemeColorOverride("font_color", c.OnAction ? Brand.Dim : Brand.Ink);
            _confirmAction.AddThemeStyleboxOverride("panel", c.OnAction
                ? ConfirmButtonStyle(tone, tone)
                : ConfirmButtonStyle(new Color(tone, 0.08f), new Color(tone, 0.6f)));
            _confirmActionText.AddThemeColorOverride("font_color", c.OnAction ? (c.Danger ? Colors.White : Brand.Ink) : tone.Lightened(0.25f));
        }

        // A quick fade and settle as it opens.
        var t = (float)Math.Clamp((_clock - _confirmAt) / 0.16, 0, 1);
        var e = 1 - MathF.Pow(1 - t, 3);
        _confirm.Modulate = new Color(1, 1, 1, e);
        _confirmPanel.PivotOffset = _confirmPanel.Size / 2;
        _confirmPanel.Scale = Vector2.One * (0.96f + 0.04f * e);
    }
}
