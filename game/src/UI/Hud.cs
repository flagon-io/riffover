using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

public enum Screen
{
    Menu,
    Setlist,
    Part,
    Market,
    Settings,
    Cue,
    Cueing,
    Learning,
    Analyzing,
    Intro,
    Playing,
    Paused,
    Results,
    Binding,
}

public enum UiKind
{
    /// <summary>Pointer over a menu row (Index).</summary>
    Hover,

    /// <summary>Menu row clicked (Index).</summary>
    Activate,

    /// <summary>Menu row's ◀ ▶ clicked (Index, Dir).</summary>
    Adjust,

    /// <summary>Pointer over a setlist song (Index = position in the filtered list).</summary>
    SongHover,

    /// <summary>Setlist song clicked.</summary>
    SongActivate,

    /// <summary>Mouse wheel over the setlist (Dir).</summary>
    Scroll,

    /// <summary>Back / close button.</summary>
    Back,

    /// <summary>The setlist's PLAY button.</summary>
    Play,

    /// <summary>Cycle the setlist sort.</summary>
    Sort,

    /// <summary>Pointer over a part-select choice (Index: instrument card, or 100 + difficulty).</summary>
    PartHover,

    /// <summary>A part-select choice clicked (same Index as <see cref="PartHover"/>).</summary>
    PartActivate,

    /// <summary>A marketplace tab clicked (Index).</summary>
    MarketTab,

    /// <summary>Pointer over a marketplace listing (Index into the full list).</summary>
    MarketHover,

    /// <summary>A marketplace listing clicked.</summary>
    MarketActivate,

    /// <summary>A button on the marketplace's detail card clicked (Index: which button).</summary>
    MarketAction,
}

/// <summary>A mouse interaction, reported to Main (keyboard and guitar are handled there directly).</summary>
public readonly record struct UiEvent(UiKind Kind, int Index = 0, int Dir = 0);

public sealed record SetlistRow(string Title, string Artist, string Detail, string Best, bool Current);

/// <summary>The setlist's selected song: per-difficulty note counts and bests.</summary>
/// <param name="Source">Where the chart came from: which charter version, in which game build, from which app.</param>
/// <param name="Downloaded">A downloaded free song: it plays in the game's own player, no music app involved.</param>
public sealed record SongDetail(string Title, string Artist, string Meta, int[] Notes, string[] Bests, bool NowPlaying, string Source = "", bool Downloaded = false);

/// <summary>An instrument on the part-select screen.</summary>
/// <param name="Playable">This song can be played on it now.</param>
/// <param name="Soon">Why not, when it can't (shown in place of the blurb).</param>
/// <param name="Ribbon">The corner ribbon on a card that can't be picked ("COMING SOON", "RE-LEARN TO ADD").</param>
/// <param name="Locked">The game can't play the instrument at all yet (pink ribbon), as opposed to this chart lacking it (amber).</param>
public sealed record PartCard(string Name, string Blurb, bool Playable, string Soon, string Best, string Ribbon = "", bool Locked = false);

/// <summary>A difficulty on the part-select screen: notes in the chart and the player's best.</summary>
public sealed record PartRow(string Name, int Notes, string Best);

public sealed record ResultsInfo(
    string Title,
    string Artist,
    string Banner,
    int Stars,
    int Score,
    int AccuracyPct,
    int Hits,
    int Total,
    int MaxStreak,
    int Perfects,
    string BestLine,
    bool NewBest,
    bool Abandoned,
    string TimingLine);

/// <summary>Everything the HUD shows, rebuilt by Main every frame.</summary>
public sealed class HudModel
{
    public Screen Screen;

    // Now playing in the music app.
    public bool HasTrack;
    public string Title = "";
    public string Artist = "";

    /// <summary>The app playing it, as Windows names it, or "" when unknown.</summary>
    public string AppName = "";
    public bool PlayerPlaying;

    /// <summary>False when the app doesn't report a usable song position (see MediaSnapshot.TimelineOk).</summary>
    public bool TimelineOk = true;

    /// <summary>The pinned app's name when it has no media session (not open), else "".</summary>
    public string PinnedMissing = "";
    public bool Learned;

    /// <summary>"GUITAR · PDP RIFFMASTER", or "NO CONTROLLER · KEYBOARD READY".</summary>
    public string ControllerLine = "";

    /// <summary>"PRE-ALPHA BUILD #42 · UNSTABLE" on dev builds; empty on local builds.</summary>
    public string BuildBadge = "";
    public bool ControllerConnected;
    /// <summary>A controller sent input in the last moment: the pill flashes.</summary>
    public bool ControllerActive;
    public string BestLine = "";

    // Status toast ("Learned “Unholy”!", errors and hints). Age in seconds, for fading.
    public string Message = "";
    public string MessageSub = "";
    public double MessageAge;

    // The current menu (main, settings, pause, results).
    public IReadOnlyList<MenuItem> Menu = Array.Empty<MenuItem>();
    public int MenuIndex;

    // Setlist screen.
    public IReadOnlyList<SetlistRow> Setlist = Array.Empty<SetlistRow>();
    public int SetlistIndex;
    public int SetlistTotal;
    public SongDetail? Detail;
    public bool ForgetArmed;
    public string SetlistQuery = "";
    public string SetlistSort = "";

    /// <summary>First song shown in the setlist window (it scrolls to keep the selection visible).</summary>
    public int SetlistTop;

    // Part select: instrument, then difficulty, for one player.
    public string PartPlayer = "";
    public int PartStep;
    public IReadOnlyList<PartCard> PartCards = Array.Empty<PartCard>();
    public int PartIndex;
    public IReadOnlyList<PartRow> PartRows = Array.Empty<PartRow>();
    public int PartDifficulty;

