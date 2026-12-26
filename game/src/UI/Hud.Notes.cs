using System;
using System.Collections.Generic;
using Godot;
using Riffover.Update;

namespace Riffover.UI;

/// <summary>How an update is going, in the patch notes' popover (Main.PatchNotes.cs).</summary>
/// <param name="Title">What's happening now ("DOWNLOADING").</param>
/// <param name="Detail">How far, or what happens next.</param>
/// <param name="Done">0..1, or below 0 when there's no telling how long it takes: the bar sweeps.</param>
public sealed record UpdateProgress(string Title, string Detail, float Done);

/// <summary>The patch notes' popover.</summary>
/// <param name="Notes">The builds to read, newest first; the first one is the headline.</param>
/// <param name="Primary">The amber button, or "" for none.</param>
/// <param name="Secondary">The plain button, or "" for none.</param>
/// <param name="Progress">An update under way, beside the buttons.</param>
/// <param name="Error">What went wrong, beside the buttons.</param>
public sealed record NotesView(string Eyebrow, IReadOnlyList<PatchNote> Notes, string Primary, string Secondary, bool OnPrimary,
    UpdateProgress? Progress = null, string Error = "");

public enum NotesPointerKind
{
    HoverPrimary,
    HoverSecondary,
    Primary,
    Secondary,

    /// <summary>A click on the dimmed screen around the panel.</summary>
    Outside,
}

/// <summary>
/// WHAT'S NEW: a popover to read, not a menu. The newest build's headline, then its changes and the builds before it in one
/// scroll, over the dimmed screen, with at most two buttons under it. While an update is on its way the foot of the
/// panel says what's happening, so there's something to read and nothing to wonder about.
/// </summary>
public partial class Hud
{
    private const float NotesWidth = 800, NotesInner = NotesWidth - 80, NotesHeight = 356, NotesFoot = 50;

    public event Action<NotesPointerKind>? NotesPointer;

    private Control _notes = null!, _notesClip = null!, _notesFade = null!;
    private PanelContainer _notesPanel = null!, _notesPrimary = null!, _notesSecondary = null!;
    private Label _notesEyebrow = null!, _notesTitle = null!, _notesPrimaryText = null!, _notesSecondaryText = null!;
    private Label _notesStage = null!, _notesDetail = null!;
    private Drawn _notesBar = null!, _notesThumb = null!;
    private VBoxContainer _notesBody = null!, _notesStatus = null!;
    private IReadOnlyList<PatchNote>? _notesShown;
    private (bool OnPrimary, bool Alone)? _notesStyled;
    private float _notesScroll, _notesScrollTo;
    private double _notesAt;

