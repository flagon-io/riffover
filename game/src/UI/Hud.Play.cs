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
    /// <summary>Where the intro's title starts with three or four players: under their score cards (from the top, past its usual 40).</summary>
    private const float BandIntroTop = 170;

    private Control _introPad = null!;
    private Label _introTitle = null!, _introArtist = null!, _introEyebrow = null!, _count = null!, _countSub = null!, _introCredit = null!, _resCredit = null!;
    private int _lastCount;
    private double _countAt;

    // Playing
    private Control _play = null!;

    /// <summary>Score, streak and accuracy, and the multiplier beside the highway: on screen while playing, paused and counting in.</summary>
    private Control _scoreHud = null!;
    private Label _scoreLabel = null!, _streakLabel = null!;
    private Control _p1StreakBox = null!;
    private Label _playTitle = null!, _playArtist = null!, _playMods = null!, _score = null!, _streak = null!, _accuracy = null!, _ghost = null!, _songTime = null!;
    private Drawn _progress = null!;
    private Label _judge = null!, _judgeSub = null!, _banner = null!;
    private int _judgeSerial = -1, _bannerSerial = -1;
    private double _judgeAt = -10, _bannerAt = -10;

    // Results
    private Control _results = null!;
    private Label _resTitle = null!, _resBanner = null!, _resScore = null!, _resBest = null!, _resTiming = null!, _resAccount = null!;
    private Drawn _stars = null!;
    private Drawn _resSections = null!;
    private Label _resWeakest = null!;
    private readonly List<Label> _statValues = new();
    private Drawn _resBestDot = null!;
    private MenuView _resMenu = null!;

    // Binding
    private Control _bind = null!;
    private Label _bindPrompt = null!, _bindEyebrow = null!, _bindHint = null!;

    // --- Learning ------------------------------------------------------------------

    private void BuildLearn(Control root)
    {
        _learn = Group(root);
        var card = Card(760);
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
        _learnTimes = Brand.Text("", Brand.Mono, 17, Colors.White);
        _learnTimes.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        times.AddChild(_learnTimes);
        _learnLeft = Brand.Text("", Brand.MonoTracked, 14, Brand.Faint, HorizontalAlignment.Right);
        _learnLeft.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        times.AddChild(_learnLeft);
        col.AddChild(times);
        _learnHint = Wrap(Brand.Text("", Brand.Sans, 16, Brand.Faint), 670);
        col.AddChild(_learnHint);
        card.AddChild(col);
        Place(_learn, card, Control.LayoutPreset.Center, new Vector2(0, -10), center: true);
        Strip(_learn, card);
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

        _learnEyebrow.Text = cueing ? "GETTING READY"
            : m.ListeningSource.Length == 0 ? "LEARNING"
            : $"LEARNING  ·  LISTENING TO {m.ListeningSource.ToUpperInvariant()}";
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
        var card = Card(660);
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
        col.AddChild(Brand.Text("Finding the beat, the hits and the riffs, for all four difficulties. A few seconds.", Brand.Sans, 17, Brand.Dim));
        card.AddChild(col);
        Place(_analyze, card, Control.LayoutPreset.Center, new Vector2(0, -10), center: true);
        Strip(_analyze, card);
    }

    // --- Intro ---------------------------------------------------------------------

    private void BuildIntro(Control root)
    {
        _intro = Group(root);
        var head = Col(2);
        head.Alignment = BoxContainer.AlignmentMode.Center;
        // With three or four players their score cards fill the top: the title goes under them (ApplyIntro).
        _introPad = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddChild(_introPad);
        _introEyebrow = Brand.Eyebrow("Now playing", null, 16);
        _introEyebrow.HorizontalAlignment = HorizontalAlignment.Center;
        head.AddChild(_introEyebrow);
        _introTitle = Brand.Text("", Brand.Display, 64, Colors.White, HorizontalAlignment.Center);
        Brand.Shadow(_introTitle, 12);
        head.AddChild(_introTitle);
        _introArtist = Brand.Text("", Brand.SansBold, 22, Brand.Dim, HorizontalAlignment.Center);
        Brand.Shadow(_introArtist, 6);
        head.AddChild(_introArtist);
        // A downloaded song's credit line: its license asks for it wherever the song plays.
        _introCredit = Wrap(Brand.Text("", Brand.Sans, 16, Brand.Dim, HorizontalAlignment.Center), 900);
        Brand.Shadow(_introCredit, 8);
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
        if (m.Editing)
        {
            _scoreLabel.Text = "SNAP";
            _scoreLabel.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.6f));
            _score.Text = m.EditSnap;
            _streakLabel.Text = "BAR";
            _streak.Text = m.EditBar;
            _accuracy.Text = m.EditInfo;
            return;
        }

        if (m.Recording)
        {
            // RECORD: nothing is scored. The red dot blinks with the beat of the clock; the count is what's been written down.
            var on = (_clock % 1.0) < 0.6;
            _scoreLabel.Text = on ? "●  REC" : "    REC";
            _scoreLabel.AddThemeColorOverride("font_color", new Color("ff4d5e"));
            _score.Text = $"{m.RecordNotes} NOTE{(m.RecordNotes == 1 ? "" : "S")}";
            _streakLabel.Text = "TAKE";
            _streak.Text = m.RecordTake.ToString();
            _accuracy.Text = "ESC  STOP OR START OVER";
            return;
        }

        _scoreLabel.Text = "SCORE";
        _scoreLabel.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.6f));
        _streakLabel.Text = "STREAK";
        _score.Text = m.Score.ToString("N0").PadLeft(7, '0');
        _streak.Text = m.Streak.ToString();
        _accuracy.Text = m.AccuracyPct > 0 ? $"{m.AccuracyPct}% ACCURACY" : "";
    }

    private void ApplyIntro()
    {
        ApplyScoreHud();
        ApplyPlaySeats();
        var m = _m;
        _introEyebrow.Text = m.Resuming ? "BACK IN" : "NOW PLAYING";
        var band = m.Seats.Count >= 3;
        _introPad.CustomMinimumSize = new Vector2(0, band ? BandIntroTop : 0);
        _introEyebrow.Visible = !band;
        _introTitle.AddThemeFontSizeOverride("font_size", band ? 44 : 64);
        _introArtist.AddThemeFontSizeOverride("font_size", band ? 18 : 22);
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
        ProcessRails();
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

        var song = _songCol = Col(0);
        _playTitle = Brand.Text("", Brand.Display, 30);
        Brand.Shadow(_playTitle, 8);
        _playArtist = Brand.Text("", Brand.SansBold, 17, Brand.Dim);
        Brand.Shadow(_playArtist, 6);
        _songTime = Brand.Text("", Brand.MonoTracked, 14, Brand.Dim);
        Brand.Shadow(_songTime, 6);
        song.AddChild(_playTitle);
        song.AddChild(_playArtist);
        song.AddChild(_songTime);
        _playMods = Brand.Text("", Brand.MonoTracked, 14, Brand.Amber);
        Brand.Shadow(_playMods, 6);
        song.AddChild(_playMods);
        Place(_play, song, Control.LayoutPreset.TopLeft, new Vector2(28, 22));

        // Score and streak: the website's stage HUD (web/components/stage/Stage.tsx). The multiplier,
        // the crowd and Surge are beside the notes instead: on the highway's rails (Hud.Rails.cs).
        var hud = _scoreCol = Col(8);
        hud.Alignment = BoxContainer.AlignmentMode.End;
        _scoreWhere = Brand.Text("", Brand.MonoTracked, 13, Brand.Dim);
        Brand.Shadow(_scoreWhere, 6);
        _scoreWhere.Visible = false; // THIS PC, in a room
        hud.AddChild(_scoreWhere);
        _scoreTag = Brand.Text("", Brand.MonoTracked, 13, Brand.AmberHot);
        Brand.Shadow(_scoreTag, 6);
        _scoreTag.Visible = false; // "PLAYER 1 · GUITAR EXPERT", with two players
        hud.AddChild(_scoreTag);
        var scoreBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        scoreBox.AddThemeStyleboxOverride("panel", Brand.HudBox());
        var scoreRow = Row(14);
        var scoreLabel = _scoreLabel = Brand.Text("SCORE", Brand.MonoTracked, 14, Brand.Dim);
        scoreLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        scoreRow.AddChild(scoreLabel);
        _score = Brand.Text("0000000", Brand.MonoTracked, 24, Brand.Amber, HorizontalAlignment.Right);
        scoreRow.AddChild(_score);
        scoreBox.AddChild(scoreRow);
        hud.AddChild(scoreBox);

        var streakBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        var streakStyle = Brand.HudBox();
        streakBox.AddThemeStyleboxOverride("panel", streakStyle);
        var streakRow = Row(14);
        var streakLabel = _streakLabel = Brand.Text("STREAK", Brand.MonoTracked, 14, Brand.Dim);
        streakLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        streakRow.AddChild(streakLabel);
        _streak = Brand.Text("0", Brand.Mono, 24, Colors.White, HorizontalAlignment.Right);
        _streak.CustomMinimumSize = new Vector2(64, 0);
        streakRow.AddChild(_streak);
        streakBox.AddChild(streakRow);
        hud.AddChild(streakBox);
        _p1Pop = MakeStreakPop(streakBox, streakStyle, _streak); // pops on a streak milestone (no banner for it)
        _p1StreakBox = streakBox;
        _accuracy = Brand.Text("", Brand.MonoTracked, 14, Brand.Dim, HorizontalAlignment.Right);
        Brand.Shadow(_accuracy, 6);
        hud.AddChild(_accuracy);
        _ghost = Brand.Text("", Brand.MonoTracked, 16, Colors.White, HorizontalAlignment.Right);
        Brand.Shadow(_ghost, 6);
        _accuracy.AddChild(_ghost); // hangs under the accuracy, so the column doesn't move as it comes and goes
        _scoreHud = Group(root);
        Place(_scoreHud, hud, Control.LayoutPreset.TopRight, new Vector2(-32, 26), growLeft: true);
        BuildRailHud();

        // Hit feedback sits in the gutter beside the highway, just above the strike line, and event
        // banners (Surge, solos, the ending) above the far end of the highway: neither ever covers a
        // note on its way down. ProcessPlay places them from where the stage says the highway is; a
        // banner keeps the spot it appeared at, so it doesn't sway with the camera.
        _judge = Brand.Text("", Brand.Display, 30, Colors.White);
        Brand.Shadow(_judge, 8);
        Place(_play, _judge, Control.LayoutPreset.TopLeft, Vector2.Zero);
        _judgeSub = Brand.Text("", Brand.MonoTracked, 13, Brand.Dim);
        Brand.Shadow(_judgeSub, 6);
        Place(_play, _judgeSub, Control.LayoutPreset.TopLeft, Vector2.Zero);
        _banner = Brand.Text("", Brand.Display, 44, Brand.AmberHot, HorizontalAlignment.Center);
        Brand.Shadow(_banner, 12);
        Place(_play, _banner, Control.LayoutPreset.TopLeft, Vector2.Zero);
        // LEARN TO PLAY's coaching, top middle, over the far end of the highway.
        _coachBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _coachStyle = Brand.PanelStyle(0.86f);
        _coachStyle.ContentMarginTop = _coachStyle.ContentMarginBottom = 12;
        _coachBox.AddThemeStyleboxOverride("panel", _coachStyle);
        _coach = Brand.Text("", Brand.Display, 26, Colors.White, HorizontalAlignment.Center);
        _coach.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _coach.CustomMinimumSize = new Vector2(CoachWidth, 0);
        _coachBox.AddChild(_coach);
        root.AddChild(_coachBox);
        BuildPlaySeats(root);
        // A band's goal is everyone's, so it isn't in one player's corner.
        _bandGoalBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _bandGoalBox.AddThemeStyleboxOverride("panel", Brand.HudBox());
        _bandGoal = Brand.Text("", Brand.MonoTracked, 15, Colors.White, HorizontalAlignment.Center);
        _bandGoalBox.AddChild(_bandGoal);
        _play.AddChild(_bandGoalBox);
    }

    private PanelContainer _bandGoalBox = null!;
    private Label _bandGoal = null!;

    /// <summary>With two or more on stage, the tour's goal goes in the middle: under the song's name, or at the bottom where score cards or a vocal track fill the top.</summary>
    private void ApplyBandGoal()
    {
        var m = _m;
        _bandGoalBox.Visible = m.Ghost.Length > 0 && m.Seats.Count >= 2;
        if (!_bandGoalBox.Visible)
        {
            return;
        }

        _bandGoal.Text = m.Ghost;
        _bandGoal.AddThemeColorOverride("font_color", _ghost.GetThemeColor("font_color"));
        _bandGoalBox.ResetSize();
        var area = ((Control)_bandGoalBox.GetParent()).Size;
        var y = m.Vocals != null || m.Seats.Count >= 3 ? area.Y - _bandGoalBox.Size.Y - 14 : 118;
        _bandGoalBox.Position = new Vector2((area.X - _bandGoalBox.Size.X) / 2, y);
    }

    private const float CoachWidth = 600;
    private PanelContainer _coachBox = null!;
    private StyleBoxFlat _coachStyle = null!;
    private Label _coach = null!;

    /// <summary>In the count-in and the song both, so the line is up before the first note.</summary>
    private void ApplyCoach()
    {
        _coachBox.Visible = _m.Coach.Length > 0 && _m.Screen is Screen.Intro or Screen.Playing;
        if (!_coachBox.Visible)
        {
            return;
        }

        if (_coach.Text != _m.Coach)
        {
            _coach.Text = _m.Coach;
            _coachBox.ResetSize();
        }

        _coach.AddThemeColorOverride("font_color", _m.CoachGood ? Brand.Green : Colors.White);
        _coachBox.Position = new Vector2((((Control)_coachBox.GetParent()).Size.X - _coachBox.Size.X) / 2, 24);
    }

    private void ApplyPlay()
    {
        var m = _m;
        _playTitle.Text = m.Title;
        _playArtist.Text = m.Artist;
        _playMods.Text = m.ModsLabel;
        _playMods.Visible = m.ModsLabel.Length > 0;
        _songTime.Text = m.SongDuration > 0 ? $"{Time(m.SongTime)} / {Time(m.SongDuration)}" : "";
        ApplyScoreHud();
        _ghost.Text = m.Ghost;
        _ghost.Visible = m.Ghost.Length > 0 && m.Seats.Count < 2;
        _ghost.ResetSize();
        _ghost.Position = new Vector2(_accuracy.Size.X - _ghost.Size.X, _accuracy.Size.Y + 6);
        _ghost.AddThemeColorOverride("font_color", m.GhostAhead > 0 ? Brand.Green : m.GhostAhead < 0 ? new Color("ff8a94") : Colors.White);
        ApplyBandGoal();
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
            _bannerAnchor = null; // latched on the next frame
        }

        ApplyPlaySeats();
    }

    private void ProcessPlay()
    {
        _progress.QueueRedraw();
        ProcessRails();

        var (judgeAt, bannerCenter) = FeedbackSpots();

        // Judgement: a quick pop beside the strike line, a small drift up, gone in about half a second.
        var jt = (float)(_clock - _judgeAt);
        var ja = Math.Clamp(1f - (jt - 0.22f) / 0.25f, 0f, 1f);
        var pop = 1.18f - 0.18f * Math.Clamp(jt / 0.07f, 0f, 1f);
        _judge.PivotOffset = new Vector2(0, _judge.Size.Y / 2);
        _judge.Scale = new Vector2(pop, pop);
        _judge.Modulate = new Color(1, 1, 1, ja);
        _judgeSub.Modulate = new Color(1, 1, 1, ja * 0.9f);
        _judge.Position = judgeAt - new Vector2(0, _judge.Size.Y / 2 + jt * 14f);
        _judgeSub.Position = new Vector2(judgeAt.X + 2, _judge.Position.Y + _judge.Size.Y - 4);

        var bt = (float)(_clock - _bannerAt);
        var ba = Math.Clamp(Math.Min(bt / 0.12f, 1f - (bt - 1.4f) / 0.4f), 0f, 1f);
        var bs = (0.85f + 0.15f * Math.Clamp(bt / 0.15f, 0f, 1f)) * BannerScale(_m.Seats.Count);
        _banner.PivotOffset = _banner.Size / 2;
        _banner.Scale = new Vector2(bs, bs);
        _banner.Modulate = new Color(1, 1, 1, ba);
        if (_m.HighwayKnown)
        {
            _bannerAnchor ??= bannerCenter;
        }

        _banner.Position = (_bannerAnchor ?? bannerCenter) - _banner.Size / 2;
        // Toward the middle: left of player 1's box alone (top-right), right of it with two, under it in a band.
        ProcessStreakPop(_p1Pop, _m.StreakMilestone, _m.StreakSerial, tagLeft: _m.Seats.Count < 2, under: _m.Seats.Count >= 3 ? _accuracy : null);
        ProcessPlaySeats();
        ProcessVocalFeedback();
    }

    /// <summary>
    /// Where hit feedback goes: the left end of the judgement's line (vertically centered) and the
    /// banner's center. The judgement uses the gutter right of the highway, a little above the strike
    /// line, where the highway is narrower than at the line itself; if that gutter can't fit it (a
    /// narrow window), it goes above the highway's far end with the banner. Without a highway on
    /// screen yet, both fall back to the old centered spots.
    /// </summary>
    private (Vector2 Judge, Vector2 Banner) FeedbackSpots()
    {
        var area = _play.GetRect().Size;
        if (!_m.HighwayKnown)
        {
            return (new Vector2(area.X / 2 + 140, area.Y / 2 + 40), new Vector2(area.X / 2, area.Y / 2 - 150));
        }

        var bannerY = Math.Max(_m.HighwayFar.Y - 18 - _banner.Size.Y / 2, Math.Max(64, VocalsBottom) + _banner.Size.Y / 2);
        var banner = new Vector2(_m.HighwayFar.X, bannerY);
        if (_m.Seats.Count > 1 && _m.Seats[0] is { } p1)
        {
            // The far ends meet in the middle: each seat's banners go over their own side instead.
            var count = _m.Seats.Count;
            var (lane, lanes) = (LaneOf(p1, 0), Lanes(count));
            return (SeatJudgeSpot(_judge, p1, lane, lanes, bannerY), SeatBannerCenter(p1, lane, lanes, bannerY));
        }

        var judgeY = _m.StrikeRight.Y - 80;
        var judgeX = _m.StrikeRight.X + 40;
        var widest = Math.Max(_judge.Size.X * 1.2f, 190);
        if (judgeX + widest > area.X - 24)
        {
            return (new Vector2(_m.HighwayFar.X - _judge.Size.X / 2, bannerY + _banner.Size.Y / 2 + 4 + _judge.Size.Y / 2), banner);
        }

        return (new Vector2(judgeX, judgeY), banner);
    }

    // --- Results -------------------------------------------------------------------

    private void BuildResults(Control root)
    {
        _results = Group(root);
        Backdrop(_results, 0.9f, 0.86f, 0.62f);

        // Left: the verdict, big. Right: what to do next.
        var col = Col(0);
        _resTitle = Ellipsis(Brand.Text("", Brand.Tracked, 15, Brand.Amber), 640);
        col.AddChild(_resTitle);
        _resBanner = Ellipsis(Brand.Text("", Brand.Display, 88, Brand.AmberHot), 640);
        Brand.Shadow(_resBanner, 12);
        col.AddChild(_resBanner);
        _stars = Paint(new Vector2(300, 46), d =>
        {
            var stars = _m.Results?.Stars ?? 0;
            for (var i = 0; i < 5; i++)
            {
                // Stars land one after another.
                var t = (float)Math.Clamp((_clock - _resultsAt - 0.15 - i * 0.12) / 0.18, 0, 1);
                var c = new Vector2(22 + i * 52, d.Size.Y / 2);
                DrawStar(d, c, 20, new Color(1, 1, 1, 0.12f));
                if (i < stars && t > 0)
                {
                    DrawStar(d, c, 20 * (1.4f - 0.4f * t), new Color(Brand.Amber, t));
                }
            }
        });
        col.AddChild(_stars);
        col.AddChild(Brand.Text("SCORE", Brand.Tracked, 13, Brand.Faint));
        _resScore = Brand.Text("", Brand.Display, 84, Colors.White);
        Brand.Shadow(_resScore, 10);
        col.AddChild(_resScore);
        col.AddChild(Gap(8));
        col.AddChild(Hairline(640, 0.12f));
        col.AddChild(Gap(10));

        var stats = Row(0);
        var labels = new[] { "ACCURACY", "NOTES", "BEST STREAK", "PERFECT" };
        for (var i = 0; i < labels.Length; i++)
        {
            if (i > 0)
            {
                stats.AddChild(new ColorRect { Color = new Color(1, 1, 1, 0.12f), CustomMinimumSize = new Vector2(1, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
            }

            var cell = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(160, 0) };
            cell.AddThemeConstantOverride("margin_left", i == 0 ? 0 : 18);
            var bc = Col(0);
            var v = Brand.Text("", Brand.Display, 36);
            bc.AddChild(v);
            bc.AddChild(Brand.Text(labels[i], Brand.Tracked, 13, Brand.Faint));
            cell.AddChild(bc);
            stats.AddChild(cell);
            _statValues.Add(v);
        }

        col.AddChild(stats);
        col.AddChild(Gap(6));
        // Section by section: a bar per section in song order, as wide as it runs and as tall as its accuracy (50-100%).
        _resSections = Paint(new Vector2(640, 40), DrawSections);
        col.AddChild(_resSections);
        col.AddChild(Gap(4));
        _resWeakest = Ellipsis(Brand.Text("", Brand.MonoTracked, 13, Brand.Dim), 640);
        col.AddChild(_resWeakest);
        col.AddChild(Gap(6));
        col.AddChild(Hairline(640, 0.12f));
        col.AddChild(Gap(6));
        var best = Status(14);
        _resBestDot = best.Dot;
        _resBest = best.Text;
        col.AddChild(best.Row);
        col.AddChild(Gap(4));
        _resTiming = Brand.Text("", Brand.MonoTracked, 14, Brand.Dim);
        col.AddChild(_resTiming);
        _resAccount = Ellipsis(Brand.Text("", Brand.MonoTracked, 13, Brand.Faint), 640);
        col.AddChild(_resAccount);
        col.AddChild(Gap(4));
        _resCredit = Lines(Brand.Text("", Brand.Sans, 14, Brand.Faint), 640, 2);
        col.AddChild(_resCredit);
        BuildResultsSeats(col, _stars, best.Row);
        BuildResultGoals();
        Place(_results, col, Control.LayoutPreset.TopLeft, new Vector2(Margin, 44));

        var right = Col(8);
        right.AddChild(Brand.Eyebrow("What's next"));
        right.AddChild(Hairline(ColumnWidth, 0.14f));
        _resMenu = new MenuView(MenuView.Look.Compact, ColumnWidth);
        WireMenu(_resMenu);
        right.AddChild(_resMenu);
        Place(_results, right, Control.LayoutPreset.TopRight, new Vector2(-Margin, 236), growLeft: true);
    }

    private double _resultsAt;
    private ResultsInfo? _shownResults;

    private void DrawSections(Drawn d)
    {
        var sections = _shownResults?.Sections;
        if (sections == null || sections.Count == 0)
        {
            return;
        }

        var start = sections[0].Start;
        var span = Math.Max(1e-3, sections[^1].End - start);
        const float gap = 3;
        var width = d.Size.X - gap * (sections.Count - 1);
        var h = d.Size.Y;
        var weakest = Game.SectionBreakdown.Weakest(sections);
        var x = 0f;
        for (var i = 0; i < sections.Count; i++)
        {
            var s = sections[i];
            var w = Math.Max(2f, (float)((s.End - s.Start) / span) * width);
            // Bars rise left to right while the score counts up.
            var t = (float)Math.Clamp((_clock - _resultsAt - 0.1 - i * 0.04) / 0.5, 0, 1);
            d.DrawRect(new Rect2(x, 0, w, h), new Color(1, 1, 1, 0.06f));
            // Height reads 50-100%: below half is all the same story, and the differences that matter sit near the top.
            var fill = (float)Math.Clamp((s.Accuracy - 0.5) / 0.5, 0.06, 1) * h * t;
            var color = ReferenceEquals(s, weakest) ? Brand.Danger : s.Accuracy >= 0.9 ? Brand.AmberHot : new Color(Brand.Amber, 0.55f);
            d.DrawRect(new Rect2(x, h - fill, w, fill), color);
            x += w + gap;
        }
    }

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
        _resBest.GetParent<Control>().Visible = r.BestLine.Length > 0;
        SetStatus(_resBestDot, _resBest, r.BestLine.ToUpperInvariant(), r.NewBest ? Brand.AmberHot : Brand.Dim);
        var sections = r.Sections ?? Array.Empty<Game.SectionResult>();
        _resSections.Visible = sections.Count > 1;
        var weakest = Game.SectionBreakdown.Weakest(sections);
        _resWeakest.Visible = sections.Count > 1;
        _resWeakest.Text = sections.Count <= 1 ? ""
            : weakest == null ? "EVERY SECTION CLEAN"
            : $"WEAKEST: {weakest.Name.ToUpperInvariant()} · {weakest.Pct}% ({Game.SectionBreakdown.Clock(weakest.Start)}–{Game.SectionBreakdown.Clock(weakest.End)})";
        _resTiming.Text = r.TimingLine;
        _resTiming.Visible = r.TimingLine.Length > 0;
        _resAccount.Text = _m.AccountStatus;
        _resAccount.Visible = _m.AccountStatus.Length > 0;
        _resCredit.Text = _m.Credit;
        _resCredit.Visible = _m.Credit.Length > 0;
        _resMenu.Apply(_m.Menu, _m.MenuIndex);
        ApplyResultsSeats(r);
    }

    // --- Binding -------------------------------------------------------------------

    private void BuildBind(Control root)
    {
        _bind = Group(root);
        var card = Card(680);
        var col = Col(10);
        _bindEyebrow = Brand.Eyebrow("Bind your guitar");
        col.AddChild(_bindEyebrow);
        _bindPrompt = Wrap(Brand.Text("", Brand.Display, 46), 590);
        col.AddChild(_bindPrompt);
        _bindHint = Wrap(Brand.Text("Esc cancels.", Brand.Sans, 16, Brand.Faint), 590);
        col.AddChild(_bindHint);
        card.AddChild(col);
        Place(_bind, card, Control.LayoutPreset.Center, Vector2.Zero, center: true);
        Strip(_bind, card);
    }
}