    // Marketplace: free songs, and the preview of player-shared charts.
    public IReadOnlyList<string> MarketTabs = Array.Empty<string>();
    public int MarketTab;
    public IReadOnlyList<MarketRow> MarketRows = Array.Empty<MarketRow>();
    public int MarketIndex;
    public int MarketTop;
    public string MarketQuery = "";
    public MarketDetail? MarketDetail;
    public string MarketEmpty = "";

    /// <summary>The pill beside the marketplace title ("FREE SONGS LIVE · PLAYER CHARTS SOON").</summary>
    public string MarketBadge = "";

    // Waiting for the music app to play the picked song.
    public string CueStatus = "";

    /// <summary>The app a picked song will be started in ("" = any).</summary>
    public string CueApp = "";

    // Learning.
    public double LearnThrough;
    public double LearnDuration;
    public float Level;
    public string ListeningSource = "";

    /// <summary>The song on stage plays in the game's own player (a downloaded song), not a music app.</summary>
    public bool LocalPlayer;

    /// <summary>A downloaded song's credit line (its license asks for it), shown on the intro and results; "" otherwise.</summary>
    public string Credit = "";

    // Intro count-in: 0 = not counting yet, 1..4.
    public int CountIn;
    public bool Resuming;

    // Playing.
    public int Score;
    public int Streak;
    public int Multiplier = 1;
    public float SurgeMeter;
    public bool SurgeActive;
    public int AccuracyPct;
    public double SongProgress;
    public double SongTime;
    public double SongDuration;

    // Hit feedback: a new serial restarts the popup animation.
    public string JudgeText = "";
    public string JudgeSub = "";
    public Color JudgeColor = Colors.White;
    public int JudgeSerial;
    public string BannerText = "";
    public int BannerSerial;

    public ResultsInfo? Results;

    public string BindPrompt = "";
    public int BindLane = -1;

    public string Help = "";
    public string Debug = "";
}

/// <summary>Custom-drawn control: meters, stars, spinners.</summary>
public partial class Drawn : Control
{
    public Action<Drawn>? Paint;

    public override void _Draw() => Paint?.Invoke(this);
}

/// <summary>
/// The game's 2D layer over the 3D stage, in the website's design language. Built in code so
/// there's no scene file to keep in sync. Main calls Apply(model) every frame.
/// </summary>
public partial class Hud : CanvasLayer
{
    private static readonly string[] Difficulties = { "EASY", "MEDIUM", "HARD", "EXPERT" };

    private HudModel _m = new();
    private double _clock;

    /// <summary>Mouse interactions. Main maps them onto the same actions as keys and frets.</summary>
    public event Action<UiEvent>? Ui;

    private void Emit(UiKind kind, int index = 0, int dir = 0) => Ui?.Invoke(new UiEvent(kind, index, dir));

