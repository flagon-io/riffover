using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>A chart as the marketplace lists it: the song, who made it, from what, and which parts.</summary>
/// <param name="Parts">Short part tags shown as chips ("GUITAR", "DRUMS").</param>
/// <param name="Badge">"VETTED" for checked listings, "YOURS" for your own charts in the preview.</param>
public sealed record MarketRow(string Title, string Artist, string ByLine, string[] Parts, string Badge, string Stat);

/// <summary>The selected listing: provenance and what downloading it would give you.</summary>
public sealed record MarketDetail(string Title, string Artist, string ByLine, (string Label, string Value)[] Facts, string[] PartLines, string Match)
{
    /// <summary>Small heading over the card.</summary>
    public string Eyebrow { get; init; } = "Listing";

    /// <summary>The card's buttons, left to right; clicking one sends <see cref="UiKind.MarketAction"/> with its index. Null: the preview's disabled buttons.</summary>
    public (string Label, bool Enabled)[]? Actions { get; init; }

    public string Footer { get; init; } = "Charts only, never the music: you play the song in your own app, and Riffover checks it's the same recording.";
}

/// <summary>
/// The marketplace: tabs, listings and a detail card. The FREE SONGS tab is live (download,
/// play, switch chart, delete); the player-chart tabs are a preview, and the header says so.
/// </summary>
public partial class Hud
{
    /// <summary>Listings on screen at once; the rest scroll (wheel, arrows, Page Up/Down).</summary>
    public const int MarketVisible = 4;

    private Control _market = null!;
    private HBoxContainer _marketTabs = null!;
    private readonly List<(PanelContainer Pill, Label Text)> _marketTabPool = new();
    private VBoxContainer _marketRows = null!;
    private PanelContainer _marketListCard = null!;
    private Label _marketEmpty = null!;
    private Label _marketSearch = null!;
    private Label _marketCount = null!;
    private PanelContainer _marketEmptyCard = null!;
    private PanelContainer _marketDetailCard = null!;
    private Label _mdTitle = null!, _mdArtist = null!, _mdBy = null!, _mdMatch = null!, _mdParts = null!, _mdEyebrow = null!, _mdFooter = null!, _marketBadge = null!;
    private HBoxContainer _mdActions = null!;
    private readonly List<(PanelContainer Pill, Label Text)> _mdActionPool = new();
    private VBoxContainer _mdFacts = null!;
    private readonly List<(PanelContainer Panel, Label Title, Label Sub, HBoxContainer Chips, Label Badge, Label Stat)> _marketPool = new();

