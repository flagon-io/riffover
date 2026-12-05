using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>One row of a menu. Adjustable rows change with ◀ ▶ (or the yellow/blue frets).</summary>
public sealed record MenuItem(string Label, string Value = "", string Hint = "", bool Enabled = true, bool Adjustable = false);

/// <summary>
/// A vertical menu in the site's style. Big: Anton labels like a game's main menu. Compact:
/// tracked caps in rows with values on the right, for settings, pause and results.
/// </summary>
public partial class MenuView : VBoxContainer
{
    public enum Look
    {
        Big,
        Compact,
    }

    private readonly Look _look;
    private readonly float _width;
    private readonly List<Row> _rows = new();
    private int _lastIndex = -1;
    private double _selectedAt;
    private double _clock;

    private sealed class Row
    {
        public PanelContainer Panel = null!;
        public Drawn Marker = null!;
        public Label Label = null!;
        public Label Value = null!;
        public Label Left = null!;
        public Label Right = null!;
    }

    /// <summary>Mouse: pointer moved onto row i.</summary>
    public event Action<int>? Hovered;

    /// <summary>Mouse: row i clicked.</summary>
    public event Action<int>? Activated;

    /// <summary>Mouse: ◀ (-1) or ▶ (+1) clicked on row i.</summary>
    public event Action<int, int>? Adjusted;

    public MenuView(Look look, float width)
    {
        _look = look;
        _width = width;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 4);
    }

    public void Apply(IReadOnlyList<MenuItem> items, int index)
    {
        while (_rows.Count < items.Count)
        {
            _rows.Add(MakeRow());
        }

        if (index != _lastIndex)
        {
            _lastIndex = index;
            _selectedAt = _clock;
        }

        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            row.Panel.Visible = i < items.Count;
            if (!row.Panel.Visible)
            {
                continue;
            }

            var item = items[i];
            var on = i == index;
            row.Label.Text = item.Label;
            if (_look == Look.Big)
            {
                // Seven or more entries (an UPDATE on top of the usual) drop a size, so the list and its
                // hint stay clear of the controls line at the bottom of the screen.
                row.Label.AddThemeFontSizeOverride("font_size", items.Count >= 7 ? 28 : 34);
            }
            row.Value.Text = item.Value;
            row.Value.Visible = item.Value.Length > 0;
            row.Left.Visible = row.Right.Visible = on && item.Adjustable;
            row.Panel.Modulate = new Color(1, 1, 1, item.Enabled ? 1f : 0.35f);
            row.Panel.AddThemeStyleboxOverride("panel", RowStyle(on));
            row.Label.AddThemeColorOverride("font_color", on ? (_look == Look.Big ? Brand.AmberHot : Colors.White) : _look == Look.Big ? Colors.White : Brand.Dim);
            row.Value.AddThemeColorOverride("font_color", _look == Look.Big ? (on ? Colors.White : Brand.Dim) : on ? Brand.AmberHot : Colors.White);
            row.Marker.Visible = on;
            row.Marker.QueueRedraw();
        }
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        if (_lastIndex >= 0 && _lastIndex < _rows.Count)
        {
            _rows[_lastIndex].Marker.QueueRedraw();
        }
    }

    private StyleBoxFlat RowStyle(bool on)
    {
        var s = new StyleBoxFlat
        {
            BgColor = on ? new Color(Brand.Amber, _look == Look.Big ? 0.13f : 0.16f) : _look == Look.Big ? new Color(0, 0, 0, 0) : new Color(1, 1, 1, 0.035f),
            BorderColor = on ? new Color(Brand.Amber, 0.75f) : new Color(1, 1, 1, _look == Look.Big ? 0f : 0.06f),
            ContentMarginLeft = _look == Look.Big ? 14 : 16,
            ContentMarginRight = 16,
            ContentMarginTop = _look == Look.Big ? 2 : 3,
            ContentMarginBottom = _look == Look.Big ? 2 : 3,
        };
        s.SetBorderWidthAll(1);
        if (_look == Look.Big)
        {
            s.SetBorderWidthAll(0);
            s.BorderWidthLeft = on ? 3 : 0;
        }

        s.SetCornerRadiusAll(_look == Look.Big ? 4 : 8);
        return s;
    }

    private Label Arrow(string glyph, int index, int dir)
    {
        var l = Brand.Text(glyph, Brand.Sans, 16, Brand.Amber);
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        l.CustomMinimumSize = new Vector2(22, 0);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        l.MouseFilter = MouseFilterEnum.Stop;
        l.MouseDefaultCursorShape = CursorShape.PointingHand;
        l.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Adjusted?.Invoke(index, dir);
                l.AcceptEvent();
            }
        };
        return l;
    }

    private Row MakeRow()
    {
        var index = _rows.Count;
        var row = new Row { Panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(_width, _look == Look.Compact ? 40 : 0), MouseDefaultCursorShape = CursorShape.PointingHand } };
        row.Panel.MouseEntered += () => Hovered?.Invoke(index);
        row.Panel.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Activated?.Invoke(index);
                row.Panel.AcceptEvent();
            }
        };
        var h = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        h.AddThemeConstantOverride("separation", 12);

        var size = _look == Look.Big ? 16f : 12f;
        row.Marker = new Drawn { CustomMinimumSize = new Vector2(size, size), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.Marker.Paint = d =>
        {
            // A gem-like pip that pulses gently on the selected row.
            var pulse = 0.75f + 0.25f * MathF.Sin((float)(_clock - _selectedAt) * 6f);
            var pop = (float)Math.Clamp((_clock - _selectedAt) / 0.15, 0, 1);
            var r = d.Size.X / 2 * (0.6f + 0.4f * pop);
            var c = d.Size / 2;
            d.DrawCircle(c, r + 3, new Color(Brand.Amber, 0.18f * pulse));
            d.DrawCircle(c, r, Brand.Amber);
            d.DrawCircle(c - new Vector2(r * 0.25f, r * 0.3f), r * 0.35f, new Color(1, 1, 1, 0.6f));
        };
        // Reserve the marker's space even when hidden so labels don't shift.
        var markerSlot = new Control { CustomMinimumSize = new Vector2(size, size), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        markerSlot.AddChild(row.Marker);
        h.AddChild(markerSlot);

        row.Label = _look == Look.Big
            ? Brand.Text("", Brand.Display, 34)
            : Brand.Text("", Brand.Tracked, 14);
        row.Label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        if (_look == Look.Big)
        {
            Brand.Shadow(row.Label, 8, 0.7f);
        }

        h.AddChild(row.Label);

        var spacer = new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        if (_look == Look.Compact)
        {
            h.AddChild(spacer);
        }

        row.Left = Arrow("◀", index, -1);
        h.AddChild(row.Left);

        row.Value = _look == Look.Big
            ? Brand.Text("", Brand.Sans, 18, Brand.Dim)
            : Brand.Text("", Brand.Display, 22);
        row.Value.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        if (_look == Look.Big)
        {
            row.Value.ClipText = true;
            row.Value.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            row.Value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            Brand.Shadow(row.Value, 6, 0.7f);
        }

        h.AddChild(row.Value);
        row.Right = Arrow("▶", index, 1);
        h.AddChild(row.Right);

        row.Panel.AddChild(h);
        AddChild(row.Panel);
        return row;
    }
}
