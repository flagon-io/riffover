using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>
/// Two players: player 2's panel on part select (and the join hint before anyone has), their score
/// and streak in the top-right corner with player 1's moving to the top-left, their judgements and
/// banners beside the right-hand highway, their multiplier beside its rail, and both players side by
/// side on the results screen. Player 2's color is the brand's hot pink; player 1 keeps amber.
/// </summary>
public partial class Hud
{
    private const float P2PanelWidth = 300;
    private const int P2MaxRows = 6;
    private const float P2RowHeight = 44;
    private static readonly Color P2Ink = Brand.Hot;

    // Part select.
    private Control? _p2Panel;
    private Label _p2Eyebrow = null!, _p2DeviceLabel = null!, _p2Name = null!, _p2Ready = null!, _p2Footer = null!, _joinHint = null!;
    private FocusBand _p2Band = null!;
    private readonly List<Label> _p2Rows = new();

    // Playing.
    private VBoxContainer _songCol = null!, _scoreCol = null!;
    private Label _scoreTag = null!;
    private Control _scoreHud2 = null!;
    private Label _scoreTag2 = null!, _score2 = null!, _streak2 = null!, _accuracy2 = null!;
    private Label _judge2 = null!, _judgeSub2 = null!, _banner2 = null!;
    private Drawn _railMult2 = null!;
    private int _railMultShown2 = 1;
    private double _railMultAt2 = -10;
    private int _judgeSerial2 = -1, _bannerSerial2 = -1;
    private double _judgeAt2 = -10, _bannerAt2 = -10;
    private bool? _twoLayout;

    // Results.
    private readonly List<Control> _resSolo = new();
    private Control _resDuo = null!;
    private readonly List<(Label Tag, Label Verdict, Label Score, Drawn Stars, Label[] Stats, Label Best)> _resCards = new();

    // --- Part select ------------------------------------------------------------

    private void BuildPartTwo()
    {
        var x = Margin + PartStageWidth - P2PanelWidth;
        var panel = _p2Panel = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(x, ContentTop + 6),
            Size = new Vector2(P2PanelWidth, PartHeight),
        };
        var back = Paint(Vector2.Zero, d =>
        {
            var box = new Rect2(Vector2.Zero, d.Size);
            Cut.Fill(d, box, Cut.Xl, new Color(Brand.Ink, 0.55f));
            Cut.Outline(d, box, Cut.Xl, new Color(P2Ink, 0.55f));
            Cut.Chip(d, box, Cut.Xl, P2Ink);
        });
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        panel.AddChild(back);
        _p2Band = new FocusBand { CutSize = Cut.Md, Fill = P2Ink };
        _p2Band.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        panel.AddChild(_p2Band);

        _p2Eyebrow = Brand.Eyebrow("Player 2", P2Ink);
        _p2Eyebrow.Position = new Vector2(24, 20);
        panel.AddChild(_p2Eyebrow);
        _p2DeviceLabel = Brand.Text("", Brand.Tracked, 11, Brand.Faint);
        _p2DeviceLabel.Position = new Vector2(24, 42);
        panel.AddChild(_p2DeviceLabel);
        _p2Name = Ellipsis(Brand.Text("", Brand.Display, 40, P2Ink), P2PanelWidth - 48);
        _p2Name.Position = new Vector2(24, 62);
        panel.AddChild(_p2Name);
        for (var i = 0; i < P2MaxRows; i++)
        {
            var row = Ellipsis(Brand.Text("", Brand.Display, 26), P2PanelWidth - 64);
            panel.AddChild(row);
            _p2Rows.Add(row);
        }

        _p2Ready = Brand.Text("READY", Brand.Display, 40, Brand.Green);
        panel.AddChild(_p2Ready);
        _p2Footer = Lines(Brand.Text("", Brand.Tracked, 11, Brand.Dim), P2PanelWidth - 48, 2);
        _p2Footer.Position = new Vector2(24, PartHeight - 52);
        panel.AddChild(_p2Footer);
        _part.AddChild(panel);