    private void BuildNotes(Control root)
    {
        _notes = new Control { MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        _notes.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _notes.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
            {
                NotesPointer?.Invoke(NotesPointerKind.Outside);
                _notes.AcceptEvent();
            }
        };
        root.AddChild(_notes);

        var dim = new ColorRect { Color = new Color(Brand.Ink, 0.5f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _notes.AddChild(dim);
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        center.OffsetBottom = -BarHeight;
        _notes.AddChild(center);

        _notesPanel = new PanelContainer { CustomMinimumSize = new Vector2(NotesWidth, 0), MouseFilter = Control.MouseFilterEnum.Stop };
        var style = Brand.PanelStyle(0.98f, new Color(Brand.Amber, 0.4f));
        style.ContentMarginLeft = style.ContentMarginRight = 40;
        style.ContentMarginTop = 30;
        style.ContentMarginBottom = 26;
        _notesPanel.AddThemeStyleboxOverride("panel", style);
        _notesPanel.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
            {
                ScrollNotes(wheel.ButtonIndex == MouseButton.WheelUp ? -70 : 70);
                _notesPanel.AcceptEvent();
            }
        };
        center.AddChild(_notesPanel);

        var col = Col(0);
        _notesPanel.AddChild(col);
        _notesEyebrow = Brand.Eyebrow("", Brand.Amber);
        col.AddChild(_notesEyebrow);
        col.AddChild(Gap(6));
        _notesTitle = Lines(Brand.Text("", Brand.Display, 44), NotesInner, 1);
        Brand.Shadow(_notesTitle, 6, 0.6f);
        col.AddChild(_notesTitle);
        col.AddChild(Gap(12));

        _notesClip = new Control { ClipContents = true, CustomMinimumSize = new Vector2(NotesInner, NotesHeight), MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddChild(_notesClip);
        _notesBody = Col(0);
        _notesClip.AddChild(_notesBody);

        // The text runs out into the panel's color, so a cut line reads as "there's more".
        var gradient = new Gradient { Colors = new[] { new Color(Brand.Night, 0), new Color(Brand.Night, 1) }, Offsets = new[] { 0f, 1f } };
        _notesFade = new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = gradient, FillFrom = Vector2.Zero, FillTo = Vector2.Down, Width = 8, Height = 48 },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Position = new Vector2(0, NotesHeight - 48),
            Size = new Vector2(NotesInner - 14, 48),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _notesClip.AddChild(_notesFade);
        _notesThumb = Paint(new Vector2(4, NotesHeight), d =>
        {
            var full = _notesBody.Size.Y;
            if (full <= NotesHeight)
            {
                return;
            }

            var tall = Math.Max(36, NotesHeight * NotesHeight / full);
            d.DrawRect(new Rect2(0, 0, 4, NotesHeight), new Color(1, 1, 1, 0.07f));
            d.DrawRect(new Rect2(0, (NotesHeight - tall) * _notesScroll / (full - NotesHeight), 4, tall), new Color(Brand.Amber, 0.75f));
        });
        _notesThumb.Position = new Vector2(NotesInner - 4, 0);
        _notesClip.AddChild(_notesThumb);

        col.AddChild(Gap(14));
        col.AddChild(Hairline(NotesInner));
        col.AddChild(Gap(16));

        var foot = Row(14);
        foot.CustomMinimumSize = new Vector2(NotesInner, NotesFoot);
        col.AddChild(foot);
        _notesStatus = Col(5);
        _notesStatus.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _notesStatus.Alignment = BoxContainer.AlignmentMode.Center;
        foot.AddChild(_notesStatus);
        _notesStage = Brand.Text("", Brand.Tracked, 15, Brand.Amber);
        _notesStatus.AddChild(_notesStage);
        _notesBar = Paint(new Vector2(0, 6), DrawNotesBar);
        _notesStatus.AddChild(_notesBar);
        _notesDetail = Wrap(Brand.Text("", Brand.Sans, 16, Brand.Dim), 0);
        _notesStatus.AddChild(_notesDetail);
        (_notesSecondary, _notesSecondaryText) = NotesButton(foot, NotesPointerKind.Secondary, NotesPointerKind.HoverSecondary);
        (_notesPrimary, _notesPrimaryText) = NotesButton(foot, NotesPointerKind.Primary, NotesPointerKind.HoverPrimary);
    }

    private (PanelContainer Box, Label Text) NotesButton(Control parent, NotesPointerKind click, NotesPointerKind hover)
    {
        var box = new PanelContainer { CustomMinimumSize = new Vector2(168, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        var label = Brand.Text("", Brand.Tracked, 17, align: HorizontalAlignment.Center);
        box.AddChild(label);
        Clickable(box, () => NotesPointer?.Invoke(click), () => NotesPointer?.Invoke(hover));
        parent.AddChild(box);
        return (box, label);
    }

    private void DrawNotesBar(Drawn d)
    {
        var w = d.Size.X;
        d.DrawRect(new Rect2(0, 0, w, 6), new Color(1, 1, 1, 0.12f));
        if (_m.Notes?.Progress is not { } p)
        {
            return;
        }

        if (p.Done >= 0)
        {
            d.DrawRect(new Rect2(0, 0, w * Math.Clamp(p.Done, 0, 1), 6), Brand.Amber);
            return;
        }

        // Nothing to measure: a light that keeps going across says it's alive.
        var part = w * 0.28f;
        var x = (float)(_clock * 0.7 % 1) * (w + part) - part;
        var from = Math.Max(0, x);
        d.DrawRect(new Rect2(from, 0, Math.Min(w, x + part) - from, 6), Brand.Amber);
    }

    /// <summary>How far down the notes are, in pixels.</summary>
    public float NotesAt => _notesScrollTo;

    /// <summary>Scrolls the notes by <paramref name="by"/> pixels.</summary>
    public void ScrollNotes(float by) => _notesScrollTo = Math.Clamp(_notesScrollTo + by, 0, Math.Max(0, _notesBody.Size.Y - NotesHeight));

    private void FillNotes(IReadOnlyList<PatchNote> notes)
    {
        foreach (var old in _notesBody.GetChildren())
        {
            _notesBody.RemoveChild(old);
            old.QueueFree();
        }

        const float width = NotesInner - 28;
        for (var i = 0; i < notes.Count; i++)
        {
            var note = notes[i];
            if (i > 0)
            {
                _notesBody.AddChild(Gap(26));
                _notesBody.AddChild(Hairline(width));
                _notesBody.AddChild(Gap(22));
                _notesBody.AddChild(Brand.Eyebrow(NameOf(note), Brand.Faint));
                _notesBody.AddChild(Gap(4));
                _notesBody.AddChild(Wrap(Brand.Text(note.Title.ToUpperInvariant(), Brand.Display, 28), width));
                _notesBody.AddChild(Gap(6));
            }

            if (note.Summary.Length > 0)
            {
                _notesBody.AddChild(Wrap(Brand.Text(note.Summary, Brand.Sans, i == 0 ? 20 : 18, i == 0 ? Brand.Paper : Brand.Dim), width));
            }

            foreach (var area in note.Groups)
            {
                _notesBody.AddChild(Gap(20));
                _notesBody.AddChild(Brand.Text(area.Area.ToUpperInvariant(), Brand.Tracked, 15, Brand.Amber));
                _notesBody.AddChild(Gap(6));
                foreach (var item in area.Items)
                {
                    var row = Row(12);
                    var dot = Paint(new Vector2(8, 24), d => d.DrawCircle(new Vector2(4, 13), 3, new Color(Brand.Amber, 0.8f)));
                    dot.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
                    row.AddChild(dot);
                    row.AddChild(Wrap(Brand.Text(item, Brand.Sans, 18, Brand.Paper), width - 20));
                    _notesBody.AddChild(row);
                    _notesBody.AddChild(Gap(7));
                }
            }
        }

        _notesBody.AddChild(Gap(40)); // the last line clears the fade
    }

    /// <summary>"BUILD #31  ·  DEC 26".</summary>
    public static string NameOf(PatchNote n) =>
        (n.Build > 0 ? $"BUILD #{n.Build}" : "NEXT BUILD") + (n.ShortDate.Length > 0 ? "  ·  " + n.ShortDate : "");

    private void ApplyNotes()
    {
        if (_m.Notes is not { Notes.Count: > 0 } n)
        {
            _notes.Visible = false;
            _notesShown = null;
            return;
        }

        if (!_notes.Visible)
        {
            _notesAt = _clock;
            _notesStyled = null;
        }

        _notes.Visible = true;
        if (!ReferenceEquals(_notesShown, n.Notes))
        {
            _notesShown = n.Notes;
            _notesScroll = _notesScrollTo = 0;
            FillNotes(n.Notes);
        }

        _notesEyebrow.Text = n.Eyebrow;
        _notesTitle.Text = n.Notes[0].Title.ToUpperInvariant();
        _notesPrimary.Visible = n.Primary.Length > 0;
        _notesPrimaryText.Text = n.Primary;
        _notesSecondary.Visible = n.Secondary.Length > 0;
        _notesSecondaryText.Text = n.Secondary;
        _notesStage.Visible = n.Progress != null;
        _notesBar.Visible = n.Progress != null;
        _notesStage.Text = n.Progress?.Title ?? "";
        _notesDetail.Text = n.Progress?.Detail ?? n.Error;
        _notesDetail.Visible = _notesDetail.Text.Length > 0;
        _notesDetail.AddThemeColorOverride("font_color", n.Error.Length > 0 ? Brand.Danger.Lightened(0.25f) : Brand.Dim);
        _notesBar.QueueRedraw();

        if (_notesStyled != (n.OnPrimary, n.Primary.Length == 0))
        {
            _notesStyled = (n.OnPrimary, n.Primary.Length == 0);
            _notesPrimary.AddThemeStyleboxOverride("panel", n.OnPrimary
                ? ConfirmButtonStyle(Brand.Amber, Brand.Amber)
                : ConfirmButtonStyle(new Color(Brand.Amber, 0.08f), new Color(Brand.Amber, 0.6f)));
            _notesPrimaryText.AddThemeColorOverride("font_color", n.OnPrimary ? Brand.Ink : Brand.AmberHot);
            _notesSecondary.AddThemeStyleboxOverride("panel", n.OnPrimary
                ? ConfirmButtonStyle(new Color(0, 0, 0, 0.25f), new Color(1, 1, 1, 0.28f))
                : ConfirmButtonStyle(Brand.Paper, Brand.Paper));
            _notesSecondaryText.AddThemeColorOverride("font_color", n.OnPrimary ? Brand.Dim : Brand.Ink);
        }

        _notesScrollTo = Math.Clamp(_notesScrollTo, 0, Math.Max(0, _notesBody.Size.Y - NotesHeight));
        _notesScroll = Mathf.Lerp(_notesScroll, _notesScrollTo, 0.28f);
        if (Math.Abs(_notesScroll - _notesScrollTo) < 0.5f)
        {
            _notesScroll = _notesScrollTo;
        }

        _notesBody.Position = new Vector2(0, -MathF.Round(_notesScroll));
        _notesFade.Visible = _notesScroll < _notesBody.Size.Y - NotesHeight - 1;
        _notesThumb.QueueRedraw();

        // It rises into place as it opens.
        var t = (float)Math.Clamp((_clock - _notesAt) / 0.22, 0, 1);
        var e = 1 - MathF.Pow(1 - t, 3);
        _notes.Modulate = new Color(1, 1, 1, e);
        _notesPanel.PivotOffset = _notesPanel.Size / 2;
        _notesPanel.Scale = Vector2.One * (0.95f + 0.05f * e);
    }
}
