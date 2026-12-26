using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>One row of a menu. Adjustable rows change with ◀ ▶ (or the yellow/blue frets).</summary>
/// <param name="Badge">A tag at the row's right end, drawn like the site's small buttons (<see cref="ComingSoon"/>), or "".</param>
public sealed record MenuItem(string Label, string Value = "", string Hint = "", bool Enabled = true, bool Adjustable = false, string Badge = "")
{
    /// <summary>The badge for something planned but not built yet: the row still selects and says what it will do.</summary>
    public const string ComingSoon = "COMING SOON";
}

/// <summary>
/// A vertical menu, console style: rows are plain type on the background, and the focused row
/// sits on a solid amber band that slides between rows. Big: Anton labels like a game's main
/// menu. Compact: tracked caps with values on the right, for settings and results.
/// </summary>
public partial class MenuView : Control
{
    public enum Look
    {
        Big,
        Compact,
    }

    private readonly Look _look;
    private readonly float _width;
    private readonly List<Row> _rows = new();
    private readonly VBoxContainer _box;
    private readonly FocusBand _band;
    private int _index = -1;
    private int _count;
    private int _first;

    /// <summary>
    /// The most rows shown at once (0: all of them). A longer list shows a window of rows that follows the
    /// focused one, with a row of context past it, so nothing runs under the footer.
    /// </summary>
    public int MaxRows { get; set; }

    private sealed class Row
    {
        public Control Panel = null!;

        /// <summary>Space and a rule above a BACK row, setting it apart from the choices.</summary>
        public Control Sep = null!;
        public Label Label = null!;
        public Label Value = null!;
        public Label Left = null!;
        public Label Right = null!;
        public ColorRect Rule = null!;
        public PanelContainer Badge = null!;
        public Control BadgeGap = null!;
        public Label BadgeText = null!;
    }

    /// <summary>Mouse: pointer moved onto row i.</summary>
    public event Action<int>? Hovered;

    /// <summary>Mouse: row i clicked.</summary>
    public event Action<int>? Activated;

    /// <summary>Mouse wheel over the menu: -1 up, +1 down.</summary>
    public event Action<int>? Scrolled;

    /// <summary>Mouse: ◀ (-1) or ▶ (+1) clicked on row i.</summary>
    public event Action<int, int>? Adjusted;

    /// <param name="bleed">How far left of the menu the focus band reaches (to run it off the screen edge).</param>
    public MenuView(Look look, float width, float bleed = 0)
    {
        _look = look;
        _width = width;
        MouseFilter = MouseFilterEnum.Ignore;
        _band = new FocusBand { Bleed = bleed, CutSize = look == Look.Big ? Cut.Lg : Cut.Md };
        AddChild(_band);
        _box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _box.AddThemeConstantOverride("separation", 0);
        AddChild(_box);
        _box.MinimumSizeChanged += UpdateMinimumSize;
    }

    public override Vector2 _GetMinimumSize() => _box.GetCombinedMinimumSize();

    private const float SepHeight = 22;

    /// <summary>Compact rows a little closer together: a dialog with a long list.</summary>
    public bool Tight { get; set; }

    private float RowHeight(int count) => _look == Look.Big ? (count >= 7 ? 48 : 56) : Tight ? 37 : 42;

    public void Apply(IReadOnlyList<MenuItem> items, int index)
    {
        while (_rows.Count < items.Count)
        {
            _rows.Add(MakeRow());
        }

        if (items.Count != _count)
        {
            _count = items.Count;
            _band.Snap();
        }

        _index = index;
        var shown = MaxRows > 0 && items.Count > MaxRows ? MaxRows : items.Count;
        if (shown < items.Count)
        {
            if (index >= 0)
            {
                _first = Math.Min(_first, index - 1);
                _first = Math.Max(_first, index - shown + 2);
            }

            _first = Math.Clamp(_first, 0, items.Count - shown);
        }
        else
        {
            _first = 0;
        }

        var h = RowHeight(items.Count);
        var ink = new Color(0.04f, 0.03f, 0.06f);
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            row.Panel.Visible = i < items.Count && i >= _first && i < _first + shown;
            row.Sep.Visible = row.Panel.Visible && i > _first && IsBack(items[i]);
            if (!row.Panel.Visible)
            {
                continue;
            }

            var item = items[i];
            var on = i == index;
            row.Panel.CustomMinimumSize = new Vector2(_width, h);
            row.Label.Text = item.Label;
            if (_look == Look.Big)
            {
                // Seven or more entries (an UPDATE on top of the usual) drop a size.
                row.Label.AddThemeFontSizeOverride("font_size", items.Count >= 7 ? 30 : 36);
            }

            row.Value.Text = item.Value;
            row.Value.Visible = item.Value.Length > 0;
            row.Left.Visible = row.Right.Visible = on && item.Adjustable;
            row.Panel.Modulate = new Color(1, 1, 1, item.Enabled ? 1f : 0.35f);
            row.Rule.Visible = _look == Look.Compact && i < _first + shown - 1;
            row.Label.AddThemeColorOverride("font_color", on ? ink : _look == Look.Big ? Colors.White : Brand.Dim);
            row.Value.AddThemeColorOverride("font_color", on ? new Color(ink, 0.75f) : _look == Look.Big ? Brand.Faint : Colors.White);
            row.Left.AddThemeColorOverride("font_color", ink);
            row.Right.AddThemeColorOverride("font_color", ink);
            row.Badge.Visible = item.Badge.Length > 0;
            row.BadgeGap.Visible = row.Badge.Visible && !row.Value.Visible && _look == Look.Big;
            row.BadgeText.Text = item.Badge;
            if (row.Badge.Visible)
            {
                // The site's .btn-secondary .btn-sm: a faint white fill with white type; on the amber band, dark like a button on amber.
                row.Badge.AddThemeStyleboxOverride("panel", BadgeStyle(on ? new Color(ink, 0.88f) : new Color(1, 1, 1, 0.12f)));
                row.BadgeText.AddThemeColorOverride("font_color", on ? Brand.Amber : Colors.White);
            }

            row.Label.AddThemeConstantOverride("outline_size", on || _look == Look.Compact ? 0 : 8);
            row.Value.AddThemeConstantOverride("outline_size", on || _look == Look.Compact ? 0 : 6);
        }