    private void BuildMarket(Control root)
    {
        _market = Group(root);

        var header = Col(0);
        var eyebrowRow = Row(12);
        eyebrowRow.AddChild(Brand.Eyebrow("Songs and charts"));
        var preview = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        preview.AddThemeStyleboxOverride("panel", Brand.Pill(new Color(Brand.Hot, 0.18f), new Color(Brand.Hot, 0.7f)));
        _marketBadge = Brand.Text("", Brand.Tracked, 11, new Color("ff8ac0"));
        preview.AddChild(_marketBadge);
        eyebrowRow.AddChild(preview);
        header.AddChild(eyebrowRow);
        var title = Brand.Text("MARKETPLACE", Brand.Display, 60);
        Brand.Shadow(title, 10);
        header.AddChild(title);
        Place(_market, header, Control.LayoutPreset.TopLeft, new Vector2(64, 36));
        Place(_market, BackButton(), Control.LayoutPreset.TopRight, new Vector2(-64, 52), growLeft: true);

        _marketTabs = Row(8);
        Place(_market, _marketTabs, Control.LayoutPreset.TopLeft, new Vector2(64, 148));

        // Search, right-aligned over the list: just start typing.
        _marketSearch = Brand.Text("", Brand.MonoTracked, 12, Brand.Faint, HorizontalAlignment.Right);
        _marketSearch.CustomMinimumSize = new Vector2(600, 0);
        Place(_market, _marketSearch, Control.LayoutPreset.TopLeft, new Vector2(64, 176));

        _marketListCard = Card(600, 0.8f);
        _marketListCard.MouseFilter = Control.MouseFilterEnum.Pass;
        _marketListCard.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true } mb && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                Emit(UiKind.Scroll, 0, mb.ButtonIndex == MouseButton.WheelUp ? -1 : 1);
                _marketListCard.AcceptEvent();
            }
        };
        var listCol = Col(8);
        _marketRows = Col(6);
        listCol.AddChild(_marketRows);
        _marketCount = Brand.Text("", Brand.MonoTracked, 11, Brand.Faint, HorizontalAlignment.Center);
        listCol.AddChild(_marketCount);
        _marketListCard.AddChild(listCol);
        Place(_market, _marketListCard, Control.LayoutPreset.TopLeft, new Vector2(64, 198));

        _marketEmptyCard = Card(600, 0.8f);
        _marketEmpty = Wrap(Brand.Text("", Brand.Sans, 17, Brand.Dim), 540);
        _marketEmptyCard.AddChild(_marketEmpty);
        Place(_market, _marketEmptyCard, Control.LayoutPreset.TopLeft, new Vector2(64, 198));

        _marketDetailCard = Card(500, 0.86f);
        var d = Col(6);
        _mdEyebrow = Brand.Eyebrow("Listing");
        d.AddChild(_mdEyebrow);
        _mdTitle = Ellipsis(Brand.Text("", Brand.Display, 34), 454);
        d.AddChild(_mdTitle);
        _mdArtist = Ellipsis(Brand.Text("", Brand.Sans, 18, Brand.Dim), 454);
        d.AddChild(_mdArtist);
        _mdBy = Wrap(Brand.Text("", Brand.SansBold, 14, Brand.AmberHot), 454);
        d.AddChild(_mdBy);
        d.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        _mdFacts = Col(4);
        d.AddChild(_mdFacts);
        d.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        _mdParts = Wrap(Brand.Text("", Brand.Mono, 13, Brand.Dim), 454);
        d.AddChild(_mdParts);
        _mdMatch = Wrap(Brand.Text("", Brand.SansBold, 14, Brand.Green.Lightened(0.3f)), 454);
        d.AddChild(_mdMatch);
        d.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        _mdActions = Row(10);
        d.AddChild(_mdActions);
        _mdFooter = Wrap(Brand.Text("", Brand.Sans, 13, Brand.Faint), 454);
        d.AddChild(_mdFooter);
        _marketDetailCard.AddChild(d);
        Place(_market, _marketDetailCard, Control.LayoutPreset.TopRight, new Vector2(-64, 198), growLeft: true);
    }

    private static readonly (string, bool)[] PreviewActions = { ("GET CHART", false), ("RATE", false), ("REPORT", false) };

    /// <summary>The detail card's buttons: the first enabled one is the primary (amber), the rest outlined; disabled ones are dimmed and ignore clicks.</summary>
    private void ApplyMarketActions((string Label, bool Enabled)[] actions)
    {
        while (_mdActionPool.Count < actions.Length)
        {
            var pill = new PanelContainer();
            var text = Brand.Text("", Brand.Tracked, 12);
            pill.AddChild(text);
            var index = _mdActionPool.Count;
            Clickable(pill, () =>
            {
                if (_m.MarketDetail?.Actions is { } a && index < a.Length && a[index].Enabled)
                {
                    Emit(UiKind.MarketAction, index);
                }
            });
            _mdActions.AddChild(pill);
            _mdActionPool.Add((pill, text));
        }

        var live = _m.MarketDetail?.Actions != null;
        for (var i = 0; i < _mdActionPool.Count; i++)
        {
            var (pill, text) = _mdActionPool[i];
            pill.Visible = i < actions.Length;
            if (!pill.Visible)
            {
                continue;
            }

            var (label, enabled) = actions[i];
            var primary = live && enabled && i == 0;
            text.Text = label;
            var s = primary ? Brand.Pill(Brand.Amber)
                : enabled ? Brand.Pill(new Color(1, 1, 1, 0.08f), new Color(1, 1, 1, 0.45f))
                : Brand.Pill(new Color(1, 1, 1, 0.04f), new Color(1, 1, 1, 0.18f));
            s.ContentMarginLeft = s.ContentMarginRight = 14;
            s.ContentMarginTop = s.ContentMarginBottom = 7;
            pill.AddThemeStyleboxOverride("panel", s);
            text.AddThemeColorOverride("font_color", primary ? Colors.Black : enabled ? Colors.White : new Color(1, 1, 1, 0.35f));
            pill.MouseDefaultCursorShape = enabled && live ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;
        }
    }

    private void ApplyMarket()
    {
        var m = _m;
        while (_marketTabPool.Count < m.MarketTabs.Count)
        {
            var pill = new PanelContainer();
            var text = Brand.Text("", Brand.Tracked, 12);
            pill.AddChild(text);
            var index = _marketTabPool.Count;
            Clickable(pill, () => Emit(UiKind.MarketTab, index));
            _marketTabs.AddChild(pill);
            _marketTabPool.Add((pill, text));
        }

        for (var i = 0; i < _marketTabPool.Count; i++)
        {
            var (pill, text) = _marketTabPool[i];
            pill.Visible = i < m.MarketTabs.Count;
            if (!pill.Visible)
            {
                continue;
            }

            var on = i == m.MarketTab;
            text.Text = m.MarketTabs[i];
            var style = on ? Brand.Pill(Brand.Amber) : Brand.Pill(new Color(0, 0, 0, 0.45f), new Color(1, 1, 1, 0.18f));
            style.ContentMarginLeft = style.ContentMarginRight = 14;
            style.ContentMarginTop = style.ContentMarginBottom = 7;
            pill.AddThemeStyleboxOverride("panel", style);
            text.AddThemeColorOverride("font_color", on ? Colors.Black : Brand.Dim);
        }

        _marketBadge.Text = m.MarketBadge;
        _marketSearch.Text = m.MarketQuery.Length > 0
            ? $"⌕ {m.MarketQuery}{((int)(_clock * 2) % 2 == 0 ? "_" : " ")}"
            : "TYPE TO SEARCH";
        _marketSearch.AddThemeColorOverride("font_color", m.MarketQuery.Length > 0 ? Colors.White : Brand.Faint);
        var total = m.MarketRows.Count;
        _marketCount.Visible = total > MarketVisible;
        _marketCount.Text = $"{m.MarketTop + 1}–{Math.Min(total, m.MarketTop + MarketVisible)} OF {total}  ·  WHEEL OR ↑↓ TO SCROLL";

        var empty = m.MarketRows.Count == 0;
        _marketListCard.Visible = !empty;
        _marketEmptyCard.Visible = empty;
        _marketEmpty.Text = m.MarketEmpty;
        _marketDetailCard.Visible = !empty && m.MarketDetail != null;

        while (_marketPool.Count < Math.Min(MarketVisible, m.MarketRows.Count))
        {
            var panel = new PanelContainer { CustomMinimumSize = new Vector2(552, 0) };
            var slot = _marketPool.Count;
            Clickable(panel, () => Emit(UiKind.MarketActivate, _m.MarketTop + slot), () => Emit(UiKind.MarketHover, _m.MarketTop + slot));
            var row = Row(10);
            var col = Col(2);
            col.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var t = Ellipsis(Brand.Text("", Brand.Display, 22), 330);
            var s = Ellipsis(Brand.Text("", Brand.Sans, 13, Brand.Dim), 330);
            var chips = Row(6);
            col.AddChild(t);
            col.AddChild(s);
            col.AddChild(chips);
            row.AddChild(col);
            var right = Col(4);
            right.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            var badge = Brand.Text("", Brand.Tracked, 11, Brand.Green.Lightened(0.3f), HorizontalAlignment.Right);
            var stat = Brand.Text("", Brand.Mono, 12, Brand.Faint, HorizontalAlignment.Right);
            right.AddChild(badge);
            right.AddChild(stat);
            row.AddChild(right);
            panel.AddChild(row);
            _marketRows.AddChild(panel);
            _marketPool.Add((panel, t, s, chips, badge, stat));
        }

        for (var i = 0; i < _marketPool.Count; i++)
        {
            var (panel, t, s, chips, badge, stat) = _marketPool[i];
            var index = m.MarketTop + i;
            panel.Visible = index < m.MarketRows.Count;
            if (!panel.Visible)
            {
                continue;
            }

            var r = m.MarketRows[index];
            var on = index == m.MarketIndex;
            t.Text = r.Title;
            t.AddThemeColorOverride("font_color", on ? Brand.AmberHot : Colors.White);
            s.Text = $"{r.Artist}  ·  {r.ByLine}";
            badge.Text = r.Badge;
            stat.Text = r.Stat;
            foreach (var child in chips.GetChildren())
            {
                child.QueueFree();
            }

            foreach (var part in r.Parts)
            {
                var chip = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                var cs = Brand.Pill(new Color(1, 1, 1, 0.06f), new Color(1, 1, 1, 0.2f));
                cs.ContentMarginLeft = cs.ContentMarginRight = 8;
                cs.ContentMarginTop = cs.ContentMarginBottom = 2;
                chip.AddThemeStyleboxOverride("panel", cs);
                chip.AddChild(Brand.Text(part, Brand.Tracked, 10, Brand.Dim));
                chips.AddChild(chip);
            }

            var style = Brand.PanelStyle(on ? 0.75f : 0.3f, on ? new Color(Brand.Amber, 0.85f) : new Color(1, 1, 1, 0.05f), 10);
            style.ShadowSize = 0;
            style.ContentMarginLeft = style.ContentMarginRight = 14;
            style.ContentMarginTop = style.ContentMarginBottom = 8;
            panel.AddThemeStyleboxOverride("panel", style);
        }

        if (m.MarketDetail is not { } det)
        {
            return;
        }

        _mdEyebrow.Text = det.Eyebrow.ToUpperInvariant();
        _mdFooter.Text = det.Footer;
        ApplyMarketActions(det.Actions ?? PreviewActions);
        _mdTitle.Text = det.Title;
        _mdArtist.Text = det.Artist;
        _mdBy.Text = det.ByLine;
        _mdParts.Text = string.Join("\n", det.PartLines);
        _mdMatch.Text = det.Match;
        foreach (var child in _mdFacts.GetChildren())
        {
            child.QueueFree();
        }

        foreach (var (label, value) in det.Facts)
        {
            var row = Row(10);
            var l = Brand.Text(label, Brand.Tracked, 11, Brand.Faint);
            l.CustomMinimumSize = new Vector2(150, 0);
            row.AddChild(l);
            row.AddChild(Ellipsis(Brand.Text(value, Brand.Sans, 14, Colors.White), 294));
            _mdFacts.AddChild(row);
        }
    }
}
