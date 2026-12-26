using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Riffover.UI;

/// <summary>A chart as EXPLORE lists it: the song, who made it, from what, and which parts.</summary>
/// <param name="Parts">Short part tags ("GUITAR", "DRUMS").</param>
/// <param name="Badge">"VETTED" for checked listings, "YOURS" for your own charts in the preview.</param>
public sealed record ExploreRow(string Title, string Artist, string ByLine, string[] Parts, string Badge, string Stat);

/// <summary>The selected listing: provenance and what downloading it would give you.</summary>
public sealed record ExploreDetail(string Title, string Artist, string ByLine, (string Label, string Value)[] Facts, string[] PartLines, string Match)
{
    /// <summary>Small heading over the details.</summary>
    public string Eyebrow { get; init; } = "Listing";

    /// <summary>The detail's buttons, left to right; clicking one sends <see cref="UiKind.ExploreAction"/> with its index. Null: the preview's disabled buttons.</summary>
    public (string Label, bool Enabled)[]? Actions { get; init; }

    /// <summary>The button with keyboard / controller focus (solid amber), or -1 while choosing in the list (all dark).</summary>
    public int Focus { get; init; } = -1;

    public string Footer { get; init; } = "Charts only, never the music: you play the song in your own app, and Riffover checks it's the same recording.";
}

/// <summary>
/// The explore: a tab strip, a list and a fixed details column. The FREE SONGS tab is live
/// (download, play, switch chart, delete); the player-chart tabs are a preview, and the header says so.
/// </summary>
public partial class Hud
{
    /// <summary>Listings on screen at once; the rest scroll (wheel, arrows, Page Up/Down).</summary>
    public const int ExploreVisible = 6;

    private const float ExploreTop = 178;
    private const float ExploreRowHeight = 78;
    private const int ExploreFacts = 6;

    private Control _explore = null!;
    private HBoxContainer _exploreTabs = null!;
    private readonly List<(Control Tab, Label Text, ColorRect Line)> _exploreTabPool = new();
    private Control _exploreClip = null!, _exploreRowsHost = null!, _exploreDetailBox = null!;
    private FocusBand _exploreBand = null!;
    private Drawn _exploreScroll = null!;
    private Label _exploreEmpty = null!;
    private Label _exploreSearch = null!;
    private Label _exploreCount = null!;
    private Label _mdArtist = null!, _mdBy = null!, _mdMatch = null!, _mdParts = null!, _mdEyebrow = null!, _mdFooter = null!, _exploreBadge = null!;
    private Marquee _mdTitle = null!;
    private HBoxContainer _mdActions = null!;
    private Label _mdActionsHint = null!;
    private int _mdLastFocus = -1;
    private double _mdFocusAt = -10;
    private readonly List<(PanelContainer Pill, Label Text)> _mdActionPool = new();
    private readonly List<(Control Row, Label Label, Label Value)> _mdFacts = new();
    private readonly List<(Control Row, Marquee Title, Label Sub, Label Tags, Label Badge, Label Stat)> _explorePool = new();
    private float _exploreOffset;
    private int _exploreLastTop = -1;

    private void BuildExplore(Control root)
    {
        _explore = Group(root);
        Backdrop(_explore, 0.86f, 0.82f, 0.62f);
        Header(_explore, "Songs and charts from your sources", "EXPLORE", out var eyebrowRow);
        _exploreBadge = Brand.Text("", Brand.Tracked, 13, new Color("ff8ac0"));
        _exploreBadge.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        eyebrowRow.AddChild(Brand.Text("·", Brand.Tracked, 15, Brand.Faint));
        eyebrowRow.AddChild(_exploreBadge);

        // Search, top right: just start typing.
        var search = SearchField(_exploreSearch = Ellipsis(Brand.Text("", Brand.Mono, 17, Brand.Faint), 260));
        Place(_explore, search, Control.LayoutPreset.TopRight, new Vector2(-Margin, 66), growLeft: true);

        // Tabs: plain type on the header line, the current one lit with an amber underline.
        var tabRow = Row(14);
        tabRow.AddChild(Glyphs.Make("◀", 22));
        _exploreTabs = Row(30);
        tabRow.AddChild(_exploreTabs);
        tabRow.AddChild(Glyphs.Make("▶", 22));
        Place(_explore, tabRow, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop - 6));