        _band.Fill = index >= 0 && index < items.Count && !items[index].Enabled ? new Color(1, 1, 1, 0.18f) : Brand.Amber;
    }

    public override void _Process(double delta)
    {
        if (_index >= 0 && _index < _count && _rows[_index].Panel is { } p)
        {
            _band.Show(new Rect2(p.Position + new Vector2(0, 3), new Vector2(_width, p.Size.Y - 6)));
        }
        else
        {
            _band.Show(null);
        }
    }

    /// <summary>BACK and its kin ("BACK TO …"): the way out, set apart from the menu's choices.</summary>
    /// <summary>Rows set apart at the foot of a menu: going back, and leaving an online room.</summary>
    private static bool IsBack(MenuItem item) => item.Label is "BACK" or "LEAVE ROOM" || item.Label.StartsWith("BACK TO ", StringComparison.Ordinal);

    private static StyleBoxFlat BadgeStyle(Color bg)
    {
        var s = Cut.Box(bg, Cut.Xs + 2);
        s.ContentMarginLeft = s.ContentMarginRight = 12;
        s.ContentMarginTop = 5;
        s.ContentMarginBottom = 4;
        return s;
    }

    private Label Arrow(string glyph, int index, int dir)
    {
        var l = Brand.Text(glyph, Brand.Sans, 16, Brand.Ink);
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
        var inset = _look == Look.Big ? 0 : 16;
        var panel = new MarginContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        panel.AddThemeConstantOverride("margin_left", inset);
        panel.AddThemeConstantOverride("margin_right", 18);
        var row = new Row { Panel = panel };
        panel.MouseEntered += () => Hovered?.Invoke(index);
        panel.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Activated?.Invoke(index);
                panel.AcceptEvent();
            }
            else if (e is InputEventMouseButton { Pressed: true } wheel && wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                Scrolled?.Invoke(wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1);
                panel.AcceptEvent();
            }
        };

        // A hairline under compact rows instead of boxes (drawn first, so it sits behind the text).
        var holder = new Control { MouseFilter = MouseFilterEnum.Ignore };
        row.Rule = new ColorRect { Color = new Color(1, 1, 1, 0.08f), MouseFilter = MouseFilterEnum.Ignore };
        row.Rule.AnchorRight = 1;
        row.Rule.AnchorTop = row.Rule.AnchorBottom = 1;
        row.Rule.OffsetTop = -1;
        row.Rule.OffsetLeft = -inset;
        row.Rule.OffsetRight = 18;
        holder.AddChild(row.Rule);
        panel.AddChild(holder);

        var h = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        h.AddThemeConstantOverride("separation", 14);

        row.Label = _look == Look.Big
            ? Brand.Text("", Brand.Display, 36)
            : Brand.Text("", Brand.Tracked, 16);
        row.Label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        if (_look == Look.Big)
        {
            Brand.Shadow(row.Label, 8, 0.7f);
        }

        h.AddChild(row.Label);

        if (_look == Look.Compact)
        {
            h.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        }

        row.Left = Arrow("◀", index, -1);
        h.AddChild(row.Left);

        row.Value = _look == Look.Big
            ? Brand.Text("", Brand.SansBold, 17, Brand.Faint)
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

        // The badge sits at the row's right end, whatever the label and value take up: a value (Big) or the
        // spacer (Compact) already fills the middle; with no value, this gap does.
        row.BadgeGap = new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        h.AddChild(row.BadgeGap);
        row.Badge = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter, Visible = false };
        row.BadgeText = Brand.Text("", Brand.Tracked, 13);
        row.Badge.AddChild(row.BadgeText);
        h.AddChild(row.Badge);
        panel.AddChild(h);

        // Above a BACK row: a gap with a hairline across it (hidden on every other row).
        row.Sep = new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(_width, SepHeight), Visible = false };
        // Compact rows already have a rule under each one, so there the gap alone sets BACK apart.
        var line = new ColorRect { Color = new Color(1, 1, 1, 0.14f), MouseFilter = MouseFilterEnum.Ignore, Visible = _look == Look.Big };
        line.Position = new Vector2(inset, SepHeight / 2f);
        line.Size = new Vector2(_width - inset - 18, 1);
        row.Sep.AddChild(line);
        _box.AddChild(row.Sep);
        _box.AddChild(panel);
        return row;
    }
}
