using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>The HUD's in-song screens: learning, analyzing, count-in, playing, results, binding.</summary>
public partial class Hud
{
    // Learning / analyzing
    private Control _learn = null!;
    private Label _learnEyebrow = null!, _learnTitle = null!, _learnArtist = null!, _learnTimes = null!, _learnLeft = null!, _learnHint = null!;
    private Drawn _timeline = null!, _recDot = null!;

    // The whole song as a strip: each bucket holds the loudest level heard in that slice.
    private readonly float[] _buckets = new float[120];
    private string _bucketsFor = "";
    private Control _analyze = null!;
    private Label _analyzeTitle = null!;
    private Drawn _spinner = null!;

    /// <summary>Surge's electric blue.</summary>
    private static readonly Color SurgeBlue = new("5cc8ff");

    // Intro
    private Control _intro = null!;
    private Label _introTitle = null!, _introArtist = null!, _introEyebrow = null!, _count = null!, _countSub = null!, _introCredit = null!, _resCredit = null!;
    private int _lastCount;
    private double _countAt;

    // Playing
    private Control _play = null!;

    /// <summary>Score, multiplier, streak and accuracy: on screen while playing, paused and counting in.</summary>
    private Control _scoreHud = null!;
    private Label _playTitle = null!, _playArtist = null!, _score = null!, _streak = null!, _accuracy = null!, _songTime = null!;
    private Drawn _progress = null!, _multiplier = null!;
    private Label _judge = null!, _judgeSub = null!, _banner = null!;
    private int _judgeSerial = -1, _bannerSerial = -1;
    private double _judgeAt = -10, _bannerAt = -10;

    // Results
    private Control _results = null!;
    private Label _resTitle = null!, _resBanner = null!, _resScore = null!, _resBest = null!, _resTiming = null!;
    private Drawn _stars = null!;
    private readonly List<Label> _statValues = new();
    private PanelContainer _resBestPill = null!;
    private MenuView _resMenu = null!;

    // Binding
    private Control _bind = null!;
    private Label _bindPrompt = null!;

    // --- Learning ------------------------------------------------------------------

