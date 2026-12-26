using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Riffover.UI;

/// <summary>
/// A band, two to four seats: their panels on part select (and the join hint), their numbers,
/// judgements, banners and multipliers on stage, and a card each on the results screen. Every seat
/// keeps its own color (<see cref="Brand.SeatInk"/>: amber, pink, violet, cyan).
/// <para>
/// Two players keep the classic layout: player 1 picks in the instrument columns with player 2's
/// panel on the right; on stage player 1's numbers go top-left and player 2's top-right, with the song
/// in the middle. With three or four everyone picks in a panel, and on stage each seat's numbers sit
/// in its own column across the top (the song's name makes way).
/// </para>
/// Player 1's widgets on stage are the single-player HUD's own (Hud.Play.cs), moved; the others are
/// built here, one set per seat.
/// </summary>
public partial class Hud
{
    private const float P2PanelWidth = 300;
    private const int PanelMaxRows = 6;
    private const float PanelRowHeight = 44;

    /// <summary>Seat panels on part select, by seat (player 1's only shows with three or four).</summary>
    private sealed class PartPanel
    {
        public Control Root = null!;
        public FocusBand Band = null!;
        public Label Eyebrow = null!, DeviceLabel = null!, Name = null!, Ready = null!, Footer = null!;
        public readonly List<Label> Rows = new();
        public float Width;
    }

    private readonly PartPanel?[] _panels = new PartPanel?[4];
    private Label _joinHint = null!;
    private Control _partStage = null!;
    private bool _partPanelsOnly;

    /// <summary>A seat's widgets on stage (seats 1-3; player 1's are the single-player HUD's).</summary>
    private sealed class SeatWidgets
    {
        public Control Hud = null!;
        public VBoxContainer Col = null!;
        public Label Where = null!, Tag = null!, Score = null!, Streak = null!, Accuracy = null!, Judge = null!, JudgeSub = null!, Banner = null!;
        public Control StreakBox = null!;
        public StreakPop Pop = null!;
        public Drawn RailMult = null!;
        public int RailMultShown = 1;
        public double RailMultAt = -10;
        public int JudgeSerial = -1, BannerSerial = -1;
        public double JudgeAt = -10, BannerAt = -10;
        public Vector2? BannerAnchor;
    }

    /// <summary>The STREAK box's pop on a milestone: a quick scale up, the number and border flashing amber, and a small "50 STREAK" beside it.</summary>
    private sealed class StreakPop
    {
        public PanelContainer Box = null!;
        public StyleBoxFlat Style = null!;
        public Label Number = null!;
        public Label Tag = null!;
        public int Serial = -1;
        public double At = -10;
    }

    private readonly SeatWidgets?[] _seatW = new SeatWidgets?[4];
    private VBoxContainer _songCol = null!, _scoreCol = null!;
    private Label _scoreTag = null!, _scoreWhere = null!;
    private StreakPop _p1Pop = null!;
    private Vector2? _bannerAnchor;
    private int _layoutSeats = 1;

    // Results.
    private readonly List<Control> _resSolo = new();
    private GridContainer _resBand = null!;
    private readonly List<ResultCard> _resCards = new();

    private sealed class ResultCard
    {
        public Control Root = null!;
        public Label Tag = null!, Verdict = null!, Score = null!, Best = null!;
        public Drawn Stars = null!;
        public readonly Label[] Stats = new Label[4], Labels = new Label[4];
        public readonly List<Control> Cells = new();
        public HBoxContainer[] StatRows = new HBoxContainer[2];
    }

    private static string Who(int seat) => $"PLAYER {seat + 1}";

    /// <summary>A result card's player name from its label ("1ST  ·  SAM  ·  GUITAR EXPERT" → "SAM").</summary>
    private static string CardName(string label)
    {
        var parts = label.Split("  ·  ");
        return (parts.Length >= 3 ? parts[1] : parts[0]).ToUpperInvariant();
    }

    // --- Part select ------------------------------------------------------------

    private PartPanel BuildPanel(int seat)
    {
        var ink = Brand.SeatInk(seat);
        var p = new PartPanel();
        var root = p.Root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Size = new Vector2(P2PanelWidth, PartHeight) };
        var back = Paint(Vector2.Zero, d =>
        {
            var box = new Rect2(Vector2.Zero, d.Size);
            Cut.Fill(d, box, Cut.Xl, new Color(Brand.Ink, 0.55f));
            Cut.Outline(d, box, Cut.Xl, new Color(ink, 0.55f));
            Cut.Chip(d, box, Cut.Xl, ink);
        });
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(back);
        p.Band = new FocusBand { CutSize = Cut.Md, Fill = ink };
        p.Band.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(p.Band);
        p.Eyebrow = Brand.Eyebrow(Who(seat), ink);
        p.Eyebrow.Position = new Vector2(24, 20);
        root.AddChild(p.Eyebrow);
        p.DeviceLabel = Brand.Text("", Brand.Tracked, 13, Brand.Faint);
        p.DeviceLabel.Position = new Vector2(24, 42);
        root.AddChild(p.DeviceLabel);
        p.Name = Brand.Text("", Brand.Display, 40, ink);
        p.Name.Position = new Vector2(24, 62);
        root.AddChild(p.Name);
        for (var i = 0; i < PanelMaxRows; i++)
        {
            var row = Brand.Text("", Brand.Display, 26);
            root.AddChild(row);
            p.Rows.Add(row);
        }