        _joinHint = Brand.Text("", Brand.Tracked, 13, P2Ink, HorizontalAlignment.Right);
        Brand.Shadow(_joinHint, 6);
        Place(_part, _joinHint, Control.LayoutPreset.TopRight, new Vector2(-Margin, ContentTop + 6 + PartHeight + 16), growLeft: true);
    }

    private void ApplyPartTwo()
    {
        if (_p2Panel == null)
        {
            BuildPartTwo();
        }

        var m = _m;
        _joinHint.Text = m.JoinHint;
        _joinHint.Visible = m.JoinHint.Length > 0 && !m.P2Joined;
        _p2Panel!.Visible = m.P2Joined;
        if (!m.P2Joined)
        {
            _p2Band.Show(null);
            return;
        }

        var keyboard = m.P2Device == "KEYBOARD";
        var choosing = m.P2Step == 0;
        _p2Eyebrow.Text = $"PLAYER 2  ·  {(choosing ? "INSTRUMENT" : m.P2Step == 1 ? "DIFFICULTY" : "READY")}";
        _p2DeviceLabel.Text = keyboard ? "ON THE KEYBOARD" : "ON A GUITAR";
        var focused = m.P2Index < m.PartCards.Count ? m.PartCards[m.P2Index] : null;
        _p2Name.Visible = !choosing;
        _p2Name.Text = focused?.Name.ToUpperInvariant() ?? "";

        var top = choosing ? 70f : 118f;
        var count = choosing ? m.PartCards.Count : m.P2Rows.Count;
        var focus = choosing ? m.P2Index : m.P2Difficulty;
        var ink = new Color(0.04f, 0.03f, 0.06f);
        for (var i = 0; i < _p2Rows.Count; i++)
        {
            var row = _p2Rows[i];
            row.Visible = i < count;
            if (!row.Visible)
            {
                continue;
            }

            var playable = !choosing || m.PartCards[i].Playable;
            row.Text = choosing ? m.PartCards[i].Name.ToUpperInvariant() : m.P2Rows[i].Name;
            row.Position = new Vector2(30, top + i * P2RowHeight + 4);
            var on = i == focus;
            row.AddThemeColorOverride("font_color", on && m.P2Step < 2 ? ink : !playable ? Brand.Faint : on ? P2Ink : Colors.White);
        }

        _p2Band.Show(m.P2Step < 2 && focus < count ? new Rect2(12, top + focus * P2RowHeight, P2PanelWidth - 36, P2RowHeight - 4) : null);
        _p2Ready.Visible = m.P2Step == 2;
        _p2Ready.Position = new Vector2(24, top + count * P2RowHeight + 10);
        var pick = keyboard ? "ENTER PICKS" : "GREEN PICKS";
        var back = keyboard ? "ESC" : "RED";
        var waiting = m.P1Ready ? "PLAYER 1 IS READY.  " : "";
        _p2Footer.Text = m.P2Step switch
        {
            0 => $"{waiting}{pick}  ·  {back} LEAVES",
            1 => $"{waiting}{pick}  ·  {back} BACK",
            _ => m.P1Ready ? "STARTING…" : $"WAITING FOR PLAYER 1  ·  {back} BACK",
        };
    }

    // --- Playing ----------------------------------------------------------------

    private void BuildPlayTwo(Control root)
    {
        var hud = Col(8);
        hud.Alignment = BoxContainer.AlignmentMode.End;
        _scoreTag2 = Brand.Text("", Brand.MonoTracked, 12, P2Ink, HorizontalAlignment.Right);
        Brand.Shadow(_scoreTag2, 6);
        _scoreTag2.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        hud.AddChild(_scoreTag2);
        _score2 = Brand.Text("0000000", Brand.MonoTracked, 24, P2Ink, HorizontalAlignment.Right);
        hud.AddChild(HudBox("SCORE", _score2));
        _streak2 = Brand.Text("0", Brand.Mono, 24, Colors.White, HorizontalAlignment.Right);
        _streak2.CustomMinimumSize = new Vector2(64, 0);
        hud.AddChild(HudBox("STREAK", _streak2));
        _accuracy2 = Brand.Text("", Brand.MonoTracked, 12, new Color(1, 1, 1, 0.6f), HorizontalAlignment.Right);
        Brand.Shadow(_accuracy2, 6);
        hud.AddChild(_accuracy2);
        _scoreHud2 = Group(root);
        Place(_scoreHud2, hud, Control.LayoutPreset.TopRight, new Vector2(-32, 26), growLeft: true);
        _railMult2 = Paint(new Vector2(MultW, MultH + 22), d => DrawRailMult(d, _m.P2.Multiplier, _m.P2.Streak, _m.P2.SurgeActive, _railMultAt2));
        _railMult2.Visible = false;
        _scoreHud2.AddChild(_railMult2);

        _judge2 = Brand.Text("", Brand.Display, 30, Colors.White);
        Brand.Shadow(_judge2, 8);
        Place(_play, _judge2, Control.LayoutPreset.TopLeft, Vector2.Zero);
        _judgeSub2 = Brand.Text("", Brand.MonoTracked, 11, Brand.Dim);
        Brand.Shadow(_judgeSub2, 6);
        Place(_play, _judgeSub2, Control.LayoutPreset.TopLeft, Vector2.Zero);
        _banner2 = Brand.Text("", Brand.Display, 44, P2Ink, HorizontalAlignment.Center);
        Brand.Shadow(_banner2, 12);
        Place(_play, _banner2, Control.LayoutPreset.TopLeft, Vector2.Zero);
    }

    private static PanelContainer HudBox(string label, Label value)
    {
        var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        box.AddThemeStyleboxOverride("panel", Brand.HudBox());
        var row = Row(14);
        var l = Brand.Text(label, Brand.MonoTracked, 12, new Color(1, 1, 1, 0.6f));
        l.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(l);
        row.AddChild(value);
        box.AddChild(row);
        return box;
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

    private void ApplyPlayTwo()
    {
        var m = _m;
        var two = m.TwoPlayers;
        _scoreHud2.Visible = two && _scoreHud.Visible;
        if (two != _twoLayout)
        {
            // Two players: the song's name moves to the middle, player 1's numbers to the top-left.
            _twoLayout = two;
            Reanchor(_songCol, two ? Control.LayoutPreset.CenterTop : Control.LayoutPreset.TopLeft, two ? new Vector2(0, 22) : new Vector2(28, 22),
                two ? Control.GrowDirection.Both : Control.GrowDirection.End);
            foreach (var label in new[] { _playTitle, _playArtist, _songTime })
            {
                label.HorizontalAlignment = two ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            }

            Reanchor(_scoreCol, two ? Control.LayoutPreset.TopLeft : Control.LayoutPreset.TopRight, two ? new Vector2(32, 26) : new Vector2(-32, 26),
                two ? Control.GrowDirection.End : Control.GrowDirection.Begin);
            _scoreCol.Alignment = BoxContainer.AlignmentMode.End;
            foreach (var child in _scoreCol.GetChildren())
            {
                if (child is Control c && c != _scoreTag)
                {
                    c.SizeFlagsHorizontal = two ? Control.SizeFlags.ShrinkBegin : Control.SizeFlags.ShrinkEnd;
                }
            }

            _accuracy.HorizontalAlignment = two ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        }

        _scoreTag.Visible = two && !m.Editing && !m.Recording;
        _scoreTag.Text = m.P1Out ? "PLAYER 1  ·  FAILED" : m.P1Label;
        if (!two)
        {
            return;
        }

        var p = m.P2;
        _scoreTag2.Text = p.Out ? "PLAYER 2  ·  FAILED" : m.P2Label;
        _score2.Text = p.Score.ToString("N0").PadLeft(7, '0');
        _streak2.Text = p.Streak.ToString();
        _accuracy2.Text = p.AccuracyPct > 0 ? $"{p.AccuracyPct}% ACCURACY" : "";
        if (p.JudgeSerial != _judgeSerial2)
        {
            _judgeSerial2 = p.JudgeSerial;
            _judgeAt2 = _clock;
            _judge2.Text = p.JudgeText;
            _judgeSub2.Text = p.JudgeSub;
            _judge2.AddThemeColorOverride("font_color", p.JudgeColor);
        }

        if (p.BannerSerial != _bannerSerial2)
        {
            _bannerSerial2 = p.BannerSerial;
            _bannerAt2 = _clock;
            _banner2.Text = p.BannerText;
        }
    }

    /// <summary>
    /// Where a player's judgement goes with two highways: the outside gutter of their highway (left of
    /// player 1's, right of player 2's), a little above the strike line; above the far end if that
    /// gutter's too narrow.
    /// </summary>
    private Vector2 TwoPlayerJudgeSpot(Label judge, Vector2 strike, Vector2 far, bool left, float bannerY)
    {
        var area = _play.GetRect().Size;
        var widest = Math.Max(judge.Size.X * 1.2f, 160);
        var x = left ? strike.X - 32 - widest : strike.X + 32;
        if (x < 24 || x + widest > area.X - 24)
        {
            return new Vector2(far.X - judge.Size.X / 2, bannerY + 30 + judge.Size.Y / 2);
        }

        return new Vector2(x, strike.Y - 80);
    }

    private void ProcessPlayTwo()
    {
        var p = _m.P2;
        var show = _m.TwoPlayers && p.HighwayKnown;
        _judge2.Visible = _judgeSub2.Visible = _banner2.Visible = show;
        if (!show)
        {
            return;
        }

        var bannerY = Math.Max(p.HighwayFar.Y - 18 - _banner2.Size.Y / 2, 64 + _banner2.Size.Y / 2);
        var judgeAt = TwoPlayerJudgeSpot(_judge2, p.StrikeRight, p.HighwayFar, left: false, bannerY);
        var jt = (float)(_clock - _judgeAt2);
        var ja = Math.Clamp(1f - (jt - 0.22f) / 0.25f, 0f, 1f);
        var pop = 1.18f - 0.18f * Math.Clamp(jt / 0.07f, 0f, 1f);
        _judge2.PivotOffset = new Vector2(0, _judge2.Size.Y / 2);
        _judge2.Scale = new Vector2(pop, pop);
        _judge2.Modulate = new Color(1, 1, 1, ja);
        _judgeSub2.Modulate = new Color(1, 1, 1, ja * 0.9f);
        _judge2.Position = judgeAt - new Vector2(0, _judge2.Size.Y / 2 + jt * 14f);
        _judgeSub2.Position = new Vector2(judgeAt.X + 2, _judge2.Position.Y + _judge2.Size.Y - 4);

        var bt = (float)(_clock - _bannerAt2);
        var ba = Math.Clamp(Math.Min(bt / 0.12f, 1f - (bt - 1.4f) / 0.4f), 0f, 1f);
        var bs = (0.85f + 0.15f * Math.Clamp(bt / 0.15f, 0f, 1f)) * 0.72f;
        _banner2.PivotOffset = _banner2.Size / 2;
        _banner2.Scale = new Vector2(bs, bs);
        _banner2.Modulate = new Color(1, 1, 1, ba);
        var area = _play.GetRect().Size;
        _banner2.Position = new Vector2(Math.Max(area.X * 0.75f, p.HighwayFar.X), bannerY + 40) - _banner2.Size / 2;
    }

    /// <summary>Player 2's multiplier: right of their highway's right rail cap (player 1's sits left of theirs).</summary>
    private void ProcessRailsTwo()
    {
        var p = _m.P2;
        _railMult2.Visible = _m.TwoPlayers && p.RailsKnown && !p.Out;
        if (!_railMult2.Visible)
        {
            return;
        }

        if (p.Multiplier != _railMultShown2)
        {
            _railMultAt2 = p.Multiplier > _railMultShown2 ? _clock : -10;
            _railMultShown2 = p.Multiplier;
        }

        _railMult2.Size = _railMult2.CustomMinimumSize;
        _railMult2.Position = new Vector2(p.RailCapRight.X + 30, p.RailCapRight.Y - 4 - MultH / 2).Round();
        _railMult2.QueueRedraw();
    }

    // --- Results ----------------------------------------------------------------

    /// <summary>Two cards side by side, in place of the one big score (from the stars down to the best line).</summary>
    private void BuildResultsTwo(VBoxContainer col, Control first, Control last)
    {
        var from = first.GetIndex();
        var to = last.GetIndex();
        for (var i = from; i <= to; i++)
        {
            _resSolo.Add(col.GetChild<Control>(i));
        }

        var duo = Row(24);
        _resDuo = duo;
        for (var p = 0; p < 2; p++)
        {
            var player = p;
            var card = Col(2);
            card.CustomMinimumSize = new Vector2(308, 0);
            var tag = Ellipsis(Brand.Text("", Brand.Tracked, 12, p == 0 ? Brand.AmberHot : P2Ink), 308);
            card.AddChild(tag);
            var verdict = Ellipsis(Brand.Text("", Brand.Display, 26, Colors.White), 308);
            card.AddChild(verdict);
            var score = Brand.Text("", Brand.Display, 56, Colors.White);
            Brand.Shadow(score, 8);
            card.AddChild(score);
            var stars = Paint(new Vector2(160, 26), d =>
            {
                var n = (player == 0 ? _m.Results : _m.Results2)?.Stars ?? 0;
                for (var i = 0; i < 5; i++)
                {
                    var t = (float)Math.Clamp((_clock - _resultsAt - 0.15 - i * 0.12) / 0.18, 0, 1);
                    var c = new Vector2(12 + i * 30, d.Size.Y / 2);
                    DrawStar(d, c, 11, new Color(1, 1, 1, 0.12f));
                    if (i < n && t > 0)
                    {
                        DrawStar(d, c, 11 * (1.4f - 0.4f * t), new Color(player == 0 ? Brand.Amber : P2Ink, t));
                    }
                }
            });
            card.AddChild(stars);
            card.AddChild(Gap(6));
            card.AddChild(Hairline(308, 0.12f));
            card.AddChild(Gap(6));
            var stats = new Label[4];
            var labels = new[] { "ACCURACY", "NOTES", "BEST STREAK", "PERFECT" };
            for (var r = 0; r < 2; r++)
            {
                var row = Row(0);
                for (var c = 0; c < 2; c++)
                {
                    var cell = Col(0);
                    cell.CustomMinimumSize = new Vector2(154, 0);
                    var v = Brand.Text("", Brand.Display, 26);
                    cell.AddChild(v);
                    cell.AddChild(Brand.Text(labels[r * 2 + c], Brand.Tracked, 10, Brand.Faint));
                    row.AddChild(cell);
                    stats[r * 2 + c] = v;
                }

                card.AddChild(row);
                card.AddChild(Gap(4));
            }

            card.AddChild(Hairline(308, 0.12f));
            card.AddChild(Gap(6));
            var best = Lines(Brand.Text("", Brand.Tracked, 11, Brand.Dim), 308, 2);
            card.AddChild(best);
            duo.AddChild(card);
            _resCards.Add((tag, verdict, score, stars, stats, best));
        }

        col.AddChild(duo);
        col.MoveChild(duo, from);
        duo.Visible = false;
    }

    private void ApplyResultsTwo(ResultsInfo p1)
    {
        var p2 = _m.Results2;
        var two = p2 != null;
        _resDuo.Visible = two;
        var bestRow = _resBest.GetParent<Control>(); // ApplyResults shows it when there's a best line
        foreach (var c in _resSolo)
        {
            if (c != bestRow)
            {
                c.Visible = !two;
            }
        }

        if (!two)
        {
            return;
        }

        bestRow.Visible = false;

        // One verdict for the band: how the two did together.
        var both = p1.Abandoned && p2!.Abandoned;
        var pct = (p1.AccuracyPct + p2!.AccuracyPct) / 2;
        _resBanner.Text = both ? "SHOW'S OVER" : pct >= 95 ? "LEGENDARY!" : pct >= 85 ? "ENCORE!" : pct >= 70 ? "NICE SET" : pct >= 40 ? "KEEP ROCKING" : "KEEP PRACTICING";
        if (_resTiming.Text.Length > 0 && !_resTiming.Text.StartsWith("PLAYER 1", StringComparison.Ordinal))
        {
            _resTiming.Text = $"PLAYER 1: {_resTiming.Text}";
        }

        var t = Math.Clamp((_clock - _resultsAt) / 1.0, 0, 1);
        var eased = 1 - Math.Pow(1 - t, 3);
        for (var i = 0; i < 2; i++)
        {
            var r = i == 0 ? p1 : p2;
            var (tag, verdict, score, stars, stats, best) = _resCards[i];
            tag.Text = i == 0 ? _m.P1Label : _m.P2Label;
            verdict.Text = r.Banner.ToUpperInvariant();
            verdict.AddThemeColorOverride("font_color", r.Abandoned ? new Color("ff4d5e") : Colors.White);
            score.Text = ((int)(r.Score * eased)).ToString("N0");
            stats[0].Text = $"{r.AccuracyPct}%";
            stats[1].Text = $"{r.Hits}/{r.Total}";
            stats[2].Text = r.MaxStreak.ToString();
            stats[3].Text = r.Perfects.ToString();
            var saved = i == 1 ? "SAVED ON THIS PC" : "";
            best.Text = string.Join("  ·  ", new[] { r.BestLine.ToUpperInvariant(), saved }).Trim(' ', '·');
            best.AddThemeColorOverride("font_color", r.NewBest ? Brand.AmberHot : Brand.Dim);
            stars.QueueRedraw();
        }
    }
}