    private void BuildLearn(Control root)
    {
        _learn = Group(root);
        var card = Card(720, 0.88f);
        var col = Col(8);
        var eyebrow = Row(8);
        _recDot = Paint(new Vector2(12, 12), d =>
        {
            var on = _m.Screen == Screen.Learning && (int)(_clock * 2) % 2 == 0;
            d.DrawCircle(d.Size / 2, 6, on ? new Color("ff3b4e") : new Color(1, 1, 1, 0.25f));
        });
        _recDot.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        eyebrow.AddChild(_recDot);
        _learnEyebrow = Brand.Eyebrow("Listening");
        eyebrow.AddChild(_learnEyebrow);
        col.AddChild(eyebrow);
        _learnTitle = Ellipsis(Brand.Text("", Brand.Display, 56), 670);
        col.AddChild(_learnTitle);
        _learnArtist = Brand.Text("", Brand.Sans, 20, Brand.Dim);
        col.AddChild(_learnArtist);
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });

        // The full song, left to right: heard audio fills in behind a moving playhead.
        _timeline = Paint(new Vector2(670, 84), d =>
        {
            var n = _buckets.Length;
            var w = d.Size.X / n;
            var mid = d.Size.Y / 2;
            var p = _m.LearnDuration > 0 ? (float)Math.Clamp(_m.LearnThrough / _m.LearnDuration, 0, 1) : 0f;
            var head = p * d.Size.X;
            for (var i = 0; i < n; i++)
            {
                var x = i * w;
                var lane = Stage.StageScene.LaneColors[i * 5 / n];
                if (x + w <= head)
                {
                    var v = Math.Clamp(_buckets[i], 0, 1);
                    var h = Math.Max(4, v * (d.Size.Y - 8));
                    d.DrawRect(new Rect2(x + 1, mid - h / 2, w - 2, h), new Color(lane, 0.45f + 0.55f * v));
                }
                else
                {
                    d.DrawRect(new Rect2(x + 1, mid - 2, w - 2, 4), new Color(1, 1, 1, 0.1f));
                }
            }

            if (_m.Screen == Screen.Learning)
            {
                var glow = 0.6f + 0.4f * MathF.Sin((float)_clock * 8f);
                d.DrawRect(new Rect2(head - 4, 0, 8, d.Size.Y), new Color(Brand.Amber, 0.12f * glow));
                d.DrawRect(new Rect2(head - 1, 0, 2, d.Size.Y), Brand.AmberHot);
            }
        });
        col.AddChild(_timeline);
        var times = Row(10);
        _learnTimes = Brand.Text("", Brand.Mono, 15, Colors.White);
        _learnTimes.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        times.AddChild(_learnTimes);
        _learnLeft = Brand.Text("", Brand.MonoTracked, 12, Brand.Faint, HorizontalAlignment.Right);
        _learnLeft.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        times.AddChild(_learnLeft);
        col.AddChild(times);
        _learnHint = Wrap(Brand.Text("", Brand.Sans, 14, Brand.Faint), 670);
        col.AddChild(_learnHint);
        card.AddChild(col);
        Place(_learn, card, Control.LayoutPreset.Center, new Vector2(0, 20), center: true);
    }

    private void ApplyLearn()
    {
        var m = _m;
        var cueing = m.Screen == Screen.Cueing;
        if (cueing || _bucketsFor != m.Title)
        {
            Array.Clear(_buckets);
            _bucketsFor = m.Title;
        }

        _learnEyebrow.Text = cueing ? "GETTING READY" : $"LEARNING  ·  LISTENING TO {m.ListeningSource.ToUpperInvariant()}";
        _learnTitle.Text = m.Title;
        _learnArtist.Text = m.Artist;
        _learnTimes.Text = cueing ? "Rewinding to the top…" : $"{Time(m.LearnThrough)} / {Time(m.LearnDuration)}";
        _learnLeft.Text = cueing || m.LearnDuration <= 0 ? "" : $"{Time(Math.Max(0, m.LearnDuration - m.LearnThrough))} TO GO";
        _learnHint.Text = $"Let it play to the end. Riffover pauses {(m.AppName.Length > 0 ? m.AppName : "your music app")} when it's done, then writes the chart. Esc cancels.";
    }

    private void ProcessLearn()
    {
        if (_m.Screen == Screen.Learning && _m.LearnDuration > 0)
        {
            var i = (int)(_m.LearnThrough / _m.LearnDuration * _buckets.Length);
            if (i >= 0 && i < _buckets.Length)
            {
                _buckets[i] = MathF.Max(_buckets[i], MathF.Pow(Math.Clamp(_m.Level, 0, 1), 0.6f));
            }
        }

        _timeline.QueueRedraw();
        _recDot.QueueRedraw();
    }

    private void BuildAnalyze(Control root)
    {
        _analyze = Group(root);
        var card = Card(620, 0.86f);
        var col = Col(10);
        col.AddChild(Brand.Eyebrow("Writing the chart"));
        _analyzeTitle = Ellipsis(Brand.Text("", Brand.Display, 50), 570);
        col.AddChild(_analyzeTitle);
        _spinner = Paint(new Vector2(570, 40), d =>
        {
            for (var i = 0; i < 5; i++)
            {
                var c = Stage.StageScene.LaneColors[i];
                var bounce = MathF.Max(0, MathF.Sin((float)_clock * 6f - i * 0.6f));
                var center = new Vector2(d.Size.X / 2 + (i - 2) * 46, d.Size.Y - 10 - bounce * 18);
                d.DrawCircle(center, 11, new Color(c, 0.25f));
                d.DrawCircle(center, 8, c);
            }
        });
        col.AddChild(_spinner);
        col.AddChild(Brand.Text("Finding the beat, the hits and the riffs, for all four difficulties. A few seconds.", Brand.Sans, 15, Brand.Dim));
        card.AddChild(col);
        Place(_analyze, card, Control.LayoutPreset.Center, new Vector2(0, 20), center: true);
    }

    // --- Intro ---------------------------------------------------------------------

    private void BuildIntro(Control root)
    {
        _intro = Group(root);
        var head = Col(2);
        head.Alignment = BoxContainer.AlignmentMode.Center;
        _introEyebrow = Brand.Eyebrow("Now playing", null, 14);
        _introEyebrow.HorizontalAlignment = HorizontalAlignment.Center;
        head.AddChild(_introEyebrow);
        _introTitle = Brand.Text("", Brand.Display, 64, Colors.White, HorizontalAlignment.Center);
        Brand.Shadow(_introTitle, 12);
        head.AddChild(_introTitle);
        _introArtist = Brand.Text("", Brand.SansBold, 22, Brand.Dim, HorizontalAlignment.Center);
        Brand.Shadow(_introArtist, 6);
        head.AddChild(_introArtist);
        // A downloaded song's credit line: its license asks for it wherever the song plays.
        _introCredit = Wrap(Brand.Text("", Brand.Sans, 14, Brand.Dim, HorizontalAlignment.Center), 900);
        Brand.Shadow(_introCredit, 4);
        head.AddChild(_introCredit);
        Place(_intro, head, Control.LayoutPreset.CenterTop, new Vector2(0, 40), center: true);

        // Beside the highway, not over it: the first notes are already scrolling in.
        _count = Brand.Text("", Brand.Display, 150, Colors.White, HorizontalAlignment.Center);
        Brand.Shadow(_count, 18);
        Place(_intro, _count, Control.LayoutPreset.Center, new Vector2(-440, 20), center: true);
        _countSub = Brand.Text("GET READY", Brand.Tracked, 16, Brand.AmberHot, HorizontalAlignment.Center);
        Brand.Shadow(_countSub, 6);
        Place(_intro, _countSub, Control.LayoutPreset.Center, new Vector2(-440, 120), center: true);
    }

    private void ApplyScoreHud()
    {
        var m = _m;
        _score.Text = m.Score.ToString("N0").PadLeft(7, '0');
        _streak.Text = m.Streak.ToString();
        _accuracy.Text = m.AccuracyPct > 0 ? $"{m.AccuracyPct}% ACCURACY" : "";
        _multiplier.QueueRedraw();
    }

    private void ApplyIntro()
    {
        ApplyScoreHud();
        var m = _m;
        _introEyebrow.Text = m.Resuming ? "BACK IN" : "NOW PLAYING";
        _introTitle.Text = m.Title;
        _introArtist.Text = m.Artist;
        _introCredit.Text = m.Credit;
        _introCredit.Visible = m.Credit.Length > 0;
        if (m.CountIn != _lastCount)
        {
            _lastCount = m.CountIn;
            _countAt = _clock;
        }

        _count.Text = m.CountIn > 0 ? m.CountIn.ToString() : "";
        _countSub.Text = m.CountIn > 0 ? "" : m.Resuming || m.LocalPlayer ? "GET READY" : m.AppName.Length > 0 ? $"CUEING {m.AppName.ToUpperInvariant()}…" : "CUEING YOUR MUSIC APP…";
    }

    private void ProcessIntro()
    {
        if (_count.Text.Length == 0)
        {
            return;
        }

        var t = (float)Math.Clamp((_clock - _countAt) / 0.28, 0, 1);
        var scale = 1.5f - 0.5f * (1 - MathF.Pow(1 - t, 3));
        _count.PivotOffset = _count.Size / 2;
        _count.Scale = new Vector2(scale, scale);
        _count.Modulate = new Color(1, 1, 1, 0.4f + 0.6f * t);
    }

    // --- Playing -------------------------------------------------------------------

    private void BuildPlay(Control root)
    {
        _play = Group(root);
        _progress = Paint(new Vector2(0, 4), d =>
        {
            d.DrawRect(new Rect2(Vector2.Zero, d.Size), new Color(1, 1, 1, 0.08f));
            d.DrawRect(new Rect2(0, 0, (float)(d.Size.X * Math.Clamp(_m.SongProgress, 0, 1)), d.Size.Y), Brand.Amber);
        });
        _progress.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _progress.OffsetBottom = 4;
        _play.AddChild(_progress);

        var song = Col(0);
        _playTitle = Brand.Text("", Brand.Display, 30);
        Brand.Shadow(_playTitle, 8);
        _playArtist = Brand.Text("", Brand.SansBold, 15, Brand.Dim);
        Brand.Shadow(_playArtist, 6);
        _songTime = Brand.Text("", Brand.MonoTracked, 12, Brand.Faint);
        Brand.Shadow(_songTime, 6);
        song.AddChild(_playTitle);
        song.AddChild(_playArtist);
        song.AddChild(_songTime);
        Place(_play, song, Control.LayoutPreset.TopLeft, new Vector2(28, 22));

        // Score / multiplier / streak: the website's stage HUD (web/components/stage/Stage.tsx).
        var hud = Col(8);
        hud.Alignment = BoxContainer.AlignmentMode.End;
        var scoreBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        scoreBox.AddThemeStyleboxOverride("panel", Brand.HudBox());
        var scoreRow = Row(14);
        var scoreLabel = Brand.Text("SCORE", Brand.MonoTracked, 12, new Color(1, 1, 1, 0.5f));
        scoreLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        scoreRow.AddChild(scoreLabel);
        _score = Brand.Text("0000000", Brand.MonoTracked, 24, Brand.Amber, HorizontalAlignment.Right);
        scoreRow.AddChild(_score);
        scoreBox.AddChild(scoreRow);
        hud.AddChild(scoreBox);

        var multRow = Row(10);
        multRow.Alignment = BoxContainer.AlignmentMode.End;
        _multiplier = Paint(new Vector2(64, 64), d =>
        {
            var c = d.Size / 2;
            var mult = Math.Clamp(_m.Multiplier, 1, 8);
            var surge = _m.SurgeActive;
            var ink = surge ? SurgeBlue : Brand.Amber;
            for (var i = 6; i >= 1; i--)
            {
                d.DrawCircle(c, 28 + i * 2.2f, new Color(ink, surge ? 0.07f : 0.035f));
            }

            d.DrawCircle(c, 28, new Color(0, 0, 0, 0.6f));
            var full = surge || mult >= 4;
            d.DrawArc(c, 27, 0, MathF.Tau, 64, new Color(ink, full ? 1f : 0.35f), 2.5f, true);
            if (!full)
            {
                var fill = _m.Streak % 10 / 10f;
                d.DrawArc(c, 27, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * fill, 64, ink, 2.5f, true);
            }

            // Surge meter: an outer ring, white-hot once there's enough to use.
            if (_m.SurgeMeter > 0)
            {
                var ready = _m.SurgeMeter >= 0.5f || surge;
                d.DrawArc(c, 31.5f, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * _m.SurgeMeter, 64,
                    ready ? new Color(0.88f, 0.97f, 1f) : SurgeBlue, 2.5f, true);
            }

            var font = Brand.Display;
            var text = $"{mult}×";
            var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, 28);
            d.DrawString(font, new Vector2(c.X - size.X / 2, c.Y + 11), text, HorizontalAlignment.Left, -1, 28, ink);
        });
        multRow.AddChild(_multiplier);
        var streakBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        streakBox.AddThemeStyleboxOverride("panel", Brand.HudBox());
        var streakCol = Col(0);
        streakCol.AddChild(Brand.Text("STREAK", Brand.MonoTracked, 11, new Color(1, 1, 1, 0.5f)));
        _streak = Brand.Text("0", Brand.Mono, 24);
        _streak.CustomMinimumSize = new Vector2(64, 0);
        streakCol.AddChild(_streak);
        streakBox.AddChild(streakCol);
        multRow.AddChild(streakBox);
        hud.AddChild(multRow);
        _accuracy = Brand.Text("", Brand.MonoTracked, 12, new Color(1, 1, 1, 0.5f), HorizontalAlignment.Right);
        Brand.Shadow(_accuracy, 6);
        hud.AddChild(_accuracy);
        _scoreHud = Group(root);
        Place(_scoreHud, hud, Control.LayoutPreset.TopRight, new Vector2(-32, 26), growLeft: true);

        // Hit feedback above the frets, and streak banners higher up.
        _judge = Brand.Text("", Brand.Display, 40, Colors.White, HorizontalAlignment.Center);
        Brand.Shadow(_judge, 10);
        Place(_play, _judge, Control.LayoutPreset.Center, new Vector2(0, 40), center: true);
        _judgeSub = Brand.Text("", Brand.MonoTracked, 12, Brand.Dim, HorizontalAlignment.Center);
        Brand.Shadow(_judgeSub, 6);
        Place(_play, _judgeSub, Control.LayoutPreset.Center, new Vector2(0, 76), center: true);
        _banner = Brand.Text("", Brand.Display, 54, Brand.AmberHot, HorizontalAlignment.Center);
        Brand.Shadow(_banner, 12);
        Place(_play, _banner, Control.LayoutPreset.Center, new Vector2(0, -150), center: true);
    }

    private void ApplyPlay()
    {
        var m = _m;
        _playTitle.Text = m.Title;
        _playArtist.Text = m.Artist;
        _songTime.Text = m.SongDuration > 0 ? $"{Time(m.SongTime)} / {Time(m.SongDuration)}" : "";
        ApplyScoreHud();
        _progress.QueueRedraw();

        if (m.JudgeSerial != _judgeSerial)
        {
            _judgeSerial = m.JudgeSerial;
            _judgeAt = _clock;
            _judge.Text = m.JudgeText;
            _judgeSub.Text = m.JudgeSub;
            _judge.AddThemeColorOverride("font_color", m.JudgeColor);
        }

        if (m.BannerSerial != _bannerSerial)
        {
            _bannerSerial = m.BannerSerial;
            _bannerAt = _clock;
            _banner.Text = m.BannerText;
        }
    }

    private void ProcessPlay()
    {
        _progress.QueueRedraw();
        _multiplier.QueueRedraw();

        // Judgement: pops in, rises a little, fades over half a second.
        var jt = (float)(_clock - _judgeAt);
        var ja = Math.Clamp(1f - (jt - 0.25f) / 0.3f, 0f, 1f);
        var pop = 1.25f - 0.25f * Math.Clamp(jt / 0.08f, 0f, 1f);
        _judge.PivotOffset = _judge.Size / 2;
        _judge.Scale = new Vector2(pop, pop);
        _judge.Modulate = new Color(1, 1, 1, ja);
        _judgeSub.Modulate = new Color(1, 1, 1, ja);
        _judge.Position = new Vector2(_judge.Position.X, _judge.GetParentAreaSize().Y / 2 + 40 - _judge.Size.Y / 2 - jt * 24f);

        var bt = (float)(_clock - _bannerAt);
        var ba = Math.Clamp(Math.Min(bt / 0.12f, 1f - (bt - 1.4f) / 0.4f), 0f, 1f);
        var bs = 0.85f + 0.15f * Math.Clamp(bt / 0.15f, 0f, 1f);
        _banner.PivotOffset = _banner.Size / 2;
        _banner.Scale = new Vector2(bs, bs);
        _banner.Modulate = new Color(1, 1, 1, ba);
    }

    // --- Results -------------------------------------------------------------------

    private void BuildResults(Control root)
    {
        _results = Group(root);
        var card = Card(760, 0.9f, new Color(Brand.Amber, 0.35f));
        var col = Col(6);
        col.Alignment = BoxContainer.AlignmentMode.Center;
        _resTitle = Brand.Text("", Brand.Tracked, 13, Brand.Dim, HorizontalAlignment.Center);
        col.AddChild(_resTitle);
        _resBanner = Brand.Text("", Brand.Display, 64, Brand.AmberHot, HorizontalAlignment.Center);
        Brand.Shadow(_resBanner, 10);
        col.AddChild(_resBanner);
        _stars = Paint(new Vector2(700, 40), d =>
        {
            var stars = _m.Results?.Stars ?? 0;
            for (var i = 0; i < 5; i++)
            {
                // Stars land one after another.
                var t = (float)Math.Clamp((_clock - _resultsAt - 0.15 - i * 0.12) / 0.18, 0, 1);
                var c = new Vector2(d.Size.X / 2 + (i - 2) * 50, d.Size.Y / 2);
                DrawStar(d, c, 18, new Color(1, 1, 1, 0.12f));
                if (i < stars && t > 0)
                {
                    DrawStar(d, c, 18 * (1.4f - 0.4f * t), new Color(Brand.Amber, t));
                }
            }
        });
        col.AddChild(_stars);
        _resScore = Brand.Text("", Brand.Display, 52, Colors.White, HorizontalAlignment.Center);
        col.AddChild(_resScore);

        var stats = Row(12);
        stats.Alignment = BoxContainer.AlignmentMode.Center;
        foreach (var label in new[] { "ACCURACY", "NOTES", "BEST STREAK", "PERFECT" })
        {
            var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(160, 0) };
            var st = Brand.PanelStyle(0.5f, new Color(1, 1, 1, 0.07f), 10);
            st.ShadowSize = 0;
            st.ContentMarginTop = 10;
            st.ContentMarginBottom = 10;
            box.AddThemeStyleboxOverride("panel", st);
            var bc = Col(0);
            var v = Brand.Text("", Brand.Display, 30, Colors.White, HorizontalAlignment.Center);
            var l = Brand.Eyebrow(label, Brand.Dim, 11);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            bc.AddChild(v);
            bc.AddChild(l);
            box.AddChild(bc);
            stats.AddChild(box);
            _statValues.Add(v);
        }

        col.AddChild(stats);
        var pills = Row(8);
        pills.Alignment = BoxContainer.AlignmentMode.Center;
        _resBestPill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _resBest = Brand.Text("", Brand.Tracked, 12);
        _resBestPill.AddChild(_resBest);
        pills.AddChild(_resBestPill);
        col.AddChild(pills);
        _resTiming = Brand.Text("", Brand.MonoTracked, 12, Brand.Faint, HorizontalAlignment.Center);
        col.AddChild(_resTiming);
        _resCredit = Wrap(Brand.Text("", Brand.Sans, 12, Brand.Faint, HorizontalAlignment.Center), 680);
        col.AddChild(_resCredit);
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2) });
        _resMenu = new MenuView(MenuView.Look.Compact, 420) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        WireMenu(_resMenu);
        col.AddChild(_resMenu);
        card.AddChild(col);
        Place(_results, card, Control.LayoutPreset.Center, new Vector2(0, -10), center: true);
    }

    private double _resultsAt;
    private ResultsInfo? _shownResults;

    private static void DrawStar(Drawn d, Vector2 c, float r, Color color)
    {
        var pts = new Vector2[10];
        for (var i = 0; i < 10; i++)
        {
            var a = -MathF.PI / 2 + i * MathF.PI / 5;
            var rr = i % 2 == 0 ? r : r * 0.45f;
            pts[i] = c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * rr;
        }

        d.DrawColoredPolygon(pts, color);
    }

    private void ApplyResults()
    {
        var r = _m.Results;
        if (r == null)
        {
            return;
        }

        if (!ReferenceEquals(r, _shownResults))
        {
            _shownResults = r;
            _resultsAt = _clock;
        }

        _resTitle.Text = $"{r.Title}  ·  {r.Artist}".ToUpperInvariant();
        _resBanner.Text = r.Banner.ToUpperInvariant();

        // Count the score up over a second.
        var t = Math.Clamp((_clock - _resultsAt) / 1.0, 0, 1);
        var eased = 1 - Math.Pow(1 - t, 3);
        _resScore.Text = ((int)(r.Score * eased)).ToString("N0");
        _statValues[0].Text = $"{r.AccuracyPct}%";
        _statValues[1].Text = $"{r.Hits}/{r.Total}";
        _statValues[2].Text = r.MaxStreak.ToString();
        _statValues[3].Text = r.Perfects.ToString();
        _resBestPill.Visible = r.BestLine.Length > 0;
        _resBest.Text = r.BestLine.ToUpperInvariant();
        _resBestPill.AddThemeStyleboxOverride("panel", r.NewBest ? Brand.Pill(Brand.Amber) : Brand.Pill(new Color(1, 1, 1, 0.06f), new Color(1, 1, 1, 0.2f)));
        _resBest.AddThemeColorOverride("font_color", r.NewBest ? Colors.Black : Brand.Dim);
        _resTiming.Text = r.TimingLine;
        _resTiming.Visible = r.TimingLine.Length > 0;
        _resCredit.Text = _m.Credit;
        _resCredit.Visible = _m.Credit.Length > 0;
        _resMenu.Apply(_m.Menu, _m.MenuIndex);
    }

    // --- Binding -------------------------------------------------------------------

    private void BuildBind(Control root)
    {
        _bind = Group(root);
        var card = Card(640, 0.9f);
        var col = Col(10);
        col.AddChild(Brand.Eyebrow("Bind your guitar"));
        _bindPrompt = Wrap(Brand.Text("", Brand.Display, 46), 590);
        col.AddChild(_bindPrompt);
        col.AddChild(Brand.Text("Esc cancels.", Brand.Sans, 14, Brand.Faint));
        card.AddChild(col);
        Place(_bind, card, Control.LayoutPreset.Center, Vector2.Zero, center: true);
    }
}