        _exploreCount = Brand.Text("", Brand.MonoTracked, 13, Brand.Faint, HorizontalAlignment.Right);
        _exploreCount.CustomMinimumSize = new Vector2(220, 0);
        Place(_explore, _exploreCount, Control.LayoutPreset.TopLeft, new Vector2(SetListWidth - 220 - 10, ExploreTop + ExploreVisible * ExploreRowHeight + 4));

        _exploreClip = new Control { ClipContents = true, MouseFilter = Control.MouseFilterEnum.Pass, CustomMinimumSize = new Vector2(SetListWidth + 40, ExploreVisible * ExploreRowHeight) };
        _exploreClip.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true } mb && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                Emit(UiKind.Scroll, 0, mb.ButtonIndex == MouseButton.WheelUp ? -1 : 1);
                _exploreClip.AcceptEvent();
            }
        };
        _exploreBand = new FocusBand { CutSize = Cut.Lg, FlushLeft = true };
        _exploreBand.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _exploreClip.AddChild(_exploreBand);
        _exploreRowsHost = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _exploreRowsHost.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _exploreClip.AddChild(_exploreRowsHost);
        for (var i = 0; i < ExploreVisible; i++)
        {
            _explorePool.Add(MakeExploreRow(i));
        }

        Place(_explore, _exploreClip, Control.LayoutPreset.TopLeft, new Vector2(0, ExploreTop));

        _exploreScroll = Paint(new Vector2(3, ExploreVisible * ExploreRowHeight - 16), d =>
        {
            var total = _m.ExploreRows.Count;
            if (total <= ExploreVisible)
            {
                return;
            }

            d.DrawRect(new Rect2(Vector2.Zero, d.Size), new Color(1, 1, 1, 0.08f));
            d.DrawRect(new Rect2(0, d.Size.Y * _m.ExploreTop / total, d.Size.X, d.Size.Y * ExploreVisible / total), Brand.Amber);
        });
        Place(_explore, _exploreScroll, Control.LayoutPreset.TopLeft, new Vector2(SetListWidth + 34, ExploreTop + 8));

        _exploreEmpty = Wrap(Brand.Text("", Brand.Sans, 20, Brand.Dim), 560);
        Place(_explore, _exploreEmpty, Control.LayoutPreset.TopLeft, new Vector2(Margin, ExploreTop + 10));

        // The selected listing: a fixed column. Actions sit at the bottom whatever's above them.
        var (box, d) = Fixed(ColumnWidth, 480, 2);
        _exploreDetailBox = box;
        _mdEyebrow = Brand.Eyebrow("Listing");
        d.AddChild(_mdEyebrow);
        _mdTitle = new Marquee(Brand.Text("", Brand.Display, 38), ColumnWidth) { Active = true };
        Brand.Shadow(_mdTitle.Label, 8);
        d.AddChild(_mdTitle);
        _mdArtist = Brand.Text("", Brand.Sans, 18, Brand.Dim);
        _mdArtist.ClipText = true;
        _mdArtist.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        d.AddChild(_mdArtist);
        d.AddChild(Gap(4));
        _mdBy = Lines(Brand.Text("", Brand.SansBold, 13, Brand.AmberHot), ColumnWidth, 2);
        d.AddChild(_mdBy);
        d.AddChild(Gap(6));
        d.AddChild(Hairline(ColumnWidth, 0.14f));
        for (var i = 0; i < ExploreFacts; i++)
        {
            var row = Row(10);
            row.CustomMinimumSize = new Vector2(0, 21);
            var l = Brand.Text("", Brand.Tracked, 13, Brand.Faint);
            l.CustomMinimumSize = new Vector2(130, 0);
            l.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(l);
            var v = Brand.Text("", Brand.Sans, 15, Colors.White);
            v.ClipText = true;
            v.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            v.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            v.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(v);
            var holder = Col(0);
            holder.AddChild(row);
            holder.AddChild(Hairline(ColumnWidth, 0.06f));
            d.AddChild(holder);
            _mdFacts.Add((holder, l, v));
        }

        d.AddChild(Gap(6));
        _mdParts = Lines(Brand.Text("", Brand.Mono, 13, Brand.Dim), ColumnWidth, 3);
        d.AddChild(_mdParts);
        _mdMatch = Lines(Brand.Text("", Brand.SansBold, 14, Brand.Green.Lightened(0.3f)), ColumnWidth, 2);
        d.AddChild(_mdMatch);
        var spacer = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        d.AddChild(spacer);
        // Sits in the free space just above the buttons (it adds no height, so nothing moves), shown while focus is on them.
        _mdActionsHint = Brand.Text("▶  PICK AN ACTION", Brand.Tracked, 13, Brand.Amber);
        _mdActionsHint.MouseFilter = Control.MouseFilterEnum.Ignore;
        spacer.AddChild(_mdActionsHint);
        spacer.Resized += () => _mdActionsHint.Position = new Vector2(0, spacer.Size.Y - 20);
        _mdActions = Row(8);
        d.AddChild(_mdActions);
        d.AddChild(Gap(2));
        _mdFooter = Lines(Brand.Text("", Brand.Sans, 13, Brand.Faint), ColumnWidth, 2);
        d.AddChild(_mdFooter);
        Place(_explore, box, Control.LayoutPreset.TopRight, new Vector2(-Margin + 8, ExploreTop), growLeft: true);
    }

    private (Control Row, Marquee Title, Label Sub, Label Tags, Label Badge, Label Stat) MakeExploreRow(int slot)
    {
        var row = new Control { Position = new Vector2(0, slot * ExploreRowHeight), Size = new Vector2(SetListWidth, ExploreRowHeight) };
        Clickable(row, () => Emit(UiKind.ExploreActivate, _m.ExploreTop + slot), () => Emit(UiKind.ExploreHover, _m.ExploreTop + slot));
        var title = new Marquee(Brand.Text("", Brand.Display, 28), 430) { Position = new Vector2(Margin, 2) };
        title.Size = new Vector2(430, 42);
        row.AddChild(title);
        var sub = Brand.Text("", Brand.Sans, 16, Brand.Dim);
        sub.ClipText = true;
        sub.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        sub.Position = new Vector2(Margin, 35);
        sub.Size = new Vector2(430, 20);
        row.AddChild(sub);
        var tags = Brand.Text("", Brand.Tracked, 13, Brand.Faint);
        tags.ClipText = true;
        tags.Position = new Vector2(Margin, 54);
        tags.Size = new Vector2(430, 17);
        row.AddChild(tags);
        var badge = Brand.Text("", Brand.Tracked, 13, Brand.Green.Lightened(0.3f), HorizontalAlignment.Right);
        badge.Position = new Vector2(SetListWidth - 230, 16);
        badge.Size = new Vector2(200, 16);
        row.AddChild(badge);
        var stat = Brand.Text("", Brand.Mono, 15, Brand.Faint, HorizontalAlignment.Right);
        stat.Position = new Vector2(SetListWidth - 230, 36);
        stat.Size = new Vector2(200, 18);
        row.AddChild(stat);
        _exploreRowsHost.AddChild(row);
        return (row, title, sub, tags, badge, stat);
    }

    private static readonly (string, bool)[] PreviewActions = { ("GET CHART", false), ("RATE", false), ("REPORT", false) };

    /// <summary>The detail's buttons: the focused one is solid amber, the rest dark; disabled ones are dimmed and ignore clicks.</summary>
    private void ApplyExploreActions((string Label, bool Enabled)[] actions)
    {
        while (_mdActionPool.Count < actions.Length)
        {
            var pill = new PanelContainer();
            var text = Brand.Text("", Brand.Tracked, 14);
            pill.AddChild(text);
            // The primary (amber) button carries the chip, like the site's main buttons.
            Cut.AddChip(pill, Cut.Sm, () => pill.GetThemeStylebox("panel") is StyleBoxFlat { BgColor: var c } && c == Brand.Amber ? Brand.Amber : null);
            var index = _mdActionPool.Count;
            Clickable(pill, () =>
            {
                if (_m.ExploreDetail?.Actions is { } a && index < a.Length && a[index].Enabled)
                {
                    Emit(UiKind.ExploreAction, index);
                }
            });
            _mdActions.AddChild(pill);
            _mdActionPool.Add((pill, text));
        }

        var live = _m.ExploreDetail?.Actions != null;
        var focused = _m.ExploreFocused;
        var focus = live ? _m.ExploreDetail?.Focus ?? -1 : -1;
        if (focus != _mdLastFocus)
        {
            _mdLastFocus = focus;
            _mdFocusAt = _clock; // the newly focused button pops
        }

        _mdActionsHint.Modulate = new Color(1, 1, 1, focused && focus >= 0 ? 1f : 0f);
        var pulse = 0.5f + 0.5f * MathF.Sin((float)_clock * 5f);
        var popT = (float)Math.Clamp((_clock - _mdFocusAt) / 0.2, 0, 1);
        var pop = 1f + 0.1f * MathF.Sin(popT * MathF.PI);
        for (var i = 0; i < _mdActionPool.Count; i++)
        {
            var (pill, text) = _mdActionPool[i];
            pill.Visible = i < actions.Length;
            if (!pill.Visible)
            {
                continue;
            }

            var (label, enabled) = actions[i];
            var primary = live && enabled && i == focus;
            var usable = enabled && live;
            text.Text = label;
            // In the list, the buttons are dark; with focus on them, the focused one is solid amber with a soft pulsing
            // glow, and the others are outlined so they read as the choices around it.
            var s = Cut.Box(primary ? Brand.Amber : usable ? new Color(1, 1, 1, focused ? 0.1f : 0.12f) : new Color(1, 1, 1, 0.04f), Cut.Sm,
                !primary && usable && focused ? new Color(1, 1, 1, 0.35f) : null);
            s.ContentMarginLeft = 14;
            s.ContentMarginRight = 14;
            s.ContentMarginTop = 8;
            s.ContentMarginBottom = 8;
            if (primary && focused)
            {
                s.ShadowColor = new Color(Brand.Amber, 0.25f + 0.3f * pulse);
                s.ShadowSize = 10 + (int)(6 * pulse);
            }

            pill.AddThemeStyleboxOverride("panel", s);
            pill.PivotOffset = pill.Size / 2;
            pill.Scale = primary && focused ? new Vector2(pop, pop) : Vector2.One;
            text.AddThemeColorOverride("font_color", primary ? Brand.Ink : usable ? Colors.White : new Color(1, 1, 1, 0.3f));
            pill.MouseDefaultCursorShape = usable ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;
        }
    }

    private void ApplyExplore(double delta)
    {
        var m = _m;
        while (_exploreTabPool.Count < m.ExploreTabs.Count)
        {
            var tab = Col(6);
            var text = Brand.Text("", Brand.Tracked, 15);
            tab.AddChild(text);
            var line = new ColorRect { Color = Brand.Amber, CustomMinimumSize = new Vector2(0, 3), MouseFilter = Control.MouseFilterEnum.Ignore };
            tab.AddChild(line);
            var index = _exploreTabPool.Count;
            Clickable(tab, () => Emit(UiKind.ExploreTab, index));
            _exploreTabs.AddChild(tab);
            _exploreTabPool.Add((tab, text, line));
        }

        for (var i = 0; i < _exploreTabPool.Count; i++)
        {
            var (tab, text, line) = _exploreTabPool[i];
            tab.Visible = i < m.ExploreTabs.Count;
            if (!tab.Visible)
            {
                continue;
            }

            var on = i == m.ExploreTab;
            text.Text = m.ExploreTabs[i];
            text.AddThemeColorOverride("font_color", on ? Colors.White : Brand.Faint);
            line.Color = on ? Brand.Amber : new Color(0, 0, 0, 0);
        }

        _exploreBadge.Text = m.ExploreBadge;
        _exploreSearch.Text = m.ExploreQuery.Length > 0
            ? $"⌕ {m.ExploreQuery}{((int)(_clock * 2) % 2 == 0 ? "_" : " ")}"
            : "⌕ Type to search";
        _exploreSearch.AddThemeColorOverride("font_color", m.ExploreQuery.Length > 0 ? Colors.White : Brand.Faint);
        var total = m.ExploreRows.Count;
        _exploreCount.Text = total > 0 ? $"{m.ExploreIndex + 1} / {total}" : "";

        var empty = total == 0;
        _exploreClip.Visible = !empty;
        _exploreScroll.Visible = !empty;
        _exploreEmpty.Visible = empty;
        _exploreEmpty.Text = m.ExploreEmpty;
        _exploreDetailBox.Visible = !empty && m.ExploreDetail != null;
        _exploreScroll.QueueRedraw();

        if (_exploreLastTop >= 0 && m.ExploreTop != _exploreLastTop)
        {
            _exploreOffset += (m.ExploreTop - _exploreLastTop) * ExploreRowHeight;
            _exploreOffset = Math.Clamp(_exploreOffset, -ExploreRowHeight * 2, ExploreRowHeight * 2);
        }

        _exploreLastTop = m.ExploreTop;
        _exploreOffset *= MathF.Exp(-(float)delta * 22f);
        if (MathF.Abs(_exploreOffset) < 0.5f)
        {
            _exploreOffset = 0;
        }

        _exploreRowsHost.Position = new Vector2(0, _exploreOffset);
        var ink = new Color(0.04f, 0.03f, 0.06f);
        for (var i = 0; i < _explorePool.Count; i++)
        {
            var (row, title, sub, tags, badge, stat) = _explorePool[i];
            var index = m.ExploreTop + i;
            row.Visible = index < total;
            if (!row.Visible)
            {
                continue;
            }

            var r = m.ExploreRows[index];
            var on = index == m.ExploreIndex;
            title.Text = r.Title;
            title.Active = on;
            title.Label.AddThemeColorOverride("font_color", on ? ink : Colors.White);
            sub.Text = string.Join("  ·  ", new[] { r.Artist, r.ByLine }.Where(x => x.Length > 0));
            sub.AddThemeColorOverride("font_color", on ? new Color(ink, 0.72f) : Brand.Dim);
            tags.Text = string.Join("  ·  ", r.Parts);
            tags.AddThemeColorOverride("font_color", on ? new Color(ink, 0.75f) : Brand.Faint);
            badge.Text = r.Badge;
            badge.AddThemeColorOverride("font_color", on ? new Color(0.05f, 0.3f, 0.12f) : Brand.Green.Lightened(0.3f));
            stat.Text = r.Stat;
            stat.AddThemeColorOverride("font_color", on ? new Color(ink, 0.7f) : Brand.Faint);
        }

        var sel = m.ExploreIndex - m.ExploreTop;
        _exploreBand.Show(!empty && sel >= 0 && sel < ExploreVisible
            ? new Rect2(0, sel * ExploreRowHeight + _exploreOffset + 4, SetListWidth - 20, ExploreRowHeight - 8)
            : null);
        _exploreBand.Modulate = new Color(1, 1, 1, m.ExploreFocused ? 0.28f : 1f); // focus is on the buttons: the list steps back
        _exploreRowsHost.Modulate = new Color(1, 1, 1, m.ExploreFocused ? 0.5f : 1f);

        if (m.ExploreDetail is not { } det)
        {
            return;
        }

        _mdEyebrow.Text = det.Eyebrow.ToUpperInvariant();
        _mdFooter.Text = det.Footer;
        ApplyExploreActions(det.Actions ?? PreviewActions);
        _mdTitle.Text = det.Title;
        _mdArtist.Text = det.Artist;
        _mdBy.Text = det.ByLine;
        _mdParts.Text = string.Join("\n", det.PartLines);
        _mdMatch.Text = det.Match;
        for (var i = 0; i < _mdFacts.Count; i++)
        {
            var (holder, label, value) = _mdFacts[i];
            // Every row stays, empty or not, so nothing below shifts between listings; an empty row hides its rule.
            label.Text = i < det.Facts.Length ? det.Facts[i].Label : "";
            value.Text = i < det.Facts.Length ? det.Facts[i].Value : "";
            holder.GetChild<Control>(1).Modulate = new Color(1, 1, 1, i < det.Facts.Length ? 1 : 0);
        }
    }
}