    /// <summary>Makes a control clickable (pointer cursor, left click runs the action).</summary>
    private static void Clickable(Control c, Action onClick, Action? onHover = null)
    {
        // Pass, not Stop, so the mouse wheel still reaches scrollable parents.
        c.MouseFilter = Control.MouseFilterEnum.Pass;
        c.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        if (onHover != null)
        {
            c.MouseEntered += onHover;
        }

        c.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                onClick();
                c.AcceptEvent();
            }
        };
    }

    private void WireMenu(MenuView view)
    {
        view.Hovered += i => Emit(UiKind.Hover, i);
        view.Activated += i => Emit(UiKind.Activate, i);
        view.Adjusted += (i, d) => Emit(UiKind.Adjust, i, d);
    }

    private PanelContainer BackButton()
    {
        var p = new PanelContainer();
        var s = Brand.Pill(new Color(0, 0, 0, 0.5f), new Color(1, 1, 1, 0.25f));
        s.ContentMarginLeft = 14;
        s.ContentMarginRight = 14;
        s.ContentMarginTop = 7;
        s.ContentMarginBottom = 7;
        p.AddThemeStyleboxOverride("panel", s);
        var r = Row(10);
        r.AddChild(Brand.Text("◀  BACK", Brand.Tracked, 13));
        r.AddChild(Brand.Text("ESC", Brand.MonoTracked, 11, Brand.Faint));
        p.AddChild(r);
        Clickable(p, () => Emit(UiKind.Back));
        return p;
    }

    // Setlist search/sort pills.
    private Label _searchText = null!, _sortText = null!;
    private ColorRect _post = null!;
    private Label _help = null!, _debug = null!;

    // Shared difficulty chips (menu, results).

    // Toast
    private PanelContainer _toast = null!;
    private Label _toastText = null!, _toastSub = null!;

    // Main menu
    private Control _menu = null!;
    private MenuView _menuList = null!;
    private Label _npEyebrow = null!, _npTitle = null!, _npArtist = null!, _npHint = null!;
    private PanelContainer _npPill = null!;
    private PanelContainer _padPill = null!;
    private PanelContainer _buildPill = null!;
    private Label _buildPillText = null!;
    private Label _padPillText = null!;
    private Control _padDot = null!;
    private Label _npPillText = null!;

    // Setlist
    private Control _setlist = null!;
    private Label _setCount = null!, _setEmpty = null!;
    private PanelContainer _setListCard = null!, _detailCard = null!;
    private readonly List<(PanelContainer Panel, Label Title, Label Sub, Label Best)> _rowPool = new();
    private VBoxContainer _setRows = null!;
    private Drawn _setScroll = null!;
    private Label _dTitle = null!, _dArtist = null!, _dMeta = null!, _dAction = null!, _dHint = null!, _dSource = null!;
    private PanelContainer _dPill = null!;
    private readonly List<(PanelContainer Panel, Label Name, Label Notes, Label Best)> _dRows = new();

    // Settings
    private Control _settings = null!;
    private MenuView _settingsList = null!;
    private Label _settingsHint = null!;

    // Cue (waiting for the music app)
    private Control _cue = null!;
    private Label _cueTitle = null!, _cueArtist = null!, _cueStatus = null!, _cueEyebrow = null!;
    private readonly List<Label> _cueSteps = new();
    private Drawn _cueSpinner = null!;

    // Pause
    private Control _pause = null!;
    private MenuView _pauseList = null!;
    private Label _pauseTitle = null!;

    public override void _Ready()
    {
        Layer = 1;
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        // Vignette + grain + dim over the 3D stage, under the UI.
        _post = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/post.gdshader") } };
        _post.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_post);

        BuildMenu(root);
        BuildSetlist(root);
        BuildPart(root);
        BuildMarket(root);
        BuildSettings(root);
        BuildCue(root);
        BuildLearn(root);
        BuildAnalyze(root);
        BuildIntro(root);
        BuildPlay(root);
        BuildPause(root);
        BuildResults(root);
        BuildBind(root);
        BuildToast(root);

        _help = Brand.Text("", Brand.Sans, 14, Brand.Faint);
        Brand.Shadow(_help, 6, 0.6f);
        Place(root, _help, Control.LayoutPreset.BottomLeft, new Vector2(28, -16), growUp: true);
        _debug = Brand.Text("", Brand.Sans, 12, new Color(1, 1, 1, 0.45f), HorizontalAlignment.Right);
        Brand.Shadow(_debug, 6, 0.8f);
        Place(root, _debug, Control.LayoutPreset.TopRight, new Vector2(-28, 150), growLeft: true);
    }

    // --- Layout helpers --------------------------------------------------------

    private static void Place(Control parent, Control c, Control.LayoutPreset preset, Vector2 offset, bool growUp = false, bool growLeft = false, bool center = false)
    {
        parent.AddChild(c);
        c.GrowHorizontal = center ? Control.GrowDirection.Both : growLeft ? Control.GrowDirection.Begin : Control.GrowDirection.End;
        c.GrowVertical = growUp ? Control.GrowDirection.Begin : center ? Control.GrowDirection.Both : Control.GrowDirection.End;
        c.SetAnchorsAndOffsetsPreset(preset, Control.LayoutPresetMode.Minsize);
        c.OffsetLeft += offset.X;
        c.OffsetRight += offset.X;
        c.OffsetTop += offset.Y;
        c.OffsetBottom += offset.Y;
    }

    private static Control Group(Control root)
    {
        var g = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        g.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(g);
        return g;
    }

    private static PanelContainer Card(float width, float alpha = 0.82f, Color? border = null)
    {
        var p = new PanelContainer { CustomMinimumSize = new Vector2(width, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", Brand.PanelStyle(alpha, border));
        return p;
    }

    private static VBoxContainer Col(int sep = 6)
    {
        var v = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        v.AddThemeConstantOverride("separation", sep);
        return v;
    }

    private static HBoxContainer Row(int sep = 10)
    {
        var h = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        h.AddThemeConstantOverride("separation", sep);
        return h;
    }

    private static Label Ellipsis(Label l, float width)
    {
        l.ClipText = true;
        l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        l.CustomMinimumSize = new Vector2(width, 0);
        return l;
    }

    private static Label Wrap(Label l, float width)
    {
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(width, 0);
        return l;
    }

    private static Drawn Paint(Vector2 size, Action<Drawn> paint) => new() { CustomMinimumSize = size, Paint = paint, MouseFilter = Control.MouseFilterEnum.Ignore };

    private static PanelContainer KeyCap(string text)
    {
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        var s = Brand.Pill(new Color(1, 1, 1, 0.08f), new Color(1, 1, 1, 0.35f));
        s.SetCornerRadiusAll(6);
        s.ContentMarginLeft = 10;
        s.ContentMarginRight = 10;
        p.AddThemeStyleboxOverride("panel", s);
        p.AddChild(Brand.Text(text, Brand.Tracked, 13));
        return p;
    }

    private static Control PageHeader(string eyebrow, string title)
    {
        var col = Col(0);
        col.AddChild(Brand.Eyebrow(eyebrow));
        var t = Brand.Text(title, Brand.Display, 60);
        Brand.Shadow(t, 10);
        col.AddChild(t);
        return col;
    }

    /// <summary>The five lane colors as rings, like the highway's fret rings (and the site's).</summary>
    private static void DrawGemRow(Drawn d, float y, float w = 22f, float gap = 10f)
    {
        const float r = 8f;
        const float thick = 3.5f;
        var step = 2 * r + gap;
        var x0 = d.Size.X / 2 - (4 * step) / 2;
        for (var i = 0; i < 5; i++)
        {
            var c = Stage.StageScene.LaneColors[i];
            var center = new Vector2(x0 + i * step, y + 6);
            // Soft glow, a dark well inside, then the colored ring with a lighter inner edge.
            d.DrawCircle(center, r + 4, new Color(c, 0.18f), antialiased: true);
            d.DrawCircle(center, r - thick / 2, new Color(0.03f, 0.02f, 0.05f, 0.85f), antialiased: true);
            d.DrawArc(center, r - thick / 2, 0, Mathf.Tau, 48, c, thick, antialiased: true);
            d.DrawArc(center, r - thick, 0, Mathf.Tau, 48, new Color(c.Lightened(0.5f), 0.6f), 1f, antialiased: true);
        }
    }

    // --- Main menu -----------------------------------------------------------------

    private void BuildMenu(Control root)
    {
        _menu = Group(root);

        var head = Col(8);
        head.Alignment = BoxContainer.AlignmentMode.Center;
        head.AddChild(new TextureRect
        {
            Texture = Brand.SvgTexture("res://assets/brand/wordmark.svg", 1200),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(520, 134),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        head.AddChild(Paint(new Vector2(520, 14), d => DrawGemRow(d, 1)));
        var tag = Brand.Text("PLAY ALONG TO ANY SONG ON YOUR PC", Brand.Tracked, 14, Colors.White, HorizontalAlignment.Center);
        Brand.Shadow(tag, 6);
        head.AddChild(tag);
        Place(_menu, head, Control.LayoutPreset.CenterTop, new Vector2(0, 18), center: true);

        var left = Col(10);
        _menuList = new MenuView(MenuView.Look.Big, 500);
        WireMenu(_menuList);
        left.AddChild(_menuList);
        Place(_menu, left, Control.LayoutPreset.TopLeft, new Vector2(64, 222));

        // Now playing in the music app (right).
        var np = Card(470);
        var npCol = Col(6);
        _npEyebrow = Brand.Eyebrow("Now playing");
        npCol.AddChild(_npEyebrow);
        _npTitle = Ellipsis(Brand.Text("", Brand.Display, 44), 424);
        npCol.AddChild(_npTitle);
        _npArtist = Ellipsis(Brand.Text("", Brand.Sans, 19, Brand.Dim), 424);
        npCol.AddChild(_npArtist);
        _npPill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        _npPillText = Brand.Text("", Brand.Tracked, 12);
        _npPill.AddChild(_npPillText);
        npCol.AddChild(_npPill);
        _npHint = Wrap(Brand.Text("", Brand.Sans, 14, Brand.Faint), 424);
        npCol.AddChild(_npHint);
        np.AddChild(npCol);

        Place(_menu, np, Control.LayoutPreset.TopRight, new Vector2(-64, 244), growLeft: true);

        // Top left: which development build this is, so nobody mistakes it for a finished game.
        _buildPill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var bs = Brand.Pill(new Color(Brand.Amber, 0.14f), new Color(Brand.Amber, 0.6f));
        bs.ContentMarginLeft = bs.ContentMarginRight = 12;
        bs.ContentMarginTop = bs.ContentMarginBottom = 6;
        _buildPill.AddThemeStyleboxOverride("panel", bs);
        _buildPillText = Brand.Text("", Brand.Tracked, 11, Brand.AmberHot);
        _buildPill.AddChild(_buildPillText);
        Place(_menu, _buildPill, Control.LayoutPreset.TopLeft, new Vector2(28, 20));

        // Bottom right, across from the controls line: which controller the game sees, lit while it sends input.
        _padPill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        var padRow = Row(8);
        _padDot = Paint(new Vector2(8, 8), d =>
        {
            var on = _m.ControllerConnected;
            var c = !on ? new Color(1, 1, 1, 0.35f) : _m.ControllerActive ? Brand.AmberHot : Brand.Green;
            if (on)
            {
                d.DrawCircle(new Vector2(4, 4), 6, new Color(c, 0.25f));
            }

            d.DrawCircle(new Vector2(4, 4), 4, c);
        });
        _padDot.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        padRow.AddChild(_padDot);
        _padPillText = Brand.Text("", Brand.Tracked, 11);
        padRow.AddChild(_padPillText);
        _padPill.AddChild(padRow);
        Place(_menu, _padPill, Control.LayoutPreset.BottomRight, new Vector2(-28, -12), growLeft: true, growUp: true);
    }

    private void ApplyMenu()
    {
        var m = _m;
        _menuList.Apply(m.Menu, m.MenuIndex);

        _buildPill.Visible = m.BuildBadge.Length > 0;
        _buildPillText.Text = m.BuildBadge;
        _padPillText.Text = m.ControllerLine;
        var padStyle = !m.ControllerConnected
            ? Brand.Pill(new Color(0, 0, 0, 0.45f), new Color(1, 1, 1, 0.15f))
            : m.ControllerActive
                ? Brand.Pill(new Color(Brand.Amber, 0.2f), new Color(Brand.Amber, 0.8f))
                : Brand.Pill(new Color(Brand.Green, 0.14f), new Color(Brand.Green, 0.55f));
        padStyle.ContentMarginLeft = padStyle.ContentMarginRight = 12;
        padStyle.ContentMarginTop = padStyle.ContentMarginBottom = 6;
        _padPill.AddThemeStyleboxOverride("panel", padStyle);
        _padPillText.AddThemeColorOverride("font_color", !m.ControllerConnected ? Brand.Dim : m.ControllerActive ? Brand.AmberHot : Brand.Green.Lightened(0.3f));
        _padDot.QueueRedraw();

        var app = m.AppName.Length > 0 ? m.AppName : "your music app";
        var where = m.AppName.Length > 0 ? $" IN {m.AppName.ToUpperInvariant()}" : "";
        if (m.PinnedMissing.Length > 0)
        {
            _npEyebrow.Text = "MUSIC APP";
            _npTitle.Text = $"{m.PinnedMissing} isn't open";
            _npArtist.Text = "Open it and play something.";
            _npPill.Visible = false;
            _npHint.Text = $"Or press Enter (USE ANY APP) to follow whatever's playing instead. Riffover only follows {m.PinnedMissing} because it's pinned in Settings → Music app.";
        }
        else if (m.HasTrack)
        {
            _npEyebrow.Text = (m.PlayerPlaying ? "NOW PLAYING" : "PAUSED") + where;
            _npTitle.Text = m.Title;
            _npArtist.Text = m.Artist;
            _npPill.Visible = true;
            if (!m.TimelineOk)
            {
                _npPill.AddThemeStyleboxOverride("panel", Brand.Pill(new Color("ff4d5e", 0.14f), new Color("ff4d5e", 0.6f)));
                _npPillText.Text = "NO SONG POSITION";
                _npPillText.AddThemeColorOverride("font_color", new Color("ff8a95"));
                _npHint.Text = $"{(m.AppName.Length > 0 ? m.AppName : "This app")} doesn't report song position, so Riffover can't line up notes. Try a desktop player (browser players are hit or miss).";
            }
            else if (m.Learned)
            {
                _npPill.AddThemeStyleboxOverride("panel", Brand.Pill(new Color(Brand.Green, 0.18f), new Color(Brand.Green, 0.7f)));
                _npPillText.Text = m.BestLine.Length > 0 ? $"IN YOUR SETLIST  ·  {m.BestLine}" : "IN YOUR SETLIST  ·  NOT PLAYED YET";
                _npPillText.AddThemeColorOverride("font_color", Brand.Green.Lightened(0.3f));
                _npHint.Text = $"Choose PLAY: Riffover pauses {app}, rewinds to the top, counts you in, and you're on.";
            }
            else
            {
                _npPill.AddThemeStyleboxOverride("panel", Brand.Pill(new Color(Brand.Amber, 0.14f), new Color(Brand.Amber, 0.6f)));
                _npPillText.Text = "NOT LEARNED YET";
                _npPillText.AddThemeColorOverride("font_color", Brand.AmberHot);
                _npHint.Text = $"Choose LEARN: Riffover rewinds it and listens once, all the way through (only {app}'s audio), then builds the chart.";
            }
        }
        else
        {
            _npEyebrow.Text = "MUSIC APP";
            _npTitle.Text = "Nothing playing";
            _npArtist.Text = "Start any song in your music app.";
            _npPill.Visible = false;
            _npHint.Text = "Riffover follows along: songs you've learned are ready to play, and new ones can be learned in one listen.";
        }
    }

    // --- Setlist -------------------------------------------------------------------

    private const int SetlistVisible = 7;

    private void BuildSetlist(Control root)
    {
        _setlist = Group(root);
        var header = Col(0);
        var eyebrowRow = Row(12);
        eyebrowRow.AddChild(Brand.Eyebrow("Your songs"));
        _setCount = Brand.Text("", Brand.Tracked, 13, Brand.Dim);
        eyebrowRow.AddChild(_setCount);
        header.AddChild(eyebrowRow);
        var setTitle = Brand.Text("SETLIST", Brand.Display, 60);
        Brand.Shadow(setTitle, 10);
        header.AddChild(setTitle);
        Place(_setlist, header, Control.LayoutPreset.TopLeft, new Vector2(64, 36));

        var tools = Row(10);
        var search = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        search.AddThemeStyleboxOverride("panel", Brand.HudBox());
        _searchText = Brand.Text("", Brand.Mono, 14, Brand.Dim);
        _searchText.CustomMinimumSize = new Vector2(220, 0);
        search.AddChild(_searchText);
        tools.AddChild(search);
        var sort = new PanelContainer();
        sort.AddThemeStyleboxOverride("panel", Brand.HudBox());
        _sortText = Brand.Text("", Brand.MonoTracked, 12, Colors.White);
        _sortText.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        sort.AddChild(_sortText);
        Clickable(sort, () => Emit(UiKind.Sort));
        tools.AddChild(sort);
        tools.AddChild(BackButton());
        Place(_setlist, tools, Control.LayoutPreset.TopRight, new Vector2(-64, 52), growLeft: true);

        _setListCard = Card(600, 0.8f);
        _setListCard.MouseFilter = Control.MouseFilterEnum.Pass;
        _setListCard.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true } mb && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                Emit(UiKind.Scroll, 0, mb.ButtonIndex == MouseButton.WheelUp ? -1 : 1);
                _setListCard.AcceptEvent();
            }
        };
        var listRow = Row(10);
        _setRows = Col(6);
        listRow.AddChild(_setRows);
        _setScroll = Paint(new Vector2(4, 0), d =>
        {
            if (_m.SetlistTotal <= SetlistVisible)
            {
                return;
            }

            d.DrawRect(new Rect2(Vector2.Zero, d.Size), new Color(1, 1, 1, 0.07f));
            var h = d.Size.Y * SetlistVisible / _m.SetlistTotal;
            var start = _m.SetlistTop;
            d.DrawRect(new Rect2(0, d.Size.Y * start / _m.SetlistTotal, d.Size.X, h), new Color(Brand.Amber, 0.8f));
        });
        _setScroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        listRow.AddChild(_setScroll);
        _setListCard.AddChild(listRow);
        Place(_setlist, _setListCard, Control.LayoutPreset.TopLeft, new Vector2(64, 150));

        _setEmpty = Wrap(Brand.Text(
            "No songs yet.\n\nPlay any song in your music app, go back to the main menu and choose LEARN. Riffover listens to it once, builds a chart, and it shows up here.",
            Brand.Sans, 17, Brand.Dim), 540);
        var emptyCard = Card(600, 0.8f);
        emptyCard.AddChild(_setEmpty);
        _setEmpty.SetMeta("card", emptyCard);
        Place(_setlist, emptyCard, Control.LayoutPreset.TopLeft, new Vector2(64, 150));

        // Detail (right).
        _detailCard = Card(500, 0.86f);
        var d = Col(6);
        d.AddChild(Brand.Eyebrow("Selected"));
        _dTitle = Ellipsis(Brand.Text("", Brand.Display, 44), 454);
        d.AddChild(_dTitle);
        _dArtist = Ellipsis(Brand.Text("", Brand.Sans, 19, Brand.Dim), 454);
        d.AddChild(_dArtist);
        _dMeta = Brand.Text("", Brand.SansBold, 14, Brand.Faint);
        d.AddChild(_dMeta);
        var sourceRow = Row(10);
        _dSource = Ellipsis(Brand.Text("", Brand.Mono, 12, Brand.Faint), 300);
        _dSource.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        sourceRow.AddChild(_dSource);
        // Sharing charts is planned, not built: shown so it's clear where it will live.
        var share = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        share.AddThemeStyleboxOverride("panel", Brand.Pill(new Color(1, 1, 1, 0.04f), new Color(1, 1, 1, 0.16f)));
        share.AddChild(Brand.Text("SHARE  ·  SOON", Brand.Tracked, 11, new Color(1, 1, 1, 0.35f)));
        share.TooltipText = "Sharing charts to the marketplace is coming. Charts only, never the music.";
        sourceRow.AddChild(share);
        d.AddChild(sourceRow);
        _dPill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        _dPill.AddThemeStyleboxOverride("panel", Brand.Pill(new Color(Brand.Green, 0.18f), new Color(Brand.Green, 0.7f)));
        var pillText = Brand.Text("PLAYING NOW", Brand.Tracked, 12, Brand.Green.Lightened(0.3f));
        _dPill.AddChild(pillText);
        d.AddChild(_dPill);
        d.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        for (var i = 0; i < 4; i++)
        {
            var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var r = Row(10);
            var name = Brand.Text(Difficulties[i], Brand.Tracked, 13);
            name.CustomMinimumSize = new Vector2(96, 0);
            name.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(name);
            var notes = Brand.Text("", Brand.Mono, 13, Brand.Faint);
            notes.CustomMinimumSize = new Vector2(96, 0);
            notes.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(notes);
            var best = Brand.Text("", Brand.SansBold, 14, Colors.White, HorizontalAlignment.Right);
            best.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            best.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(best);
            panel.AddChild(r);
            d.AddChild(panel);
            _dRows.Add((panel, name, notes, best));
        }

        d.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        var cta = Row(10);
        cta.AddChild(KeyCap("ENTER"));
        _dAction = Brand.Text("", Brand.Display, 26, Brand.Amber);
        cta.AddChild(_dAction);
        cta.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        Clickable(cta, () => Emit(UiKind.Play));
        d.AddChild(cta);
        _dHint = Wrap(Brand.Text("", Brand.Sans, 14, Brand.Faint), 454);
        d.AddChild(_dHint);
        _detailCard.AddChild(d);
        Place(_setlist, _detailCard, Control.LayoutPreset.TopRight, new Vector2(-64, 150), growLeft: true);
    }

    private void ApplySetlist()
    {
        var m = _m;
        var empty = m.SetlistTotal == 0 && m.SetlistQuery.Length == 0;
        _setCount.Text = empty ? "" : $"·  {m.SetlistTotal} SONG{(m.SetlistTotal == 1 ? "" : "S")}{(m.SetlistQuery.Length > 0 ? " MATCH" : "")}";
        _searchText.Text = m.SetlistQuery.Length > 0
            ? $"⌕ {m.SetlistQuery}{((int)(_clock * 2) % 2 == 0 ? "_" : " ")}"
            : "⌕ Type to search";
        _searchText.AddThemeColorOverride("font_color", m.SetlistQuery.Length > 0 ? Colors.White : Brand.Faint);
        _sortText.Text = $"SORT: {m.SetlistSort}";
        _setListCard.Visible = !empty;
        ((Control)_setEmpty.GetMeta("card").AsGodotObject()).Visible = empty;
        _detailCard.Visible = !empty && m.Detail != null;
        if (!empty && m.SetlistTotal == 0)
        {
            _setListCard.Visible = false;
            ((Control)_setEmpty.GetMeta("card").AsGodotObject()).Visible = true;
            _setEmpty.Text = $"No songs match “{m.SetlistQuery}”.\n\nBackspace to edit the search, Esc to clear it.";
            return;
        }

        _setEmpty.Text = "No songs yet.\n\nPlay any song in your music app, go back to the main menu and choose LEARN. Riffover listens to it once, builds a chart, and it shows up here.";

        while (_rowPool.Count < m.Setlist.Count)
        {
            var panel = new PanelContainer();
            var slot = _rowPool.Count;
            Clickable(panel, () => Emit(UiKind.SongActivate, _m.SetlistTop + slot), () => Emit(UiKind.SongHover, _m.SetlistTop + slot));
            panel.CustomMinimumSize = new Vector2(552, 0);
            var row = Row(10);
            var col = Col(0);
            col.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var t = Ellipsis(Brand.Text("", Brand.Display, 24), 360);
            var s = Ellipsis(Brand.Text("", Brand.Sans, 13, Brand.Dim), 360);
            col.AddChild(t);
            col.AddChild(s);
            row.AddChild(col);
            var best = Brand.Text("", Brand.SansBold, 14, Brand.Dim, HorizontalAlignment.Right);
            best.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(best);
            panel.AddChild(row);
            _setRows.AddChild(panel);
            _rowPool.Add((panel, t, s, best));
        }

        for (var i = 0; i < _rowPool.Count; i++)
        {
            var (panel, t, s, best) = _rowPool[i];
            panel.Visible = i < m.Setlist.Count;
            if (!panel.Visible)
            {
                continue;
            }

            var r = m.Setlist[i];
            var on = m.SetlistTop + i == m.SetlistIndex;
            t.Text = r.Title;
            t.AddThemeColorOverride("font_color", on ? Brand.AmberHot : Colors.White);
            s.Text = r.Current ? $"{r.Artist}  ·  {r.Detail}  ·  PLAYING NOW" : $"{r.Artist}  ·  {r.Detail}";
            best.Text = r.Best;
            best.AddThemeColorOverride("font_color", r.Best == "NEW" ? Brand.Faint : Colors.White);
            var style = Brand.PanelStyle(on ? 0.75f : 0.3f, on ? new Color(Brand.Amber, 0.85f) : new Color(1, 1, 1, 0.05f), 10);
            style.ShadowSize = 0;
            style.ContentMarginTop = 8;
            style.ContentMarginBottom = 8;
            style.ContentMarginLeft = 14;
            style.ContentMarginRight = 14;
            if (on)
            {
                style.BgColor = new Color(Brand.Amber, 0.12f);
            }

            panel.AddThemeStyleboxOverride("panel", style);
        }

        _setScroll.QueueRedraw();

        var det = m.Detail;
        if (det == null)
        {
            return;
        }

        _dTitle.Text = det.Title;
        _dArtist.Text = det.Artist;
        _dMeta.Text = det.Meta;
        _dSource.Text = det.Source;
        _dPill.Visible = det.NowPlaying;
        for (var i = 0; i < _dRows.Count; i++)
        {
            var (panel, name, notes, best) = _dRows[i];
            const bool on = false; // the part screen picks the difficulty; these rows are for reference
            notes.Text = i < det.Notes.Length ? $"{det.Notes[i]} notes" : "";
            best.Text = i < det.Bests.Length ? det.Bests[i] : "";
            best.AddThemeColorOverride("font_color", best.Text == "—" ? Brand.Faint : Colors.White);
            name.AddThemeColorOverride("font_color", on ? Colors.Black : Brand.Dim);
            notes.AddThemeColorOverride("font_color", on ? new Color(0, 0, 0, 0.6f) : Brand.Faint);
            best.AddThemeColorOverride("font_color", on ? Colors.Black : best.Text == "—" ? Brand.Faint : Colors.White);
            var st = on ? Brand.Pill(Brand.Amber) : Brand.Pill(new Color(1, 1, 1, 0.04f), new Color(1, 1, 1, 0.08f));
            st.SetCornerRadiusAll(8);
            st.ContentMarginTop = 6;
            st.ContentMarginBottom = 6;
            panel.AddThemeStyleboxOverride("panel", st);
        }

        if (m.ForgetArmed)
        {
            _dAction.Text = "PRESS AGAIN TO FORGET";
            _dAction.AddThemeColorOverride("font_color", new Color("ff4d5e"));
            _dHint.Text = "Removes the song's chart from your setlist. You can always learn it again.";
        }
        else
        {
            var app = m.CueApp.Length > 0 ? m.CueApp : "your music app";
            _dAction.Text = "PLAY IT";
            _dAction.AddThemeColorOverride("font_color", Brand.Amber);
            _dHint.Text = det.Downloaded
                ? "A downloaded song: it plays right here, no music app needed. Riffover counts you in."
                : det.NowPlaying
                ? $"Riffover pauses {app}, rewinds to the top and counts you in."
                : $"Then start this song in {app}. As soon as it plays, the show starts.";
        }
    }

    // --- Settings ------------------------------------------------------------------

    private void BuildSettings(Control root)
    {
        _settings = Group(root);
        Place(_settings, PageHeader("Tune it up", "SETTINGS"), Control.LayoutPreset.TopLeft, new Vector2(64, 36));
        Place(_settings, BackButton(), Control.LayoutPreset.TopRight, new Vector2(-64, 52), growLeft: true);
        var card = Card(720, 0.86f);
        var col = Col(12);
        _settingsList = new MenuView(MenuView.Look.Compact, 676);
        WireMenu(_settingsList);
        col.AddChild(_settingsList);
        _settingsHint = Wrap(Brand.Text("", Brand.Sans, 15, Brand.Dim), 676);
        _settingsHint.CustomMinimumSize = new Vector2(676, 44);
        col.AddChild(_settingsHint);
        card.AddChild(col);
        Place(_settings, card, Control.LayoutPreset.TopLeft, new Vector2(64, 150));
    }

    // --- Cue: waiting for the music app to play the picked song ---------------------

    private void BuildCue(Control root)
    {
        _cue = Group(root);
        var card = Card(700, 0.9f, new Color(Brand.Amber, 0.4f));
        var col = Col(8);
        _cueEyebrow = Brand.Eyebrow("Waiting for your music app");
        col.AddChild(_cueEyebrow);
        _cueTitle = Ellipsis(Brand.Text("", Brand.Display, 56), 650);
        col.AddChild(_cueTitle);
        _cueArtist = Brand.Text("", Brand.Sans, 20, Brand.Dim);
        col.AddChild(_cueArtist);
        _cueSpinner = Paint(new Vector2(650, 30), d =>
        {
            for (var i = 0; i < 5; i++)
            {
                var c = Stage.StageScene.LaneColors[i];
                var bounce = MathF.Max(0, MathF.Sin((float)_clock * 4f - i * 0.6f));
                var center = new Vector2(10 + i * 30, d.Size.Y - 8 - bounce * 12);
                d.DrawCircle(center, 7, c);
            }
        });
        col.AddChild(_cueSpinner);
        var steps = Col(4);
        foreach (var (n, text) in new[] { ("1", ""), ("2", ""), ("3", "Riffover catches it, pauses, rewinds to the top and counts you in.") })
        {
            var r = Row(10);
            var num = Brand.Text(n, Brand.Display, 22, Brand.Amber);
            num.CustomMinimumSize = new Vector2(18, 0);
            r.AddChild(num);
            var l = Brand.Text(text, Brand.Sans, 16, Colors.White);
            l.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(l);
            _cueSteps.Add(l);
            steps.AddChild(r);
        }

        col.AddChild(steps);
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        _cueStatus = Wrap(Brand.Text("", Brand.SansBold, 14, Brand.Faint), 650);
        col.AddChild(_cueStatus);
        card.AddChild(col);
        Place(_cue, card, Control.LayoutPreset.Center, new Vector2(0, 10), center: true);
        Place(_cue, BackButton(), Control.LayoutPreset.TopRight, new Vector2(-64, 52), growLeft: true);
    }

    // --- Pause ---------------------------------------------------------------------

    private void BuildPause(Control root)
    {
        _pause = Group(root);
        var card = Card(460, 0.9f);
        var col = Col(14);
        _pauseTitle = Brand.Text("PAUSED", Brand.Display, 72, Colors.White, HorizontalAlignment.Center);
        col.AddChild(_pauseTitle);
        _pauseList = new MenuView(MenuView.Look.Compact, 416);
        WireMenu(_pauseList);
        col.AddChild(_pauseList);
        card.AddChild(col);
        Place(_pause, card, Control.LayoutPreset.Center, Vector2.Zero, center: true);
    }

    // --- Chips and toast -----------------------------------------------------------

    private void BuildToast(Control root)
    {
        _toast = Card(470, 0.92f, new Color(Brand.Amber, 0.55f));
        var toastCol = Col(2);
        _toastText = Wrap(Brand.Text("", Brand.SansBold, 18, Brand.AmberHot), 424);
        _toastSub = Wrap(Brand.Text("", Brand.Sans, 14, Brand.Dim), 424);
        toastCol.AddChild(_toastText);
        toastCol.AddChild(_toastSub);
        _toast.AddChild(toastCol);
        // Menu: under the now-playing card. Setlist: under the song list.
        Place(root, _toast, Control.LayoutPreset.TopRight, new Vector2(-64, 500), growLeft: true);
    }

    private void ApplyToast()
    {
        var m = _m;
        var show = m.Message.Length > 0 && m.Screen is Screen.Menu or Screen.Setlist && m.MessageAge < 9;
        _toast.Visible = show;
        if (!show)
        {
            return;
        }

        var onSetlist = m.Screen == Screen.Setlist;
        if (onSetlist)
        {
            _toast.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft, Control.LayoutPresetMode.Minsize);
            _toast.Position = new Vector2(64, 500);
        }
        else
        {
            _toast.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize);
            _toast.Position = new Vector2(_toast.GetParentAreaSize().X - 64 - _toast.Size.X, 500);
        }

        _toastText.Text = m.Message;
        _toastSub.Text = m.MessageSub;
        _toastSub.Visible = m.MessageSub.Length > 0;
        var fadeIn = (float)Math.Clamp(m.MessageAge / 0.2, 0, 1);
        var fadeOut = (float)Math.Clamp((9 - m.MessageAge) / 0.6, 0, 1);
        _toast.Modulate = new Color(1, 1, 1, fadeIn * fadeOut);
    }

    // --- Frame ---------------------------------------------------------------------

    public void Apply(HudModel model)
    {
        _m = model;
        var s = model.Screen;
        _menu.Visible = s == Screen.Menu;
        _setlist.Visible = s == Screen.Setlist;
        _part.Visible = s == Screen.Part;
        _market.Visible = s == Screen.Market;
        _settings.Visible = s == Screen.Settings;
        _cue.Visible = s == Screen.Cue;
        _learn.Visible = s is Screen.Learning or Screen.Cueing;
        _analyze.Visible = s == Screen.Analyzing;
        _intro.Visible = s == Screen.Intro;
        _play.Visible = s is Screen.Playing or Screen.Paused;
        _scoreHud.Visible = s is Screen.Playing or Screen.Paused or Screen.Intro;
        _pause.Visible = s == Screen.Paused;
        _results.Visible = s == Screen.Results;
        _bind.Visible = s == Screen.Binding;

        // Darken the stage behind panels; keep it bright while playing.
        var dim = s switch
        {
            Screen.Playing or Screen.Intro => 0f,
            Screen.Menu => 0.3f,
            Screen.Paused => 0.55f,
            _ => 0.5f,
        };
        ((ShaderMaterial)_post.Material).SetShaderParameter("dim", dim);

        switch (s)
        {
            case Screen.Menu:
                ApplyMenu();
                break;
            case Screen.Setlist:
                ApplySetlist();
                break;
            case Screen.Part:
                ApplyPart();
                break;
            case Screen.Market:
                ApplyMarket();
                break;
            case Screen.Settings:
                _settingsList.Apply(model.Menu, model.MenuIndex);
                _settingsHint.Text = model.MenuIndex >= 0 && model.MenuIndex < model.Menu.Count ? model.Menu[model.MenuIndex].Hint : "";
                break;
            case Screen.Cue:
                _cueTitle.Text = model.Title;
                _cueArtist.Text = model.Artist;
                _cueStatus.Text = model.CueStatus;
                _cueEyebrow.Text = model.CueApp.Length > 0 ? $"WAITING FOR {model.CueApp.ToUpperInvariant()}" : "WAITING FOR YOUR MUSIC APP";
                _cueSteps[0].Text = "Find this song in your music app (any app that shows in Windows' media controls).";
                _cueSteps[1].Text = "Play it from the start.";
                break;
            case Screen.Cueing or Screen.Learning:
                ApplyLearn();
                break;
            case Screen.Analyzing:
                _analyzeTitle.Text = model.Title;
                break;
            case Screen.Intro:
                ApplyIntro();
                break;
            case Screen.Playing:
                ApplyPlay();
                break;
            case Screen.Paused:
                ApplyPlay();
                _pauseList.Apply(model.Menu, model.MenuIndex);
                break;
            case Screen.Results:
                ApplyResults();
                break;
            case Screen.Binding:
                _bindPrompt.Text = model.BindPrompt;
                _bindPrompt.AddThemeColorOverride("font_color", model.BindLane is >= 0 and < 5 ? Stage.StageScene.LaneColors[model.BindLane] : Colors.White);
                break;
        }

        ApplyToast();
        _help.Text = model.Help;
        _debug.Text = model.Debug;
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        switch (_m.Screen)
        {
            case Screen.Learning or Screen.Cueing:
                ProcessLearn();
                break;
            case Screen.Analyzing:
                _spinner.QueueRedraw();
                break;
            case Screen.Cue:
                _cueSpinner.QueueRedraw();
                break;
            case Screen.Intro:
                ProcessIntro();
                break;
            case Screen.Playing:
                ProcessPlay();
                break;
            case Screen.Results:
                _stars.QueueRedraw();
                break;
        }
    }

    private static string Time(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }
}