        p.Ready = Brand.Text("READY", Brand.Display, 40, Brand.Green);
        root.AddChild(p.Ready);
        p.Footer = Brand.Text("", Brand.Tracked, 13, Brand.Dim);
        p.Footer.Position = new Vector2(24, PartHeight - 52);
        root.AddChild(p.Footer);
        _part.AddChild(root);
        SizePanel(p, P2PanelWidth);
        return p;
    }

    private static void SizePanel(PartPanel p, float width)
    {
        if (Math.Abs(p.Width - width) < 0.5f)
        {
            return;
        }

        p.Width = width;
        p.Root.Size = new Vector2(width, PartHeight);
        Ellipsis(p.Name, width - 48);
        Ellipsis(p.Eyebrow, width - 32);
        foreach (var row in p.Rows)
        {
            Ellipsis(row, width - 64);
        }

        Lines(p.Footer, width - 48, 2);
    }

    private void BuildPartSeats()
    {
        _joinHint = Brand.Text("", Brand.Tracked, 18, Brand.Hot, HorizontalAlignment.Right);
        Brand.Shadow(_joinHint, 6);
        Place(_part, _joinHint, Control.LayoutPreset.TopRight, new Vector2(-Margin, ContentTop + 6 + PartHeight + 16), growLeft: true);
    }

    /// <summary>Player 1 has picked and waits for the others.</summary>
    private bool P1Ready => _m.PartSeats.Count > 0 && _m.PartSeats[0].Step == 2;

    /// <summary>The width player 1's instrument columns get: all of it alone, less player 2's panel with two, none with three or four.</summary>
    private float PartColumnsWidth => _m.PartSeats.Count switch
    {
        2 => PartStageWidth - P2PanelWidth - PartColumnGap,
        _ => PartStageWidth,
    };

    private void ApplyPartSeats()
    {
        var m = _m;
        var seats = m.PartSeats;
        var count = seats.Count;
        _joinHint.Text = m.JoinHint;
        _joinHint.AddThemeColorOverride("font_color", Brand.SeatInk(Math.Max(1, count)));
        _joinHint.Visible = m.JoinHint.Length > 0;

        // Three or four: everyone in a panel, the columns make way.
        _partPanelsOnly = count >= 3;
        _partStage.Visible = !_partPanelsOnly;
        _partStepText.Visible = !_partPanelsOnly;

        var shown = new bool[_panels.Length];
        var width = count >= 3 ? (PartStageWidth - PartColumnGap * (count - 1)) / count : P2PanelWidth;
        for (var k = 0; k < count; k++)
        {
            var s = seats[k];
            if (s.Seat == 0 && count < 3)
            {
                continue; // two players: player 1 picks in the columns
            }

            var panel = _panels[s.Seat] ??= BuildPanel(s.Seat);
            shown[s.Seat] = true;
            SizePanel(panel, width);
            var x = count >= 3 ? Margin + k * (width + PartColumnGap) : Margin + PartStageWidth - P2PanelWidth;
            panel.Root.Position = new Vector2(x, ContentTop + 6);
            ApplyPanel(panel, s, seats);
        }

        for (var i = 0; i < _panels.Length; i++)
        {
            if (_panels[i] is { } p)
            {
                p.Root.Visible = shown[i];
                if (!shown[i])
                {
                    p.Band.Show(null);
                }
            }
        }
    }

    private void ApplyPanel(PartPanel panel, PartSeatHud s, IReadOnlyList<PartSeatHud> seats)
    {
        var m = _m;
        var ink = Brand.SeatInk(s.Seat);
        var keyboard = s.Device == "KEYBOARD";
        var choosing = s.Step == 0;
        // Three or four panels are too narrow for the step beside the name; the list below shows it anyway.
        var narrow = panel.Width < 300;
        panel.Eyebrow.Text = narrow && s.Line.Length == 0 && s.Step < 2 ? Who(s.Seat) : $"{Who(s.Seat)}  ·  {(choosing ? "INSTRUMENT" : s.Step == 1 ? (s.Line.Length > 0 ? s.Line : "DIFFICULTY") : s.Line.Length > 0 ? $"READY · {s.Line}" : "READY")}";
        panel.DeviceLabel.Text = s.Remote ? s.Device : keyboard ? "ON THE KEYBOARD" : "ON A GUITAR";
        var focused = s.Index < m.PartCards.Count ? m.PartCards[s.Index] : null;
        panel.Name.Visible = !choosing;
        panel.Name.Text = focused?.Name.ToUpperInvariant() ?? "";

        var top = choosing ? 70f : 118f;
        var count = choosing ? m.PartCards.Count : s.Rows.Count;
        var focus = choosing ? s.Index : s.Difficulty;
        var dark = new Color(0.04f, 0.03f, 0.06f);
        for (var i = 0; i < panel.Rows.Count; i++)
        {
            var row = panel.Rows[i];
            row.Visible = i < count;
            if (!row.Visible)
            {
                continue;
            }

            var playable = !choosing || (m.PartCards[i].Playable && (i >= s.CanPlay.Count || s.CanPlay[i]));
            row.Text = choosing ? m.PartCards[i].Name.ToUpperInvariant() : s.Rows[i].Name;
            row.Position = new Vector2(30, top + i * PanelRowHeight + 4);
            var on = i == focus;
            row.AddThemeColorOverride("font_color", on && s.Step < 2 ? dark : !playable ? Brand.Faint : on ? ink : Colors.White);
        }

        panel.Band.Show(s.Step < 2 && focus < count && !s.Remote ? new Rect2(12, top + focus * PanelRowHeight, panel.Width - 36, PanelRowHeight - 4) : null);
        panel.Ready.Visible = s.Step == 2;
        panel.Ready.Position = new Vector2(24, top + count * PanelRowHeight + 10);
        var dot = narrow ? "\n" : "  ·  ";
        var pick = keyboard ? "ENTER PICKS" : "GREEN PICKS";
        var back = keyboard ? "ESC" : "RED";
        var waitingFor = seats.Where(o => o.Seat != s.Seat && o.Step != 2).Select(o => o.Seat + 1).ToList();
        var readyOthers = seats.Where(o => o.Seat != s.Seat && o.Step == 2).Select(o => o.Seat + 1).ToList();
        var waiting = seats.Count == 2 && readyOthers.Count == 1 ? $"PLAYER {readyOthers[0]} IS READY.  " : "";
        var leave = s.Seat == 0 ? "BACK" : "LEAVES";
        panel.Footer.Text = s.Remote ? (s.Step == 2 ? "READY" : s.RemoteNote.Length > 0 ? s.RemoteNote : "PICKING ON THEIR PC")
            : s.Step switch
            {
                0 => $"{waiting}{pick}{dot}{back} {leave}",
                1 => $"{waiting}{pick}{dot}{back} BACK",
                _ => waitingFor.Count == 0 ? "STARTING…"
                    : $"WAITING FOR {(narrow ? "" : waitingFor.Count > 1 ? "PLAYERS " : "PLAYER ")}{string.Join(waitingFor.Count > 2 ? ", " : " AND ", waitingFor)}{dot}{back} BACK",
            };
    }

    // --- Playing ----------------------------------------------------------------

    private void BuildPlaySeats(Control root)
    {
        for (var seat = 1; seat < _seatW.Length; seat++)
        {
            var ink = Brand.SeatInk(seat);
            var w = _seatW[seat] = new SeatWidgets();
            var hud = w.Col = Col(8);
            hud.Alignment = BoxContainer.AlignmentMode.End;
            w.Where = Brand.Text("", Brand.MonoTracked, 13, Brand.Dim, HorizontalAlignment.Right);
            Brand.Shadow(w.Where, 6);
            w.Where.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            hud.AddChild(w.Where);
            w.Tag = Brand.Text("", Brand.MonoTracked, 13, ink, HorizontalAlignment.Right);
            Brand.Shadow(w.Tag, 6);
            w.Tag.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            hud.AddChild(w.Tag);
            w.Score = Brand.Text("0000000", Brand.MonoTracked, 24, ink, HorizontalAlignment.Right);
            hud.AddChild(HudBox("SCORE", w.Score, out _));
            w.Streak = Brand.Text("0", Brand.Mono, 24, Colors.White, HorizontalAlignment.Right);
            w.Streak.CustomMinimumSize = new Vector2(64, 0);
            var streakBox = HudBox("STREAK", w.Streak, out var style);
            hud.AddChild(streakBox);
            w.Pop = MakeStreakPop(streakBox, style, w.Streak);
            w.StreakBox = streakBox;
            w.Accuracy = Brand.Text("", Brand.MonoTracked, 14, Brand.Dim, HorizontalAlignment.Right);
            Brand.Shadow(w.Accuracy, 6);
            hud.AddChild(w.Accuracy);
            w.Hud = Group(root);
            w.Hud.Visible = false;
            Place(w.Hud, hud, Control.LayoutPreset.TopRight, new Vector2(-32, 26), growLeft: true);
            var widgets = w;
            var index = seat;
            w.RailMult = Paint(new Vector2(MultW, MultH + 22), d =>
            {
                var s = SeatOf(index);
                DrawRailMult(d, s?.Multiplier ?? 1, s?.Streak ?? 0, s?.SurgeActive ?? false, widgets.RailMultAt);
            });
            w.RailMult.Visible = false;
            w.Hud.AddChild(w.RailMult);

            w.Judge = Brand.Text("", Brand.Display, 30, Colors.White);
            Brand.Shadow(w.Judge, 8);
            Place(_play, w.Judge, Control.LayoutPreset.TopLeft, Vector2.Zero);
            w.JudgeSub = Brand.Text("", Brand.MonoTracked, 13, Brand.Dim);
            Brand.Shadow(w.JudgeSub, 6);
            Place(_play, w.JudgeSub, Control.LayoutPreset.TopLeft, Vector2.Zero);
            w.Banner = Brand.Text("", Brand.Display, 44, ink, HorizontalAlignment.Center);
            Brand.Shadow(w.Banner, 12);
            Place(_play, w.Banner, Control.LayoutPreset.TopLeft, Vector2.Zero);
            w.Judge.Visible = w.JudgeSub.Visible = w.Banner.Visible = false;
        }
    }

    private SeatHud? SeatOf(int seat) => _m.Seats.FirstOrDefault(s => s.Seat == seat);

    private static PanelContainer HudBox(string label, Label value, out StyleBoxFlat style)
    {
        var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        style = Brand.HudBox();
        box.AddThemeStyleboxOverride("panel", style);
        var row = Row(14);
        var l = Brand.Text(label, Brand.MonoTracked, 14, Brand.Dim);
        l.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(l);
        row.AddChild(value);
        box.AddChild(row);
        return box;
    }

    /// <summary>The pop for a STREAK box; its "50 STREAK" tag hangs beside the box, outside the layout.</summary>
    private static StreakPop MakeStreakPop(PanelContainer box, StyleBoxFlat style, Label number)
    {
        var tag = Brand.Text("", Brand.MonoTracked, 14, Brand.AmberHot);
        Brand.Shadow(tag, 6);
        tag.Visible = false;
        var holder = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        holder.AddChild(tag);
        box.AddChild(holder); // a PanelContainer child fills it: the tag is placed against the box's own rect
        return new StreakPop { Box = box, Style = style, Number = number, Tag = tag };
    }

    /// <summary>Each frame: a STREAK box mid-pop scales about its middle, its border and number flash amber, and the tag fades out beside it.</summary>
    /// <param name="tagLeft">Beside the box: left of it, else right; <paramref name="under"/> instead puts it below, over the accuracy line.</param>
    private void ProcessStreakPop(StreakPop pop, int milestone, int serial, bool tagLeft, Label? under = null)
    {
        if (serial != pop.Serial)
        {
            var first = pop.Serial < 0;
            pop.Serial = serial;
            pop.At = first && serial == 0 ? -10 : _clock;
            pop.Tag.Text = $"{milestone} STREAK";
        }

        var t = (float)Math.Clamp((_clock - pop.At) / 0.25, 0, 1);
        var flash = (1 - t) * (1 - t);
        var scale = 1 + 0.12f * flash;
        pop.Box.PivotOffset = pop.Box.Size / 2;
        pop.Box.Scale = new Vector2(scale, scale);
        pop.Style.BorderColor = new Color(1, 1, 1, 0.15f).Lerp(Brand.AmberHot, flash);
        pop.Number.AddThemeColorOverride("font_color", Colors.White.Lerp(Brand.AmberHot, flash));

        // The tag stays a little longer than the pop, then fades.
        var tagT = (float)Math.Clamp((_clock - pop.At) / 1.1, 0, 1);
        pop.Tag.Visible = tagT < 1 && pop.Tag.Text.Length > 0;
        var alpha = Math.Clamp(1.4f - tagT * 1.4f, 0, 1);
        if (under != null)
        {
            under.Modulate = new Color(1, 1, 1, pop.Tag.Visible ? 1 - alpha : 1); // the tag stands in for it a moment
        }

        if (!pop.Tag.Visible)
        {
            return;
        }

        var size = pop.Tag.GetCombinedMinimumSize();
        pop.Tag.Size = size;
        var y = (pop.Box.Size.Y - size.Y) / 2;
        var gap = 12 + pop.Box.Size.X * 0.07f; // clear of the box at the top of its pop
        pop.Tag.Position = under != null
            ? new Vector2((pop.Box.Size.X - size.X) / 2, pop.Box.Size.Y + pop.Box.Size.Y * 0.07f + 8).Round()
            : new Vector2(tagLeft ? -size.X - gap : pop.Box.Size.X + gap, y).Round();
        pop.Tag.Modulate = new Color(1, 1, 1, alpha);
    }

    /// <summary>Moves a control to another corner (Place without adding it again).</summary>
    private static void Reanchor(Control c, Control.LayoutPreset preset, Vector2 offset, Control.GrowDirection grow)
    {
        c.GrowHorizontal = grow;
        c.SetAnchorsAndOffsetsPreset(preset, Control.LayoutPresetMode.Minsize);
        c.OffsetLeft += offset.X;
        c.OffsetRight += offset.X;
        c.OffsetTop += offset.Y;
        c.OffsetBottom += offset.Y;
    }

    /// <summary>Centers a control on a fraction of the screen's width, <paramref name="y"/> from the top.</summary>
    private static void AnchorColumn(Control c, float fx, float y)
    {
        c.GrowHorizontal = Control.GrowDirection.Both;
        c.AnchorLeft = c.AnchorRight = fx;
        c.AnchorTop = c.AnchorBottom = 0;
        c.OffsetLeft = c.OffsetRight = 0;
        c.OffsetTop = c.OffsetBottom = y;
    }

    /// <summary>How a seat's numbers line up: to the left edge, the right edge, or centered in its column.</summary>
    private static void AlignSeatCol(VBoxContainer col, Label accuracy, Control? keep, HorizontalAlignment align)
    {
        var flags = align switch
        {
            HorizontalAlignment.Left => Control.SizeFlags.ShrinkBegin,
            HorizontalAlignment.Center => Control.SizeFlags.ShrinkCenter,
            _ => Control.SizeFlags.ShrinkEnd,
        };
        foreach (var child in col.GetChildren())
        {
            if (child is Control c && c != keep)
            {
                c.SizeFlagsHorizontal = flags;
            }
        }

        accuracy.HorizontalAlignment = align;
    }

    /// <summary>Places every seat's numbers for <paramref name="count"/> seats on stage (1: the single-player layout).</summary>
    private void LayoutSeats(int count)
    {
        if (count == _layoutSeats)
        {
            return;
        }

        _layoutSeats = count;
        _accuracy.Modulate = Colors.White; // a band's streak tag may have faded it (ProcessStreakPop)
        foreach (var w in _seatW)
        {
            if (w != null)
            {
                w.Accuracy.Modulate = Colors.White;
            }
        }

        var two = count == 2;
        var band = count >= 3;

        // The song: top-left alone, in the middle with two, out of the way with three or four.
        _songCol.Visible = !band;
        Reanchor(_songCol, two ? Control.LayoutPreset.CenterTop : Control.LayoutPreset.TopLeft, two ? new Vector2(0, 22) : new Vector2(28, 22),
            two ? Control.GrowDirection.Both : Control.GrowDirection.End);
        foreach (var label in new[] { _playTitle, _playArtist, _songTime, _playMods })
        {
            label.HorizontalAlignment = two ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        }

        // Player 1: top-right alone, top-left with two, the first column with more.
        if (band)
        {
            AnchorColumn(_scoreCol, 0.5f / count, 22);
            AlignSeatCol(_scoreCol, _accuracy, null, HorizontalAlignment.Center);
            _scoreTag.HorizontalAlignment = HorizontalAlignment.Center;
        }
        else
        {
            Reanchor(_scoreCol, two ? Control.LayoutPreset.TopLeft : Control.LayoutPreset.TopRight, two ? new Vector2(32, 26) : new Vector2(-32, 26),
                two ? Control.GrowDirection.End : Control.GrowDirection.Begin);
            AlignSeatCol(_scoreCol, _accuracy, _scoreTag, two ? HorizontalAlignment.Left : HorizontalAlignment.Right);
            _scoreTag.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            _scoreTag.HorizontalAlignment = HorizontalAlignment.Left;
        }

        _scoreCol.Alignment = BoxContainer.AlignmentMode.End;
    }

    private void HideSeatHuds()
    {
        foreach (var w in _seatW)
        {
            if (w != null)
            {
                w.Hud.Visible = false;
            }
        }
    }

    private void ApplyPlaySeats()
    {
        var m = _m;
        var seats = m.Seats;
        var count = Math.Max(1, seats.Count);
        LayoutSeats(count);
        _scoreCol.Visible = count == 1 || m.Screen != Screen.Paused; // in a band it's top left, where PAUSED goes
        var p1 = SeatOf(0);
        _songCol.Visible = count < 3 && !(count == 2 && m.Vocals != null); // with two and a singer, the vocal track has the middle

        // Three or four with a singer: just the scores across the top, so the vocal track fits under them.
        var compact = count >= 3 && m.Vocals != null;
        _p1StreakBox.Visible = _accuracy.Visible = !compact;
        foreach (var sw in _seatW)
        {
            if (sw != null)
            {
                sw.StreakBox.Visible = sw.Accuracy.Visible = !compact;
            }
        }

        _scoreTag.Visible = count > 1 && !m.Editing && !m.Recording;
        _scoreTag.Text = p1?.Label ?? "";
        _scoreWhere.Text = p1?.Where ?? "";
        _scoreWhere.Visible = _scoreTag.Visible && _scoreWhere.Text.Length > 0;
        _scoreWhere.AddThemeColorOverride("font_color", p1?.WhereInk ?? Brand.Dim);
        _scoreWhere.HorizontalAlignment = _scoreTag.HorizontalAlignment;

        for (var seat = 1; seat < _seatW.Length; seat++)
        {
            var w = _seatW[seat]!;
            var slot = seats.FindIndex(s => s.Seat == seat);
            var on = slot >= 0 && _scoreHud.Visible;
            w.Hud.Visible = on;
            if (slot < 0)
            {
                w.Judge.Visible = w.JudgeSub.Visible = w.Banner.Visible = false;
                continue;
            }

            var s = seats[slot];
            w.Hud.Modulate = new Color(1, 1, 1, s.Faded ? 0.55f : 1f);
            if (count >= 3)
            {
                AnchorColumn(w.Col, (slot + 0.5f) / count, 22);
                AlignSeatCol(w.Col, w.Accuracy, null, HorizontalAlignment.Center);
                w.Tag.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                Reanchor(w.Col, Control.LayoutPreset.TopRight, new Vector2(-32, 26), Control.GrowDirection.Begin);
                AlignSeatCol(w.Col, w.Accuracy, null, HorizontalAlignment.Right);
                w.Tag.HorizontalAlignment = HorizontalAlignment.Right;
            }

            w.Tag.Text = s.Label;
            w.Where.Text = s.Where;
            w.Where.Visible = s.Where.Length > 0;
            w.Where.AddThemeColorOverride("font_color", s.WhereInk);
            w.Where.HorizontalAlignment = w.Tag.HorizontalAlignment;
            w.Score.Text = s.Score.ToString("N0").PadLeft(7, '0');
            w.Streak.Text = s.Streak.ToString();
            w.Accuracy.Text = s.AccuracyPct > 0 ? $"{s.AccuracyPct}% ACCURACY" : "";
            if (s.JudgeSerial != w.JudgeSerial)
            {
                w.JudgeSerial = s.JudgeSerial;
                w.JudgeAt = _clock;
                w.Judge.Text = s.JudgeText;
                w.JudgeSub.Text = s.JudgeSub;
                w.Judge.AddThemeColorOverride("font_color", s.JudgeColor);
            }

            if (s.BannerSerial != w.BannerSerial)
            {
                w.BannerSerial = s.BannerSerial;
                w.BannerAt = _clock;
                w.Banner.Text = s.BannerText;
                w.BannerAnchor = null; // latched on the next frame, where the highway is then
            }
        }
    }

    /// <summary>
    /// Where a seat's judgement goes in a band: the outside gutter of its highway (left of the leftmost,
    /// right of the rightmost), a little above the strike line; above the far end for a highway in the
    /// middle or when that gutter's too narrow.
    /// </summary>
    private Vector2 SeatJudgeSpot(Label judge, SeatHud s, int slot, int count, float bannerY)
    {
        var area = _play.GetRect().Size;
        var widest = Math.Max(judge.Size.X * 1.2f, 160);
        var left = slot == 0;
        var outer = left || slot == count - 1;
        var x = left ? s.StrikeLeft.X - 32 - widest : s.StrikeRight.X + 32;
        if (!outer || x < 24 || x + widest > area.X - 24)
        {
            // Under its banner, in the middle of its own column, so it never meets a neighbour's.
            var column = count == 2 ? s.HighwayFar.X : (slot + 0.5f) / count * area.X;
            return new Vector2(column - judge.Size.X / 2, bannerY + 40 + 34 + judge.Size.Y / 2);
        }

        return new Vector2(x, (left ? s.StrikeLeft.Y : s.StrikeRight.Y) - 80);
    }

    /// <summary>The middle of a seat's banners in a band: over its own side (the far ends meet in the middle), held still once shown.</summary>
    private Vector2 SeatBannerCenter(SeatHud s, int slot, int count, float bannerY)
    {
        var area = _play.GetRect().Size;
        if (count == 2)
        {
            return slot == 0
                ? new Vector2(Math.Min(area.X * 0.25f, s.HighwayFar.X), bannerY + 40)
                : new Vector2(Math.Max(area.X * 0.75f, s.HighwayFar.X), bannerY + 40);
        }

        var column = (slot + 0.5f) / count * area.X;
        return new Vector2(column, bannerY + 40);
    }

    private static float BannerScale(int count) => count switch
    {
        <= 1 => 1f,
        2 => 0.72f,
        _ => 0.56f,
    };

    private void ProcessPlaySeats()
    {
        var seats = _m.Seats;
        var count = seats.Count;
        for (var seat = 1; seat < _seatW.Length; seat++)
        {
            var w = _seatW[seat]!;
            var slot = seats.FindIndex(x => x.Seat == seat);
            var s = slot >= 0 ? seats[slot] : null;
            var show = s is { HighwayKnown: true, Faded: false } && count > 1;
            w.Judge.Visible = w.JudgeSub.Visible = w.Banner.Visible = show;
            if (s != null)
            {
                // With two, beside the box toward the middle; a band has no room between columns, so under it.
                ProcessStreakPop(w.Pop, s.StreakMilestone, s.StreakSerial, tagLeft: true, under: count >= 3 ? w.Accuracy : null);
            }

            if (!show)
            {
                continue;
            }

            var bannerY = Math.Max(s!.HighwayFar.Y - 18 - w.Banner.Size.Y / 2, Math.Max(64, VocalsBottom) + w.Banner.Size.Y / 2);
            var judgeAt = SeatJudgeSpot(w.Judge, s, LaneOf(s, slot), Lanes(count), bannerY);
            var jt = (float)(_clock - w.JudgeAt);
            var ja = Math.Clamp(1f - (jt - 0.22f) / 0.25f, 0f, 1f);
            var pop = 1.18f - 0.18f * Math.Clamp(jt / 0.07f, 0f, 1f);
            w.Judge.PivotOffset = new Vector2(0, w.Judge.Size.Y / 2);
            w.Judge.Scale = new Vector2(pop, pop);
            w.Judge.Modulate = new Color(1, 1, 1, ja);
            w.JudgeSub.Modulate = new Color(1, 1, 1, ja * 0.9f);
            w.Judge.Position = judgeAt - new Vector2(0, w.Judge.Size.Y / 2 + jt * 14f);
            w.JudgeSub.Position = new Vector2(judgeAt.X + 2, w.Judge.Position.Y + w.Judge.Size.Y - 4);

            var bt = (float)(_clock - w.BannerAt);
            var ba = Math.Clamp(Math.Min(bt / 0.12f, 1f - (bt - 1.4f) / 0.4f), 0f, 1f);
            var bs = (0.85f + 0.15f * Math.Clamp(bt / 0.15f, 0f, 1f)) * BannerScale(count);
            w.Banner.PivotOffset = w.Banner.Size / 2;
            w.Banner.Scale = new Vector2(bs, bs);
            w.Banner.Modulate = new Color(1, 1, 1, ba);
            w.BannerAnchor ??= SeatBannerCenter(s, LaneOf(s, slot), Lanes(count), bannerY); // the camera sways: the banner doesn't follow it
            w.Banner.Position = w.BannerAnchor.Value - w.Banner.Size / 2;
        }
    }

    /// <summary>Each seat's multiplier beside its highway: the outer seats' outside their rail caps, a middle seat's under its strike line.</summary>
    private void ProcessRailsSeats()
    {
        var seats = _m.Seats;
        var count = seats.Count;
        for (var seat = 1; seat < _seatW.Length; seat++)
        {
            var w = _seatW[seat]!;
            var slot = seats.FindIndex(x => x.Seat == seat);
            var s = slot >= 0 ? seats[slot] : null;
            w.RailMult.Visible = s is { RailsKnown: true, Out: false, Faded: false } && count > 1;
            if (!w.RailMult.Visible)
            {
                continue;
            }

            if (s!.Multiplier != w.RailMultShown)
            {
                w.RailMultAt = s.Multiplier > w.RailMultShown ? _clock : -10;
                w.RailMultShown = s.Multiplier;
            }

            w.RailMult.Size = w.RailMult.CustomMinimumSize;
            w.RailMult.Position = RailMultSpot(s, LaneOf(s, slot), Lanes(count));
            w.RailMult.QueueRedraw();
        }
    }

    /// <summary>A seat's highway slot: its lane when known (a singer takes none), else its place among the seats.</summary>
    private static int LaneOf(SeatHud s, int slot) => s.Lane >= 0 ? s.Lane : slot;

    /// <summary>How many highways the seats' feedback is spread over.</summary>
    private int Lanes(int seats) => _m.HighwayCount > 0 ? Math.Min(seats, _m.HighwayCount) : seats;

    private static Vector2 RailMultSpot(SeatHud s, int slot, int count)
    {
        if (slot == 0)
        {
            return new Vector2(s.RailCapLeft.X - 30 - MultW, s.RailCapLeft.Y - 4 - MultH / 2).Round();
        }

        if (slot == count - 1)
        {
            return new Vector2(s.RailCapRight.X + 30, s.RailCapRight.Y - 4 - MultH / 2).Round();
        }

        var mid = (s.RailCapLeft + s.RailCapRight) / 2;
        return new Vector2(mid.X - MultW / 2, mid.Y + 36).Round();
    }

    // --- Results ----------------------------------------------------------------

    private const float CardWidth = 328;

    /// <summary>A card per seat in place of the one big score (from the stars down to the best line): two side by side, or two rows of two.</summary>
    private void BuildResultsSeats(VBoxContainer col, Control first, Control last)
    {
        var from = first.GetIndex();
        var to = last.GetIndex();
        for (var i = from; i <= to; i++)
        {
            _resSolo.Add(col.GetChild<Control>(i));
        }

        var grid = _resBand = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
        grid.AddThemeConstantOverride("h_separation", 24);
        grid.AddThemeConstantOverride("v_separation", 8);
        for (var c = 0; c < 4; c++)
        {
            var card = new ResultCard();
            var index = c;
            var root = Col(2);
            card.Root = root;
            root.CustomMinimumSize = new Vector2(CardWidth, 0);
            card.Tag = Ellipsis(Brand.Text("", Brand.Tracked, 14, Brand.AmberHot), CardWidth);
            root.AddChild(card.Tag);
            card.Verdict = Ellipsis(Brand.Text("", Brand.Display, 26, Colors.White), CardWidth);
            root.AddChild(card.Verdict);
            var scoreRow = Row(16);
            card.Score = Brand.Text("", Brand.Display, 56, Colors.White);
            Brand.Shadow(card.Score, 8);
            scoreRow.AddChild(card.Score);
            root.AddChild(scoreRow);
            card.Stars = Paint(new Vector2(160, 26), d =>
            {
                var r = index < _m.ResultSeats.Count ? _m.ResultSeats[index] : null;
                var n = r?.Results.Stars ?? 0;
                var fill = Brand.SeatFill(r?.Seat ?? 0);
                for (var i = 0; i < 5; i++)
                {
                    var t = (float)Math.Clamp((_clock - _resultsAt - 0.15 - i * 0.12) / 0.18, 0, 1);
                    var ctr = new Vector2(12 + i * 30, d.Size.Y / 2);
                    DrawStar(d, ctr, 11, new Color(1, 1, 1, 0.12f));
                    if (i < n && t > 0)
                    {
                        DrawStar(d, ctr, 11 * (1.4f - 0.4f * t), new Color(fill, t));
                    }
                }
            });
            card.Stars.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            root.AddChild(card.Stars);
            root.AddChild(Gap(6));
            root.AddChild(Hairline(CardWidth, 0.12f));
            root.AddChild(Gap(6));
            var labels = StatLabels;
            for (var r = 0; r < 2; r++)
            {
                var row = card.StatRows[r] = Row(0);
                root.AddChild(row);
                if (r == 0)
                {
                    root.AddChild(Gap(4));
                }
            }

            for (var i = 0; i < 4; i++)
            {
                var cell = Col(0);
                cell.CustomMinimumSize = new Vector2(CardWidth / 2, 0);
                var v = Brand.Text("", Brand.Display, 26);
                cell.AddChild(v);
                cell.AddChild(card.Labels[i] = Brand.Text(labels[i], Brand.Tracked, 13, Brand.Faint));
                card.StatRows[i / 2].AddChild(cell);
                card.Stats[i] = v;
                card.Cells.Add(cell);
            }

            root.AddChild(Gap(4));
            root.AddChild(Hairline(CardWidth, 0.12f));
            root.AddChild(Gap(6));
            card.Best = Lines(Brand.Text("", Brand.SansBold, 13, Brand.Dim), CardWidth, 2);
            root.AddChild(card.Best);
            grid.AddChild(root);
            _resCards.Add(card);
        }

        col.AddChild(grid);
        col.MoveChild(grid, from);
        grid.Visible = false;
    }

    /// <summary>Lays the cards out for two (each with its verdict, stats in two rows) or three and four (compact: stars beside the score, stats in one row).</summary>
    private void LayoutResultCards(bool compact)
    {
        foreach (var card in _resCards)
        {
            card.Verdict.Visible = !compact;
            card.Root.AddThemeConstantOverride("separation", compact ? 0 : 2);
            card.Score.AddThemeFontSizeOverride("font_size", compact ? 40 : 56);
            var scoreRow = card.Score.GetParent<HBoxContainer>();
            if (compact && card.Stars.GetParent() != scoreRow)
            {
                card.Stars.Reparent(scoreRow);
            }
            else if (!compact && card.Stars.GetParent() == scoreRow)
            {
                card.Stars.Reparent(card.Root);
                card.Root.MoveChild(card.Stars, scoreRow.GetIndex() + 1);
            }

            for (var i = 0; i < 4; i++)
            {
                var cell = card.Cells[i];
                var row = compact ? card.StatRows[0] : card.StatRows[i / 2];
                if (cell.GetParent() != row)
                {
                    cell.Reparent(row);
                }

                row.MoveChild(cell, compact ? i : i % 2);
                cell.CustomMinimumSize = new Vector2(compact ? CardWidth * CompactCells[i] : CardWidth / 2, 0);
                card.Labels[i].Text = (compact ? CompactLabels : StatLabels)[i];
                card.Stats[i].AddThemeFontSizeOverride("font_size", compact ? 22 : 26);
            }

            card.StatRows[1].Visible = !compact;
        }
    }

    private static readonly string[] StatLabels = { "ACCURACY", "NOTES", "BEST STREAK", "PERFECT" };

    // Three or four cards put the four stats on one row: shorter labels, and room for the notes count.
    private static readonly string[] CompactLabels = { "ACC", "NOTES", "STREAK", "PERFECT" };
    private static readonly float[] CompactCells = { 0.18f, 0.3f, 0.25f, 0.27f };

    private bool? _resCompact;

    private void ApplyResultsSeats(ResultsInfo p1)
    {
        var seats = _m.ResultSeats;
        var band = seats.Count > 1;
        _resBand.Visible = band;
        var bestRow = _resBest.GetParent<Control>(); // ApplyResults shows it when there's a best line
        foreach (var c in _resSolo)
        {
            if (c != bestRow)
            {
                c.Visible = !band;
            }
        }

        if (!band)
        {
            if (_resCompact == true)
            {
                _resBanner.AddThemeFontSizeOverride("font_size", 88);
                _resCompact = null;
            }

            return;
        }

        bestRow.Visible = false;
        var compact = seats.Count >= 3;
        if (compact != _resCompact)
        {
            _resCompact = compact;
            LayoutResultCards(compact);
            // Two rows of cards: a smaller verdict and tighter rows keep the credits clear of the footer.
            _resBanner.AddThemeFontSizeOverride("font_size", compact ? 56 : 88);
            _resBand.AddThemeConstantOverride("v_separation", compact ? 8 : 18);
        }

        // One verdict for the band: how everyone did together. Head to head: who won.
        var all = seats.All(s => s.Results.Abandoned);
        var pct = (int)seats.Average(s => s.Results.AccuracyPct);
        _resBanner.Text = _m.ResultsVersus
            ? Riffover.Game.HeadToHead.Verdict(seats.Select(s => (CardName(s.Label), s.Results.Score, s.Results.Abandoned)).ToList())
            : all ? "SHOW'S OVER" : seats.All(s => s.Results.Banner.StartsWith("Full combo", StringComparison.Ordinal)) ? "FULL BAND COMBO!" : pct >= 95 ? "LEGENDARY!" : pct >= 85 ? "ENCORE!" : pct >= 70 ? "NICE SET" : pct >= 40 ? "KEEP ROCKING" : "KEEP PRACTICING";
        var account = seats.FirstOrDefault(s => ReferenceEquals(s.Results, p1));
        var whose = account != null ? $"{Who(account.Seat)}: " : "";
        if (_resTiming.Text.Length > 0 && !_resTiming.Text.StartsWith("PLAYER ", StringComparison.Ordinal))
        {
            _resTiming.Text = $"{whose}{_resTiming.Text}";
        }

        var t = Math.Clamp((_clock - _resultsAt) / 1.0, 0, 1);
        var eased = 1 - Math.Pow(1 - t, 3);
        for (var i = 0; i < _resCards.Count; i++)
        {
            var card = _resCards[i];
            card.Root.Visible = i < seats.Count;
            if (!card.Root.Visible)
            {
                continue;
            }

            var s = seats[i];
            var r = s.Results;
            card.Tag.Text = s.Label;
            card.Tag.AddThemeColorOverride("font_color", Brand.SeatInk(s.Seat));
            card.Verdict.Text = r.Banner.ToUpperInvariant();
            card.Verdict.AddThemeColorOverride("font_color", r.Abandoned ? new Color("ff4d5e") : Colors.White);
            card.Score.Text = ((int)(r.Score * eased)).ToString("N0");
            card.Stats[0].Text = $"{r.AccuracyPct}%";
            card.Stats[1].Text = $"{r.Hits}/{r.Total}";
            card.Stats[2].Text = r.MaxStreak.ToString();
            card.Stats[3].Text = r.Perfects.ToString();
            var best = s.Saved is Riffover.Game.RunRules.NotSavedLine or Riffover.Game.RunRules.PracticeLine ? "" : r.BestLine.ToUpperInvariant(); // an unranked run has no best
            card.Best.Text = string.Join("  ·  ", new[] { best, best == s.Saved ? "" : s.Saved }.Where(x => x.Length > 0));
            card.Best.AddThemeColorOverride("font_color", r.NewBest ? Brand.AmberHot : Brand.Dim);
            card.Stars.QueueRedraw();
        }
    }
}
