using System;
using System.Collections.Generic;
using Godot;
using Riffover.Game;

namespace Riffover.UI;

public enum Screen
{
    Menu,
    Studio,
    Setlist,
    Part,
    Explore,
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
    Calibrate,
    Tour, // Hud.Tour.cs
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

    /// <summary>Part select's MODIFIERS button clicked.</summary>
    Mods,

    /// <summary>A part-select choice clicked (same Index as <see cref="PartHover"/>).</summary>
    PartActivate,

    /// <summary>An EXPLORE tab clicked (Index).</summary>
    ExploreTab,

    /// <summary>A setlist tab clicked (Index: ALL, FAVORITES, then the player's lists).</summary>
    SetlistTab,

    /// <summary>Pointer over an EXPLORE listing (Index into the full list).</summary>
    ExploreHover,

    /// <summary>An EXPLORE listing clicked.</summary>
    ExploreActivate,

    /// <summary>A button on EXPLORE's detail card clicked (Index: which button).</summary>
    ExploreAction,
}

/// <summary>A mouse interaction, reported to Main (keyboard and guitar are handled there directly).</summary>
public readonly record struct UiEvent(UiKind Kind, int Index = 0, int Dir = 0);

public sealed record SetlistRow(string Title, string Artist, string Detail, string Best, bool Current, bool Favorite = false)
{
    /// <summary>The group's name when it starts with this row (or the list does), shown as a header over it; else "".</summary>
    public string Group { get; init; } = "";

    public int GroupCount { get; init; }
}

/// <summary>The setlist's selected song: per-difficulty note counts and bests.</summary>
/// <param name="Source">Where the chart came from: which charter version, in which game build, from which app.</param>
/// <param name="Downloaded">A downloaded free song: it plays in the game's own player, no music app involved.</param>
/// <param name="OwnAudio">An imported song with its own audio: it plays in the game's own player, from the songs folder.</param>
public sealed record SongDetail(string Title, string Artist, string Meta, int[] Notes, string[] Bests, bool NowPlaying, string Source = "", bool Downloaded = false, bool OwnAudio = false)
{
    /// <summary>The big numbers under the title: ("129", "BPM"), ("2:37", "LENGTH"), ("DEC 4", "LEARNED").</summary>
    public (string Value, string Label)[] Stats { get; init; } = Array.Empty<(string, string)>();

    /// <summary>The song comes with a cover, and the cover once it's been read: until then its place is kept.</summary>
    public bool HasCover { get; init; }

    public Texture2D? Cover { get; init; }

    /// <summary>A warning about the chart ("OLD CHART, RE-LEARN FOR A BETTER ONE"), or "".</summary>
    public string Note { get; init; } = "";
}

/// <summary>An instrument on the part-select screen.</summary>
/// <param name="Playable">This song can be played on it now.</param>
/// <param name="Soon">Why not, when it can't (shown in place of the blurb).</param>
/// <param name="Ribbon">The tag on a choice that can't be picked ("COMING SOON", "RE-LEARN TO ADD").</param>
/// <param name="Locked">The game can't play the instrument at all yet (pink tag), as opposed to this chart lacking it (amber).</param>
/// <param name="Icon">Which instrument icon to draw: "guitar", "bass", "rhythm", "keys", "drums" or "vocals".</param>
public sealed record PartCard(string Name, string Blurb, bool Playable, string Soon, string Best, string Ribbon = "", bool Locked = false, string Icon = "guitar");

/// <summary>A difficulty on the part-select screen: notes in the chart and the player's best.</summary>
/// <summary>A difficulty on part select: its name as shown, notes, best, and which difficulty it is (indexes the difficulty colors).</summary>
public sealed record PartRow(string Name, int Notes, string Best, int Kind = 0);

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
    string TimingLine,
    IReadOnlyList<Riffover.Game.SectionResult>? Sections = null)
{
    /// <summary>The song's goals on this part, the ones this run earned marked new. Empty when the run doesn't count.</summary>
    public IReadOnlyList<GoalHud> Goals { get; init; } = Array.Empty<GoalHud>();
}

/// <summary>One of a song's goals: what it asks, whether it's met, and whether this run just met it.</summary>
public sealed record GoalHud(string Text, bool Met, bool New = false);

/// <summary>Everything the HUD shows, rebuilt by Main every frame.</summary>
/// <summary>STUDIO's side card: eyebrow, title, the line under it, a status (green when <paramref name="Good"/>), and the hint shown when the selected row has none.</summary>
public sealed record StudioCard(string Eyebrow, string Title, string Sub, string Status, bool Good, string Hint);

/// <summary>A place in an online room's lobby: a player (with their avatar's seed, and their riffover.com picture when they have one), or an open place.</summary>
public sealed record RoomPlace(string Name, string Avatar, string Tag, string Line, bool Ready, bool Open, bool Away, Texture2D? Picture = null);

/// <summary>An online room's lobby: what the host is up to (so nobody stares at an empty room), and its four places.</summary>
/// <param name="Watching">Who in the room is watching rather than playing ("WATCHING: SAM · KIM"), or "".</param>
/// <param name="Notice">Something to act on (a host on this network that nobody can find): shown in the hint's place, over the selected row's hint.</param>
public sealed record RoomLobby(string Headline, string Detail, IReadOnlyList<RoomPlace> Seats, string Hint, string Watching = "", string Notice = "");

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

    /// <summary>The signed-in player's name, for the main menu's corner; empty when signed out.</summary>
    public string AccountName = "";

    /// <summary>STUDIO's open tool page ("RECORD"), or "" on STUDIO's own menu.</summary>
    public string StudioPage = "";

    /// <summary>STUDIO's "what next" page for a chart just made.</summary>
    public bool StudioMade;

    /// <summary>STUDIO's side card spelled out (YOUR CHARTS' pages), or null for the screen's own logic.</summary>
    public StudioCard? StudioCard;

    /// <summary>In an online room: the lobby in place of the side card.</summary>
    public RoomLobby? RoomLobby;

    /// <summary>The settings page open below the main one (EXPLORE SOURCES, a source's name, ACCOUNT, GRAPHICS), or empty.</summary>
    public string SettingsPage = "";

    /// <summary>The page above <see cref="SettingsPage"/> when it isn't SETTINGS itself (a source's page sits under EXPLORE SOURCES).</summary>
    public string SettingsPageParent = "";

    /// <summary>One area of a build's patch notes, shown as bullets in place of the focused setting's value and hint, or null.</summary>
    public IReadOnlyList<string>? SettingsNotes;

    /// <summary>The settings change what's on the highway behind them, so it's shown clearly.</summary>
    public bool SettingsPreview;

    /// <summary>The build's title, over <see cref="SettingsNotes"/>.</summary>
    public string SettingsNotesTitle = "";

    /// <summary>The open STUDIO tool's one-line summary and its plan, for the side card.</summary>
    /// <summary>STUDIO's eyebrow when a page sets its own (RECORD's TAKE page); empty for the usual one.</summary>
    public string StudioEyebrow = "";

    /// <summary>A RECORD take is running: the in-song HUD counts notes played instead of score and streak.</summary>
    public bool Recording;

    public int RecordNotes, RecordTake;

    /// <summary>The chart editor is open: the in-song HUD shows the snap, the cursor's bar.beat and the part.</summary>
    public bool Editing;

    public string EditSnap = "", EditBar = "", EditInfo = "";

    /// <summary>The pause screen's title: PAUSED, or EDITOR for the editor's menu.</summary>
    public string PauseTitle = "PAUSED";

    /// <summary>A menu in a dialog over the screen's own (Hud.Dialog.cs), or null.</summary>
    public MenuDialog? Dialog;

    /// <summary>STUDIO's CREATE page is open: the side card shows what the music app is playing.</summary>
    public bool StudioLearn;
    public bool ControllerConnected;
    /// <summary>A controller sent input in the last moment: the pill flashes.</summary>
    public bool ControllerActive;
    public string BestLine = "";

    // Status toast ("Charted “Unholy”!", errors and hints). Age in seconds, for fading.
    public string Message = "";
    public string MessageSub = "";
    public double MessageAge;

    /// <summary>LEARN TO PLAY's line over the highway: what to do, or (Good) well done. Empty in any other song.</summary>
    public string Coach = "";
    public bool CoachGood;

    // The current menu (main, settings, pause, results).
    public IReadOnlyList<MenuItem> Menu = Array.Empty<MenuItem>();
    public int MenuIndex;

    // Setlist screen.
    public IReadOnlyList<SetlistRow> Setlist = Array.Empty<SetlistRow>();
    public int SetlistIndex;
    public int SetlistTotal;

    /// <summary>PLAY has no songs: the page shows its ways in (Menu) instead of a list.</summary>
    public bool SetlistEmpty;
    public SongDetail? Detail;

    /// <summary>The confirmation dialog over the screen (Hud.Confirm.cs), or null.</summary>
    public ConfirmView? Confirm;
    public string SetlistQuery = "";
    public string SetlistSort = "";

    /// <summary>The setlist's tabs (ALL, FAVORITES, the player's lists) and which one is on.</summary>
    /// <summary>Calibration and the first-time setup, one page layout: the header, the step, what to do (numbered points on a
    /// page to read first), and how a run is going.</summary>
    public string CalEyebrow = "SETTINGS", CalHeader = "CALIBRATE", CalStep = "", CalTitle = "", CalLede = "", CalStatus = "";
    public bool CalRunning, CalVideo;
    public IReadOnlyList<string> CalPoints = Array.Empty<string>();

    /// <summary>The gems falling in the picture step: seconds until each crosses the line, and whether it's one to only watch.</summary>
    public List<(float Until, bool Watch)> CalGems = new();

    /// <summary>A run's taps: how many dots there are (0: none shown), how many are lit, and seconds since the last tap.</summary>
    public int CalDots, CalTaps;
    public double CalTapAge;

    /// <summary>How far through a run (0..1), or -1 when none is on.</summary>
    public float CalProgress = -1;

    /// <summary>The controller test's lights, or null.</summary>
    public PadLights? CalPads;

    /// <summary>LEARN TO PLAY's picture of the lesson being played (Hud.Lesson.cs), or null.</summary>
    public LessonDemo? CalLesson;

    public IReadOnlyList<string> SetlistTabs = Array.Empty<string>();
    public int SetlistTab;

    /// <summary>The tab on: 0 ALL, 1 FAVORITES, 2 one of the player's lists (named <see cref="SetlistTabName"/>).</summary>
    public int SetlistTabKind;
    public string SetlistTabName = "";

    /// <summary>Songs on the tab's list that aren't on this PC.</summary>
    public int SetlistMissing;

    /// <summary>The LISTS panel is open over the setlist (its rows are <see cref="Menu"/>), for this song.</summary>
    public bool ListsOpen;
    public string ListsSong = "";

    /// <summary>First song shown in the setlist window (it scrolls to keep the selection visible).</summary>
    public int SetlistTop;

    /// <summary>The furthest down <see cref="SetlistTop"/> goes: 0 when every song fits.</summary>
    public int SetlistLastTop;

    // Part select: instrument, then difficulty, for one player.
    public string PartPlayer = "";
    public int PartStep;
    public IReadOnlyList<PartCard> PartCards = Array.Empty<PartCard>();
    public int PartIndex;
    public IReadOnlyList<PartRow> PartRows = Array.Empty<PartRow>();

    /// <summary>The song's goals at the focused difficulty.</summary>
    public IReadOnlyList<GoalHud> PartGoals = Array.Empty<GoalHud>();

    /// <summary>What to show it on: the menu's light over the venue rather than over the highway.</summary>
    public bool ShowPreview;

    /// <summary>The song the menu is playing ("Title · Artist"), or "".</summary>
    public string MenuMusic = "";
    public int PartDifficulty;

    /// <summary>The vocal line being picked ("◀ HARMONY 2 ▶") on a song with harmonies, else empty.</summary>
    public string PartLine = "";

    /// <summary>The modifiers in play ("120% SPEED  ·  MIRROR"), or "".</summary>
    public string ModsLabel = "";

    /// <summary>Racing a past run: "+1,250 VS YOUR BEST", or "". Ahead (1), level (0) or behind (-1).</summary>
    public string Ghost = "";
    public int GhostAhead;

    /// <summary>The tour's page, and a gig's outcome on the results (Hud.Tour.cs).</summary>
    public TourHud? Tour;
    public TourResultHud? TourResult;

    /// <summary>What each player who shows their inputs is pressing.</summary>
    public readonly List<InputView> Inputs = new();

    // A band on part select (Hud.Players.cs).
    /// <summary>"PLAYER 2: PRESS GREEN TO JOIN" while a seat is open and a device without one could take it; else "".</summary>
    public string JoinHint = "";

    /// <summary>Every taken seat in a band, in seat order (empty alone). Player 1's panel shows with three or more.</summary>
    public List<PartSeatHud> PartSeats = new();

    /// <summary>In a room, everyone's ready and this PC hosts: player 1's button says START THE SONG.</summary>
    public bool PartCanStart;

    // A band on stage: every seat's HUD beside its highway (empty alone; player 1's numbers are also HudModel's own).
    public List<SeatHud> Seats = new();

    /// <summary>A band's results: a card per seat, in seat order (empty alone).</summary>
    public List<SeatResultHud> ResultSeats = new();

    /// <summary>The result cards are a head to head, best first (the verdict names the winner).</summary>
    public bool ResultsVersus;

    /// <summary>Player 1's last streak milestone and how many there have been: the STREAK box pops on each.</summary>
    public int StreakMilestone, StreakSerial;

    // Explore: free songs, and the preview of player-shared charts.
    public IReadOnlyList<string> ExploreTabs = Array.Empty<string>();
    public int ExploreTab;
    public IReadOnlyList<ExploreRow> ExploreRows = Array.Empty<ExploreRow>();
    public int ExploreIndex;
    public int ExploreTop;

    /// <summary>EXPLORE's focus is on the selected item's buttons, not the list (the list's highlight dims).</summary>
    public bool ExploreFocused;
    public string ExploreQuery = "";
    public ExploreDetail? ExploreDetail;
    public string ExploreEmpty = "";

    /// <summary>The note beside the EXPLORE title ("RIFFOVER SOURCE · FREE SONGS · PLAYER CHARTS SOON").</summary>
    public string ExploreBadge = "";

    // Waiting for the music app to play the picked song.
    public string CueStatus = "";

    /// <summary>The app a picked song will be started in ("" = any).</summary>
    public string CueApp = "";

    /// <summary>The cue screen is waiting for an imported song's own audio to load, not for the music app.</summary>
    public bool CueLoading;

    /// <summary>Settings → ACCOUNT while signing in: the page's QR code (dark modules true), else null.</summary>
    public bool[,]? AccountQr;

    /// <summary>"riffover.com/link", shown under the QR code.</summary>
    public string AccountPage = "";

    /// <summary>The replay upload status line ("SCORES: UP TO DATE"), small on the results screen.</summary>
    public string AccountStatus = "";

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
    public float Health = Riffover.Game.Health.Start; // the crowd meter, 0..1
    public bool NoFail;
    public double SongProgress;
    public double SongTime;

    /// <summary>The vocal track to draw over the stage, or null with no one singing (Hud.Vocals.cs).</summary>
    public Game.Vocals.VocalTrackView? Vocals;

    /// <summary>How many highways are on stage (a singer has none, so it can be fewer than the seats).</summary>
    public int HighwayCount = 1;

    /// <summary>
    /// Harmonies sung by several players (one a PC, in a room): the other singers on the vocal track's guides, by guide
    /// (<see cref="Game.Vocals.VocalTrackView.GuideOf"/>), drawn in their seat's colour with their name; else empty.
    /// </summary>
    public Dictionary<int, (int Seat, string Name)> VocalGuideSingers = new();

    /// <summary>The singer's meters and feedback, drawn on the vocal track (they have no highway).</summary>
    public VocalSeatHud? VocalSeat;
    public double SongDuration;

    // The highway on screen (see StageScene.HighwayOnScreen), so hit feedback stays off the notes.
    public bool HighwayKnown;
    public Vector2 StrikeLeft, StrikeRight, HighwayFar;

    /// <summary>The middle of each rail's cap on screen (see StageScene.RailCapsOnScreen); the multiplier sits beside the left one.</summary>
    public bool RailsKnown;
    public Vector2 RailCapLeft, RailCapRight;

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
    public bool BindDrums;
    public string BindHint = "Esc cancels.";

    /// <summary>The button prompts along the bottom of the screen; empty while playing.</summary>
    public IReadOnlyList<Prompt> Prompts = Array.Empty<Prompt>();

    /// <summary>The prompts are a guitar's (its buttons, not keys), for key caps drawn outside the prompt bar.</summary>
    public bool GuitarPrompts;

    /// <summary>Plain help text, shown while playing (where there's no prompt bar).</summary>
    public string Help = "";
    public string Debug = "";
}

/// <summary>One seat's live numbers in a band, and where its highway is on screen.</summary>
public sealed class SeatHud
{
    public int Seat;

    /// <summary>Which highway is theirs, left to right (-1: none, they sing); slots skip the singer.</summary>
    public int Lane = -1;
    public string Label = "";

    /// <summary>In a room, where this player is (THIS PC, ONLINE · SAM, ON THIS NETWORK · SAM), in its own colour; empty otherwise.</summary>
    public string Where = "";
    public Color WhereInk = Colors.White;

    /// <summary>Another PC's player at the side in a room (StageScene.Focus): a quieter score panel, no callouts or multiplier box.</summary>
    public bool Faded;

    public int Score, Streak, Multiplier = 1, AccuracyPct;
    public bool SurgeActive;

    /// <summary>Dropped out: their crowd meter emptied with fail on, and the others play on.</summary>
    public bool Out;
    public bool HighwayKnown;
    public Vector2 StrikeLeft, StrikeRight, HighwayFar;
    public bool RailsKnown;
    public Vector2 RailCapLeft, RailCapRight;
    public string JudgeText = "", JudgeSub = "", BannerText = "";
    public Color JudgeColor = Colors.White;
    public int JudgeSerial, BannerSerial;
    public int StreakMilestone, StreakSerial;
}

/// <summary>The seat singing: its crowd meter, Surge, and phrase ratings and banners, shown on the vocal track.</summary>
public sealed class VocalSeatHud
{
    public float Health = 0.5f, SurgeMeter;
    public bool SurgeActive, Out;
    public string JudgeText = "", JudgeSub = "", BannerText = "";
    public Color JudgeColor = Colors.White;
    public int JudgeSerial, BannerSerial;

    /// <summary>The microphone's loudness (dBFS) while it listens; null for the virtual singer.</summary>
    public double? Listening;
}

/// <summary>One seat on part select: its step (0 instrument, 1 difficulty, 2 ready), focus, and what its device can play.</summary>
public sealed class PartSeatHud
{
    public int Seat;

    /// <summary>On a song with harmonies, the vocal line this seat is picking (◀ ▶) or will sing; else empty.</summary>
    public string Line = "";

    /// <summary>"KEYBOARD", "GUITAR", or a remote player's name.</summary>
    public string Device = "";
    public bool Remote;

    /// <summary>What a remote player's PC is doing instead of picking, e.g. "GETTING THE SONG · 40%"; else empty.</summary>
    public string RemoteNote = "";

    public int Step, Index, Difficulty;
    public IReadOnlyList<PartRow> Rows = Array.Empty<PartRow>();

    /// <summary>Per part card: whether this seat's device plays it.</summary>
    public IReadOnlyList<bool> CanPlay = Array.Empty<bool>();
}

/// <summary>A seat's card on a band's results: its label, results, and what happened to the score.</summary>
public sealed record SeatResultHud(int Seat, string Label, ResultsInfo Results, string Saved);

/// <summary>Custom-drawn control: meters, stars, spinners.</summary>
public partial class Drawn : Control
{
    public Action<Drawn>? Paint;

    public override void _Draw() => Paint?.Invoke(this);
}

/// <summary>
/// The game's 2D layer over the 3D stage, laid out like a console game's front end: big type on
/// the stage, a sliding amber focus band, fixed columns that never change size with their
/// content, and a button-prompt bar along the bottom. Built in code so there's no scene file to
/// keep in sync. Main calls Apply(model) every frame.
/// </summary>
public partial class Hud : CanvasLayer
{
    private static readonly string[] Difficulties = { "EASY", "MEDIUM", "HARD", "EXPERT", "EXPERT+" };

    /// <summary>One color per difficulty, for the note-density meters.</summary>
    /// <summary>Per difficulty, by <see cref="Riffover.Charts.Difficulty"/>. Expert+ (drums with 2x kick) is violet, set apart from the four.</summary>
    private static readonly Color[] DifficultyColors = { new("3ddc84"), new("ffd23f"), new("ff8a3d"), new("ff2e88"), new("b36bff") };

    // The layout grid, in the 1280×720 design space (the window scales it).
    private const float Margin = 64;
    private const float ContentTop = 140;
    private const float BarHeight = 48;
    private const float ColumnWidth = 456;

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
        view.Scrolled += d => Emit(UiKind.Scroll, 0, d);
    }

    private ColorRect _post = null!;
    private Label _help = null!, _debug = null!;

    // Screen transitions: each screen's group slides and fades in when it opens.
    private readonly Dictionary<Screen, Control> _groups = new();
    private Screen _shownScreen = (Screen)(-1);
    private double _screenAt = -10;

    // Prompt bar
    private Control _bar = null!;
    private HBoxContainer _barPrompts = null!;
    private Label _barPad = null!;
    private Control _barPadRow = null!;
    private Drawn _barDot = null!;
    private string _barKey = "";

    // Toast
    private PanelContainer _toast = null!;
    private Label _toastText = null!, _toastSub = null!;

    // Main menu
    private Control _menu = null!;
    private MenuView _menuList = null!;
    private Label _musicLine = null!;
    private Label _npEyebrow = null!, _npArtist = null!, _npHint = null!, _npStatus = null!;
    private Marquee _npTitle = null!;
    private Drawn _npDot = null!;
    private Color _npStatusColor = Brand.Green;
    private Label _buildBadge = null!;
    private Label _accountTag = null!;

    // Setlist
    private Control _setlist = null!;
    private Label _setCount = null!, _setEmpty = null!, _searchText = null!, _sortText = null!;
    private Control _setTools = null!, _emptyBox = null!;
    private readonly List<EmptyCard> _emptyCards = new();

    private const float EmptyCardGap = 22, EmptyCardHeight = 300;

    /// <summary>The empty setlist's cards: EXPLORE's blue, STUDIO's red, and yellow for what's already on this PC.</summary>
    private static readonly Color[] EmptyCardColors = { new("3d9dff"), new("ff4d5e"), new("ffd23f") };

    private sealed class EmptyCard
    {
        public PanelContainer Box = null!;
        public ColorRect Stripe = null!;
        public Label Eyebrow = null!, Title = null!, Body = null!, Action = null!;
        public PanelContainer Button = null!;
    }
    private Control _setClip = null!, _setRowsHost = null!, _detail = null!, _listsBox = null!, _setTabRow = null!;
    private HBoxContainer _setTabs = null!;
    private readonly List<(Control Tab, Label Text, ColorRect Line)> _setTabPool = new();
    private readonly List<Drawn> _rowHearts = new();
    private readonly List<Control> _rowHeaders = new();
    private Marquee _listsTitle = null!;
    private Label _listsHint = null!;
    private MenuView _listsMenu = null!;
    private FocusBand _setBand = null!;
    private readonly List<(Control Row, Marquee Title, Label Sub, Label Best, Label Tag)> _rowPool = new();
    private Drawn _setScroll = null!;
    private Label _dEyebrow = null!, _dArtist = null!, _dNote = null!, _dAction = null!, _dHint = null!, _dSource = null!;
    private Marquee _dTitle = null!;
    private readonly List<(Control Box, Label Value, Label Label)> _dStats = new();
    private readonly List<(Label Notes, Label Best, Drawn Meter)> _dRows = new();
    private float _setOffset;
    private int _setLastTop = -1;
    private readonly Dictionary<int, float> _setRowAt = new();
    private double _setMovedAt = double.NegativeInfinity;
    private float _setDim;

    // Settings
    private Control _settings = null!;
    private MenuView _settingsList = null!;
    private Control _settingsQrBox = null!;
    private Drawn _settingsQr = null!;
    private Label _settingsQrPage = null!;
    private bool[,]? _qrShown;
    private Label _settingsTitle = null!, _settingsEyebrow = null!;
    private readonly List<(Control Row, Label Text)> _settingsNotes = new();
    private const float CoverSize = 124;
    private PanelContainer _dCoverBox = null!;
    private TextureRect _dCover = null!;
    private TextureRect _settingsBackdrop = null!;
    private Label _settingsSelected = null!, _settingsName = null!, _settingsValue = null!, _settingsHint = null!;

    // Cue (waiting for the music app)
    private Control _cue = null!;
    private Label _cueTitle = null!, _cueArtist = null!, _cueStatus = null!, _cueEyebrow = null!;
    private readonly List<Label> _cueSteps = new();
    private Drawn _cueSpinner = null!;

    // Pause
    private Control _pause = null!;
    private MenuView _pauseList = null!;
    private Label _pauseTitle = null!, _pauseSong = null!;
    private Control _pauseHead = null!;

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
        BuildStudio(root);
        BuildSetlist(root);
        BuildPart(root);
        BuildExplore(root);
        BuildSettings(root);
        BuildCue(root);
        BuildLearn(root);
        BuildAnalyze(root);
        BuildIntro(root);
        BuildPlay(root);
        BuildVocals(root);
        BuildPause(root);
        BuildResults(root);
        BuildTour(root); // Hud.Tour.cs
        BuildBind(root);
        BuildCalibrate(root);
        BuildInputs(root); // SHOW MY INPUTS, on the highways
        BuildDialog(root); // over every screen, under a confirmation
        BuildConfirm(root); // over every screen, under the prompt bar and the toast
        BuildBar(root);
        BuildToast(root);

        _groups[Screen.Menu] = _menu;
        _groups[Screen.Studio] = _studio;
        _groups[Screen.Setlist] = _setlist;
        _groups[Screen.Part] = _part;
        _groups[Screen.Explore] = _explore;
        _groups[Screen.Settings] = _settings;
        _groups[Screen.Cue] = _cue;
        _groups[Screen.Analyzing] = _analyze;
        _groups[Screen.Paused] = _pause;
        _groups[Screen.Results] = _results;
        _groups[Screen.Binding] = _bind;
        _groups[Screen.Calibrate] = _cal;

        _help = Brand.Text("", Brand.Sans, 16, Brand.Faint);
        Brand.Shadow(_help, 6, 0.6f);
        Place(root, _help, Control.LayoutPreset.BottomLeft, new Vector2(28, -16), growUp: true);
        _debug = Brand.Text("", Brand.Sans, 14, new Color(1, 1, 1, 0.45f), HorizontalAlignment.Right);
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

    /// <summary>
    /// A fixed-size box: what's inside is laid out to it and can never make it grow, so nothing
    /// on screen moves when the content changes.
    /// </summary>
    private static (Control Box, VBoxContainer Col) Fixed(float width, float height, int sep = 6)
    {
        var box = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(width + 8, height), ClipContents = true };
        var col = Col(sep);
        col.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        col.OffsetRight = -8; // spare room: tracked caps run a little past their measured width
        box.AddChild(col);
        return (box, col);
    }

    /// <summary>Content for an in-between screen (learning, cueing): no box of its own; see <see cref="Strip"/>.</summary>
    private static PanelContainer Card(float width)
    {
        var p = new PanelContainer { CustomMinimumSize = new Vector2(width, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", new StyleBoxEmpty { ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 22, ContentMarginBottom = 22 });
        return p;
    }

    /// <summary>A full-width dark band behind a centered block, letterbox style, instead of a floating box.</summary>
    private static void Strip(Control group, Control content)
    {
        var strip = Paint(Vector2.Zero, d =>
        {
            var top = content.Position.Y;
            var h = content.Size.Y;
            d.DrawRect(new Rect2(0, top, d.Size.X, h), new Color(Brand.Ink, 0.84f));
            d.DrawRect(new Rect2(0, top, d.Size.X, 2), new Color(Brand.Amber, 0.85f));
            d.DrawRect(new Rect2(0, top + h - 1, d.Size.X, 1), new Color(1, 1, 1, 0.08f));
        });
        strip.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        group.AddChild(strip);
        group.MoveChild(strip, 0);
        content.Resized += strip.QueueRedraw;
        strip.Resized += strip.QueueRedraw;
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

    /// <summary>Wraps to at most <paramref name="lines"/> lines in a fixed height, cutting the rest with an ellipsis.</summary>
    private static Label Lines(Label l, float width, int lines)
    {
        Wrap(l, width);
        l.MaxLinesVisible = lines;
        l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        l.ClipText = true;
        // Room for exactly that many lines, counting the line spacing (the label fits whole lines only).
        var lineH = l.GetThemeFont("font").GetHeight(l.GetThemeFontSize("font_size")) + 4;
        l.CustomMinimumSize = new Vector2(width, lineH * lines + 2);
        return l;
    }

    private static Drawn Paint(Vector2 size, Action<Drawn> paint) => new() { CustomMinimumSize = size, Paint = paint, MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>A search field in the small cut: a dark box with a hairline border, like the site's Explore search.</summary>
    private static PanelContainer SearchField(Control text)
    {
        var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var s = Cut.Box(new Color(0, 0, 0, 0.3f), Cut.Sm, new Color(1, 1, 1, 0.15f));
        s.ContentMarginLeft = 12;
        s.ContentMarginRight = 12;
        s.ContentMarginTop = 7;
        s.ContentMarginBottom = 7;
        box.AddThemeStyleboxOverride("panel", s);
        box.AddChild(text);
        return box;
    }

    /// <summary>A one-pixel separator.</summary>
    private static ColorRect Hairline(float width, float alpha = 0.1f) =>
        new() { Color = new Color(1, 1, 1, alpha), CustomMinimumSize = new Vector2(width, 1), MouseFilter = Control.MouseFilterEnum.Ignore };

    private static Control Gap(float h) => new() { CustomMinimumSize = new Vector2(0, h), MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>
    /// Darkens the stage behind a screen's text: a gradient from each side toward the middle,
    /// so the stage still shows through where nothing's written.
    /// </summary>
    private static TextureRect Backdrop(Control group, float left, float right, float mid = -1)
    {
        var g = new Gradient();
        var ink = Brand.Ink;
        mid = mid >= 0 ? mid : Math.Min(left, right) * 0.25f;
        g.Offsets = new[] { 0f, 0.4f, 0.6f, 0.75f, 1f };
        g.Colors = new[] { new Color(ink, left), new Color(ink, left * 0.8f), new Color(ink, mid), new Color(ink, right * 0.8f), new Color(ink, right) };
        var tex = new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = g, Width = 256, Height = 4 },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        tex.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        group.AddChild(tex);
        return tex;
    }

    /// <summary>A screen's title block (eyebrow over big type) and the hairline under the header.</summary>
    private static Label Header(Control group, string eyebrow, string title, out HBoxContainer eyebrowRow)
    {
        var col = Col(0);
        eyebrowRow = Row(12);
        eyebrowRow.AddChild(Brand.Eyebrow(eyebrow));
        col.AddChild(eyebrowRow);
        var t = Brand.Text(title, Brand.Display, 54);
        Brand.Shadow(t, 10);
        col.AddChild(t);
        Place(group, col, Control.LayoutPreset.TopLeft, new Vector2(Margin, 26));
        var rule = new ColorRect { Color = new Color(1, 1, 1, 0.09f), MouseFilter = Control.MouseFilterEnum.Ignore };
        rule.AnchorRight = 1;
        rule.OffsetTop = 120;
        rule.OffsetBottom = 121;
        group.AddChild(rule);
        return t;
    }

    /// <summary>A small all-caps status with a colored dot in front, instead of a pill.</summary>
    private static (HBoxContainer Row, Drawn Dot, Label Text) Status(int size = 14)
    {
        var row = Row(8);
        var dot = Paint(new Vector2(8, 8), d =>
        {
            d.DrawCircle(new Vector2(4, 4), 6.5f, new Color(1, 1, 1, 0.22f));
            d.DrawCircle(new Vector2(4, 4), 4, Colors.White);
        });
        dot.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(dot);
        var text = Brand.Text("", Brand.Tracked, size);
        text.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(text);
        return (row, dot, text);
    }

    private static void SetStatus(Drawn dot, Label text, string value, Color color)
    {
        text.Text = value;
        text.AddThemeColorOverride("font_color", color);
        dot.SelfModulate = color;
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

    /// <summary>A note-density bar: how busy this difficulty is next to the busiest one.</summary>
    private static void DrawMeter(Drawn d, float fraction, Color color)
    {
        var h = d.Size.Y;
        d.DrawRect(new Rect2(0, 0, d.Size.X, h), new Color(1, 1, 1, 0.08f));
        if (fraction > 0)
        {
            d.DrawRect(new Rect2(0, 0, d.Size.X * Math.Clamp(fraction, 0, 1), h), color);
        }
    }

    // --- Prompt bar ----------------------------------------------------------------

    private void BuildBar(Control root)
    {
        _bar = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _bar.AnchorTop = _bar.AnchorBottom = _bar.AnchorRight = 1;
        _bar.OffsetTop = -BarHeight;
        root.AddChild(_bar);

        var bg = Paint(Vector2.Zero, d =>
        {
            d.DrawRect(new Rect2(Vector2.Zero, d.Size), new Color(Brand.Ink, 0.86f));
            d.DrawRect(new Rect2(0, 0, d.Size.X, 1), new Color(1, 1, 1, 0.1f));
        });
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _bar.AddChild(bg);

        _barPrompts = Row(26);
        _barPrompts.AnchorTop = _barPrompts.AnchorBottom = 0.5f;
        _barPrompts.OffsetLeft = Margin - 16;
        _barPrompts.GrowVertical = Control.GrowDirection.Both;
        _bar.AddChild(_barPrompts);

        var pad = Status(13);
        _barDot = pad.Dot;
        _barPad = pad.Text;
        pad.Row.AnchorLeft = pad.Row.AnchorRight = 1;
        pad.Row.AnchorTop = pad.Row.AnchorBottom = 0.5f;
        pad.Row.GrowHorizontal = Control.GrowDirection.Begin;
        pad.Row.GrowVertical = Control.GrowDirection.Both;
        pad.Row.OffsetRight = -28;
        _bar.AddChild(pad.Row);
        _barPadRow = pad.Row;
    }

    /// <summary>What clicking a prompt does: the same as pressing it, where the mouse has a way in.</summary>
    private UiKind? PromptClick(string key) => key.ToLowerInvariant() switch
    {
        "enter" or "green" => UiKind.Play,
        "esc" or "red" => UiKind.Back,
        "tab" or "orange" when _m.Screen == Screen.Setlist => UiKind.Sort,
        "f3" or "orange" when _m.Screen == Screen.Part => UiKind.Mods,
        _ => null,
    };

    private void ApplyBar()
    {
        var m = _m;
        _bar.Visible = m.Prompts.Count > 0;
        if (!_bar.Visible)
        {
            return;
        }

        var key = m.Screen + ":" + string.Join("|", m.Prompts);
        if (key != _barKey)
        {
            _barKey = key;
            foreach (var child in _barPrompts.GetChildren())
            {
                _barPrompts.RemoveChild(child); // out of the row's width now, not at the end of the frame
                child.QueueFree();
            }

            foreach (var p in m.Prompts)
            {
                var item = Row(8);
                item.AddChild(Glyphs.Make(p.Key, 28));
                var label = Brand.Text(p.Label, Brand.SansBold, 17, Brand.Paper);
                label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                item.AddChild(label);
                if (PromptClick(p.Key) is { } click)
                {
                    Clickable(item, () => Emit(click));
                }

                _barPrompts.AddChild(item);
            }
        }

        var color = !m.ControllerConnected ? Brand.Faint : m.ControllerActive ? Brand.AmberHot : Brand.Green.Lightened(0.3f);
        SetStatus(_barDot, _barPad, m.ControllerLine, color);

        // Screens with many prompts (the setlist) would run into the controller status: drop the status then.
        var promptsEnd = _barPrompts.OffsetLeft + _barPrompts.GetCombinedMinimumSize().X;
        var padStart = _bar.Size.X + _barPadRow.OffsetRight - _barPadRow.GetCombinedMinimumSize().X;
        _barPadRow.Visible = promptsEnd + 24 <= padStart;
    }

    // --- Main menu -----------------------------------------------------------------

    private void BuildMenu(Control root)
    {
        _menu = Group(root);
        Backdrop(_menu, 0.78f, 0.7f);

        var head = Col(8);
        head.AddChild(new TextureRect
        {
            Texture = Brand.SvgTexture("res://assets/brand/wordmark.svg", 1000),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspect,
            CustomMinimumSize = new Vector2(420, 108),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var gems = Row(14);
        gems.AddChild(Paint(new Vector2(122, 14), d =>
        {
            DrawGemRow(d, 1);
        }));
        var tag = Brand.Text("PLAY ALONG TO ANY SONG ON YOUR PC", Brand.Tracked, 14, Brand.Dim);
        tag.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        gems.AddChild(tag);
        head.AddChild(gems);
        Place(_menu, head, Control.LayoutPreset.TopLeft, new Vector2(Margin - 6, 28));

        _menuList = new MenuView(MenuView.Look.Big, 520, Margin);
        WireMenu(_menuList);
        Place(_menu, _menuList, Control.LayoutPreset.TopLeft, new Vector2(Margin, 214));
        _musicLine = Ellipsis(Brand.Text("", Brand.Tracked, 13, Brand.Dim), 560);
        Place(_menu, _musicLine, Control.LayoutPreset.TopLeft, new Vector2(Margin, 636));

        // Top right: which development build this is, so nobody mistakes it for a finished game.
        _buildBadge = Brand.Text("", Brand.Tracked, 13, Brand.AmberHot, HorizontalAlignment.Right);
        Place(_menu, _buildBadge, Control.LayoutPreset.TopRight, new Vector2(-28, 22), growLeft: true);

        // Under it: who's signed in (signed out, the menu has a SIGN IN row instead).
        _accountTag = Brand.Text("", Brand.Tracked, 13, Brand.Dim, HorizontalAlignment.Right);
        Place(_menu, _accountTag, Control.LayoutPreset.TopRight, new Vector2(-28, 44), growLeft: true);
    }

    private void ApplyMenu()
    {
        var m = _m;
        _menuList.Apply(m.Menu, m.MenuIndex);

        _buildBadge.Visible = m.BuildBadge.Length > 0;
        _buildBadge.Text = "◆  " + m.BuildBadge;
        _accountTag.Visible = m.AccountName.Length > 0;
        _accountTag.Text = "SIGNED IN AS  " + m.AccountName;
        _musicLine.Visible = m.MenuMusic.Length > 0;
        _musicLine.Text = "PLAYING  " + m.MenuMusic;
    }

    // --- Setlist -------------------------------------------------------------------

    private const float SetRowHeight = SetlistWindow.RowHeight;
    private const float SetListHeight = SetlistWindow.Height;

    /// <summary>The most rows that can show: a list that's all one group, and the row cut off at its foot.</summary>
    private const int SetlistRows = (int)(SetListHeight / SetRowHeight) + 1;

    /// <summary>Where the song rows start: under the tabs (ALL, FAVORITES, the player's lists).</summary>
    private const float SetTop = 178;
    private const float SetListWidth = 690;

    private HBoxContainer _sortRow = null!;
    private bool _sortGuitar;

    private void BuildSetlist(Control root)
    {
        _setlist = Group(root);
        Backdrop(_setlist, 0.86f, 0.82f, 0.62f);
        Header(_setlist, "Your songs", "SETLIST", out var eyebrowRow);
        _setCount = Brand.Text("", Brand.Tracked, 15, Brand.Dim);
        eyebrowRow.AddChild(_setCount);

        // Search and sort, top right: plain type on an underline, fixed widths.
        var tools = Row(28);
        var search = SearchField(_searchText = Ellipsis(Brand.Text("", Brand.Mono, 17, Brand.Dim), 260));
        tools.AddChild(search);
        var sort = _sortRow = Row(10);
        sort.AddChild(Glyphs.Make("Tab", 22));
        _sortText = Ellipsis(Brand.Text("", Brand.Tracked, 15, Colors.White), 220);
        _sortText.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        sort.AddChild(_sortText);
        Clickable(sort, () => Emit(UiKind.Sort));
        tools.AddChild(sort);
        Place(_setlist, tools, Control.LayoutPreset.TopRight, new Vector2(-Margin, 66), growLeft: true);
        _setTools = tools;

        // The list: rows of big type, the focused one on the amber band that runs off the left edge.
        _setClip = new Control { ClipContents = true, MouseFilter = Control.MouseFilterEnum.Pass, CustomMinimumSize = new Vector2(SetListWidth + 40, SetListHeight) };
        _setClip.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true } mb && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                Emit(UiKind.Scroll, 0, mb.ButtonIndex == MouseButton.WheelUp ? -1 : 1);
                _setClip.AcceptEvent();
            }
        };
        _setBand = new FocusBand { CutSize = Cut.Lg, FlushLeft = true };
        _setBand.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _setClip.AddChild(_setBand);
        _setRowsHost = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _setRowsHost.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _setClip.AddChild(_setRowsHost);
        for (var i = 0; i < SetlistRows; i++)
        {
            _rowPool.Add(MakeSetRow(i));
        }

        Place(_setlist, _setClip, Control.LayoutPreset.TopLeft, new Vector2(0, SetTop));

        _setScroll = Paint(new Vector2(3, SetListHeight - 16), d =>
        {
            var last = _m.SetlistLastTop;
            if (last <= 0)
            {
                return;
            }

            d.DrawRect(new Rect2(Vector2.Zero, d.Size), new Color(1, 1, 1, 0.08f));
            var h = Math.Max(18, d.Size.Y * (_m.SetlistTotal - last) / _m.SetlistTotal);
            d.DrawRect(new Rect2(0, (d.Size.Y - h) * Math.Min(1, (float)_m.SetlistTop / last), d.Size.X, h), Brand.Amber);
        });
        Place(_setlist, _setScroll, Control.LayoutPreset.TopLeft, new Vector2(SetListWidth + 34, SetTop + 8));

        _setEmpty = Wrap(Brand.Text("", Brand.Sans, 20, Brand.Dim), 640);
        Place(_setlist, _setEmpty, Control.LayoutPreset.TopLeft, new Vector2(Margin, SetTop + 10));

        // Tabs on the header line, like EXPLORE's: ALL, FAVORITES, then the player's lists.
        var tabRow = Row(14);
        tabRow.AddChild(Glyphs.Make("◀", 22));
        _setTabs = Row(30);
        tabRow.AddChild(_setTabs);
        tabRow.AddChild(Glyphs.Make("▶", 22));
        Place(_setlist, tabRow, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop - 6));
        _setTabRow = tabRow;

        // No songs at all: a welcome, and three cards side by side for the ways to a first song. Not a menu: once
        // there's a song, the page is the list.
        _emptyBox = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _emptyBox.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _setlist.AddChild(_emptyBox);
        var welcome = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        welcome.AddThemeConstantOverride("separation", 6);
        var headline = Brand.Text("NOTHING TO PLAY YET", Brand.Display, 44);
        Brand.Shadow(headline, 8);
        welcome.AddChild(headline);
        welcome.AddChild(Wrap(Brand.Text("Every song you chart, download or bring lands here, ready to pick a part and go. Pick a way to your first one.", Brand.Sans, 19, Brand.Dim), 1152));
        Place(_emptyBox, welcome, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop + 2));
        var cards = Row((int)EmptyCardGap);
        for (var i = 0; i < 3; i++)
        {
            cards.AddChild(MakeEmptyCard(i, _emptyCards));
        }

        Place(_emptyBox, cards, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop + 112));

        // The selected song: a fixed column on the right. Long titles scroll; nothing resizes.
        var (box, d) = Fixed(ColumnWidth, 518, 2);
        _detail = box;
        _dEyebrow = Brand.Eyebrow("Selected");
        // The cover, when the song comes with one, beside its name.
        var top = Row(18);
        _dCoverBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(CoverSize, CoverSize), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin, Visible = false };
        _dCoverBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.06f) });
        _dCover = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _dCoverBox.AddChild(_dCover);
        top.AddChild(_dCoverBox);
        var names = Col(2);
        names.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        top.AddChild(names);
        d.AddChild(top);
        names.AddChild(_dEyebrow);
        names.AddChild(Gap(2));
        _dTitle = new Marquee(Brand.Text("", Brand.Display, 46), 0) { Active = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Brand.Shadow(_dTitle.Label, 8);
        names.AddChild(_dTitle);
        _dArtist = Brand.Text("", Brand.Sans, 20, Brand.Dim);
        _dArtist.ClipText = true;
        _dArtist.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        names.AddChild(_dArtist);
        d.AddChild(Gap(12));

        var stats = Row(0);
        for (var i = 0; i < 3; i++)
        {
            var cell = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(ColumnWidth / 3, 0) };
            cell.AddThemeConstantOverride("margin_left", i == 0 ? 0 : 16);
            var sc = Col(0);
            var v = Brand.Text("", Brand.Display, 30);
            v.ClipText = true;
            v.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            var l = Brand.Text("", Brand.Tracked, 13, Brand.Faint);
            sc.AddChild(v);
            sc.AddChild(l);
            cell.AddChild(sc);
            if (i > 0)
            {
                stats.AddChild(new ColorRect { Color = new Color(1, 1, 1, 0.1f), CustomMinimumSize = new Vector2(1, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
            }

            stats.AddChild(cell);
            _dStats.Add((cell, v, l));
        }

        d.AddChild(stats);
        d.AddChild(Gap(6));
        _dNote = Lines(Brand.Text("", Brand.SansBold, 15, Brand.AmberHot), ColumnWidth, 1);
        d.AddChild(_dNote);
        d.AddChild(Gap(6));

        var head = Row(12);
        foreach (var (text, w, align) in new[] { ("DIFFICULTY", 104f, HorizontalAlignment.Left), ("", 96f, HorizontalAlignment.Left), ("NOTES", 70f, HorizontalAlignment.Right), ("BEST", 0f, HorizontalAlignment.Right) })
        {
            var h = Brand.Text(text, Brand.Tracked, 13, Brand.Faint, align);
            h.CustomMinimumSize = new Vector2(w, 0);
            h.SizeFlagsHorizontal = w == 0 ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill;
            head.AddChild(h);
        }

        d.AddChild(head);
        d.AddChild(Hairline(ColumnWidth, 0.14f));
        for (var i = 0; i < 4; i++)
        {
            var r = Row(12);
            r.CustomMinimumSize = new Vector2(0, 30);
            var name = Brand.Text(Difficulties[i], Brand.Tracked, 15, Colors.White);
            name.CustomMinimumSize = new Vector2(104, 0);
            name.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(name);
            var diff = i;
            var meter = Paint(new Vector2(96, 4), dd =>
            {
                var notes = _m.Detail?.Notes ?? Array.Empty<int>();
                var max = 1;
                foreach (var n in notes)
                {
                    max = Math.Max(max, n);
                }

                DrawMeter(dd, diff < notes.Length ? notes[diff] / (float)max : 0, DifficultyColors[diff]);
            });
            meter.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(meter);
            var notes = Brand.Text("", Brand.Mono, 15, Brand.Dim, HorizontalAlignment.Right);
            notes.CustomMinimumSize = new Vector2(70, 0);
            notes.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            r.AddChild(notes);
            var best = Brand.Text("", Brand.SansBold, 16, Colors.White, HorizontalAlignment.Right);
            best.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            best.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            best.ClipText = true;
            r.AddChild(best);
            d.AddChild(r);
            d.AddChild(Hairline(ColumnWidth, 0.07f));
            _dRows.Add((notes, best, meter));
        }

        d.AddChild(Gap(6));
        var sourceRow = Row(12);
        _dSource = Brand.Text("", Brand.Mono, 13, Brand.Faint);
        _dSource.ClipText = true;
        _dSource.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _dSource.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        sourceRow.AddChild(_dSource);
        // Sharing charts is planned, not built: shown so it's clear where it will live.
        var share = Brand.Text("SHARE  ·  SOON", Brand.Tracked, 13, new Color(1, 1, 1, 0.3f));
        share.MouseFilter = Control.MouseFilterEnum.Pass;
        share.TooltipText = "Sharing charts on Riffover Explore is coming. Charts only, never the music.";
        sourceRow.AddChild(share);
        d.AddChild(sourceRow);

        d.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        var cta = Row(12);
        cta.AddChild(Glyphs.Make("Enter", 30));
        _dAction = Brand.Text("", Brand.Display, 34, Brand.Amber);
        cta.AddChild(_dAction);
        cta.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        Clickable(cta, () => Emit(UiKind.Play));
        d.AddChild(cta);
        _dHint = Lines(Brand.Text("", Brand.Sans, 16, Brand.Faint), ColumnWidth, 2);
        d.AddChild(_dHint);
        Place(_setlist, box, Control.LayoutPreset.TopRight, new Vector2(-Margin + 8, ContentTop), growLeft: true);

        // The LISTS panel (F3, or Orange on a guitar): in the detail column's place, for the selected song.
        var (lbox, ld) = Fixed(ColumnWidth, 518, 2);
        _listsBox = lbox;
        ld.AddChild(Brand.Eyebrow("Lists"));
        ld.AddChild(Gap(2));
        _listsTitle = new Marquee(Brand.Text("", Brand.Display, 40), ColumnWidth) { Active = true };
        Brand.Shadow(_listsTitle.Label, 8);
        ld.AddChild(_listsTitle);
        ld.AddChild(Gap(14));
        _listsMenu = new MenuView(MenuView.Look.Compact, ColumnWidth);
        WireMenu(_listsMenu);
        ld.AddChild(_listsMenu);
        ld.AddChild(Gap(10));
        _listsHint = Lines(Brand.Text("", Brand.Sans, 16, Brand.Faint), ColumnWidth, 3);
        ld.AddChild(_listsHint);
        Place(_setlist, lbox, Control.LayoutPreset.TopRight, new Vector2(-Margin + 8, ContentTop), growLeft: true);
    }

    private (Control Row, Marquee Title, Label Sub, Label Best, Label Tag) MakeSetRow(int slot)
    {
        var row = new Control { Size = new Vector2(SetListWidth, SetRowHeight) };
        Clickable(row, () => Emit(UiKind.SongActivate, _m.SetlistTop + slot), () => Emit(UiKind.SongHover, _m.SetlistTop + slot));
        var title = new Marquee(Brand.Text("", Brand.Display, 30), 410) { Position = new Vector2(Margin, 3) };
        title.Size = new Vector2(410, 44);
        row.AddChild(title);
        var sub = Brand.Text("", Brand.Sans, 16, Brand.Dim);
        sub.ClipText = true;
        sub.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        sub.Position = new Vector2(Margin, 40);
        sub.Size = new Vector2(410, 20);
        row.AddChild(sub);
        var best = Brand.Text("", Brand.Display, 22, Colors.White, HorizontalAlignment.Right);
        best.Position = new Vector2(SetListWidth - 230, 22);
        best.Size = new Vector2(200, 30);
        row.AddChild(best);
        var tag = Brand.Text("", Brand.Tracked, 13, Brand.Green, HorizontalAlignment.Right);
        tag.Position = new Vector2(SetListWidth - 200, 10);
        tag.Size = new Vector2(170, 14);
        row.AddChild(tag);
        // A favorite: a small heart left of the title, drawn (the display fonts have no heart).
        var heart = Paint(new Vector2(16, 14), d => DrawHeart(d, d.Modulate));
        heart.Position = new Vector2(Margin - 28, 20);
        heart.Size = new Vector2(16, 14);
        row.AddChild(heart);
        _rowHearts.Add(heart);
        _setRowsHost.AddChild(row);
        _rowHeaders.Add(MakeSetHeader());
        return (row, title, sub, best, tag);
    }

    /// <summary>A group's header over its first row: its name, a rule, and how many songs it has.</summary>
    private Control MakeSetHeader()
    {
        var header = new Control { Size = new Vector2(SetListWidth, SetlistWindow.HeaderHeight), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        var name = Brand.Text("", Brand.Tracked, 16, Brand.Amber);
        name.ClipText = true;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        name.Position = new Vector2(Margin, 8);
        name.Size = new Vector2(520, 20);
        header.AddChild(name);
        var count = Brand.Text("", Brand.Tracked, 14, Brand.Faint, HorizontalAlignment.Right);
        count.Position = new Vector2(SetListWidth - 110, 9);
        count.Size = new Vector2(80, 18);
        header.AddChild(count);
        header.AddChild(new ColorRect { Color = new Color(1, 1, 1, 0.1f), Position = new Vector2(Margin, SetlistWindow.HeaderHeight - 3), Size = new Vector2(SetListWidth - 30 - Margin, 1), MouseFilter = Control.MouseFilterEnum.Ignore });
        _setRowsHost.AddChild(header);
        return header;
    }

    /// <summary>A heart filling the control: two lobes and a point. Its color is the control's own SelfModulate.</summary>
    private static void DrawHeart(Drawn d, Color _)
    {
        var w = d.Size.X;
        var h = d.Size.Y;
        var c = d.SelfModulate;
        var r = w / 4;
        d.DrawCircle(new Vector2(r, r), r, c);
        d.DrawCircle(new Vector2(w - r, r), r, c);
        d.DrawColoredPolygon(new[] { new Vector2(0.2f, r * 1.25f), new Vector2(w - 0.2f, r * 1.25f), new Vector2(w / 2, h) }, c);
    }

    private float EmptyCardWidth => (1280 - Margin * 2 - EmptyCardGap * 2) / 3f;

    /// <summary>One of three cards side by side: the empty setlist's ways in, and the tour's gigs and boosts.</summary>
    private Control MakeEmptyCard(int i, List<EmptyCard> into)
    {
        var w = EmptyCardWidth;
        var c = new EmptyCard { Box = new PanelContainer { CustomMinimumSize = new Vector2(w, EmptyCardHeight) } };
        Clickable(c.Box, () => Emit(UiKind.Activate, i), () => Emit(UiKind.Hover, i));
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (var side in new[] { "left", "right" })
        {
            pad.AddThemeConstantOverride($"margin_{side}", 26);
        }

        pad.AddThemeConstantOverride("margin_top", 26);
        pad.AddThemeConstantOverride("margin_bottom", 24);
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        c.Stripe = new ColorRect { Color = EmptyCardColors[i], CustomMinimumSize = new Vector2(44, 4), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddChild(c.Stripe);
        col.AddChild(Gap(6));
        c.Eyebrow = Brand.Eyebrow("", EmptyCardColors[i]);
        col.AddChild(c.Eyebrow);
        c.Title = Ellipsis(Brand.Text("", Brand.Display, 38), w - 52);
        col.AddChild(c.Title);
        c.Body = Lines(Brand.Text("", Brand.Sans, 16, Brand.Dim), w - 52, 5);
        col.AddChild(c.Body);
        col.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        c.Button = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, MouseFilter = Control.MouseFilterEnum.Ignore };
        c.Action = Brand.Text("", Brand.Tracked, 14);
        c.Button.AddChild(c.Action);
        col.AddChild(c.Button);
        pad.AddChild(col);
        c.Box.AddChild(pad);
        into.Add(c);
        return c.Box;
    }

    /// <summary>The selected card is lit like the menus' amber band: amber fill, dark type, its button dark.</summary>
    private void ApplyEmptyCards(HudModel m, List<EmptyCard> cards)
    {
        var ink = new Color(0.04f, 0.03f, 0.06f);
        for (var i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            var item = i < m.Menu.Count ? m.Menu[i] : null;
            c.Box.Visible = item != null;
            if (item == null)
            {
                continue;
            }

            c.Box.Modulate = new Color(1, 1, 1, item.Enabled ? 1 : 0.5f);
            c.Button.Visible = item.Value.Length > 0;
            var on = i == m.MenuIndex;
            c.Box.AddThemeStyleboxOverride("panel", Cut.Box(on ? Brand.Amber : new Color(0.075f, 0.065f, 0.1f, 0.94f), Cut.Xl, on ? null : new Color(1, 1, 1, 0.14f)));
            c.Stripe.Color = on ? ink : EmptyCardColors[i];
            c.Eyebrow.Text = item.Badge;
            c.Eyebrow.AddThemeColorOverride("font_color", on ? new Color(ink, 0.7f) : EmptyCardColors[i]);
            c.Title.Text = item.Label;
            c.Title.AddThemeColorOverride("font_color", on ? ink : Colors.White);
            c.Body.Text = item.Hint;
            c.Body.AddThemeColorOverride("font_color", on ? new Color(ink, 0.78f) : Brand.Dim);
            c.Action.Text = item.Value + "  →";
            c.Action.AddThemeColorOverride("font_color", on ? Brand.Amber : Colors.White);
            var btn = Cut.Box(on ? ink : new Color(1, 1, 1, 0.12f), Cut.Xs + 2);
            btn.ContentMarginLeft = btn.ContentMarginRight = 14;
            btn.ContentMarginTop = 8;
            btn.ContentMarginBottom = 7;
            c.Button.AddThemeStyleboxOverride("panel", btn);
        }
    }

    private void ApplySetlistTabs(HudModel m)
    {
        while (_setTabPool.Count < m.SetlistTabs.Count)
        {
            var tab = Col(6);
            var text = Brand.Text("", Brand.Tracked, 15);
            tab.AddChild(text);
            var line = new ColorRect { Color = Brand.Amber, CustomMinimumSize = new Vector2(0, 3), MouseFilter = Control.MouseFilterEnum.Ignore };
            tab.AddChild(line);
            var index = _setTabPool.Count;
            Clickable(tab, () => Emit(UiKind.SetlistTab, index));
            _setTabs.AddChild(tab);
            _setTabPool.Add((tab, text, line));
        }

        for (var i = 0; i < _setTabPool.Count; i++)
        {
            var (tab, text, line) = _setTabPool[i];
            tab.Visible = i < m.SetlistTabs.Count;
            if (!tab.Visible)
            {
                continue;
            }

            var on = i == m.SetlistTab;
            text.Text = m.SetlistTabs[i];
            text.AddThemeColorOverride("font_color", on ? Colors.White : Brand.Faint);
            line.Color = on ? Brand.Amber : new Color(0, 0, 0, 0);
        }
    }

    private void ApplySetlist(double delta)
    {
        var m = _m;
        _emptyBox.Visible = m.SetlistEmpty;
        _setTools.Visible = !m.SetlistEmpty;
        _setTabRow.Visible = !m.SetlistEmpty;
        _listsBox.Visible = !m.SetlistEmpty && m.ListsOpen;
        if (m.ListsOpen)
        {
            _listsTitle.Text = m.ListsSong;
            _listsMenu.Apply(m.Menu, m.MenuIndex);
            _listsHint.Text = m.MenuIndex >= 0 && m.MenuIndex < m.Menu.Count ? m.Menu[m.MenuIndex].Hint : "";
        }

        ApplySetlistTabs(m);
        if (m.SetlistEmpty)
        {
            _setCount.Text = "·  NO SONGS YET";
            _setClip.Visible = _setScroll.Visible = _setEmpty.Visible = _detail.Visible = false;
            _setBand.Show(null);
            ApplyEmptyCards(m, _emptyCards);
            return;
        }

        var onList = m.SetlistTabKind > 0;
        var noSongs = m.SetlistTotal == 0 && m.SetlistQuery.Length == 0 && !onList;
        var empty = m.SetlistTotal == 0;
        _setCount.Text = noSongs ? "" : $"·  {m.SetlistTotal} SONG{(m.SetlistTotal == 1 ? "" : "S")}{(m.SetlistQuery.Length > 0 ? " MATCH" : "")}"
            + (m.SetlistMissing > 0 ? $"  ·  {m.SetlistMissing} NOT ON THIS PC" : "");
        _searchText.Text = m.SetlistQuery.Length > 0
            ? $"⌕ {m.SetlistQuery}{((int)(_clock * 2) % 2 == 0 ? "_" : " ")}"
            : "⌕ Type to search";
        _searchText.AddThemeColorOverride("font_color", m.SetlistQuery.Length > 0 ? Colors.White : Brand.Faint);
        _sortText.Text = $"SORT  ·  {m.SetlistSort}";
        if (m.GuitarPrompts != _sortGuitar)
        {
            // The key cap beside SORT follows what's in hand: Tab on the keyboard, START on a guitar.
            _sortGuitar = m.GuitarPrompts;
            var old = _sortRow.GetChild(0);
            _sortRow.RemoveChild(old);
            old.QueueFree();
            var cap = Glyphs.Make(_sortGuitar ? "start" : "Tab", 22);
            _sortRow.AddChild(cap);
            _sortRow.MoveChild(cap, 0);
        }
        _setClip.Visible = !empty;
        _setScroll.Visible = !empty;
        _setEmpty.Visible = empty;
        _detail.Visible = !empty && m.Detail != null && !m.ListsOpen;
        if (empty)
        {
            var tabName = m.SetlistTabName;
            var missing = m.SetlistMissing > 0
                ? $"\n\n{m.SetlistMissing} song{(m.SetlistMissing == 1 ? " is" : "s are")} on this list but not on this PC: get {(m.SetlistMissing == 1 ? "it" : "them")} from EXPLORE or STUDIO and {(m.SetlistMissing == 1 ? "it shows" : "they show")} up here."
                : "";
            _setEmpty.Text = onList && m.SetlistQuery.Length == 0
                ? (m.SetlistTabKind == 1
                    ? "No favorites yet.\n\nOn ALL, pick a song and press F3 (Orange on a guitar), then FAVORITES."
                    : $"Nothing in {tabName} yet.\n\nOn ALL, pick a song and press F3 (Orange on a guitar) to add it.") + missing
                : noSongs
                ? Riffover.Platform.Capabilities.MusicApp
                    ? "No songs yet.\n\nLearn one: play any song in your music app, then open STUDIO from the main menu, then CREATE, and choose AUTO CHART. Riffover listens once and charts it.\n\nOr grab free songs from EXPLORE, or point Settings → SONGS & MUSIC → SONGS FOLDER at charts you already have."
                    : "No songs yet.\n\nGrab free songs from EXPLORE: they play right here. Or point Settings → SONGS & MUSIC → SONGS FOLDER at charts you already have that came with their music."
                : $"No songs match “{m.SetlistQuery}”.\n\nBackspace to edit the search, Esc to clear it.";
            _setBand.Show(null);
            return;
        }

        // Each row under the ones before it, and under its group's header when it starts one.
        var y = new float[m.Setlist.Count];
        var at = 0f;
        for (var i = 0; i < y.Length; i++)
        {
            at += m.Setlist[i].Group.Length > 0 ? SetlistWindow.HeaderHeight : 0;
            y[i] = at;
            at += SetRowHeight;
        }

        // Scrolling eases: when the window moves, the rows start where they were and glide in.
        // Held down (a step every 75 ms), a full-row glide per step never settles and the list zips: fast steps only
        // nudge the rows a little and dim them, and they brighten back once the list stops.
        if (_setLastTop >= 0 && m.SetlistTop != _setLastTop)
        {
            var fast = _clock - _setMovedAt < 0.2;
            var step = Math.Sign(m.SetlistTop - _setLastTop);

            // How far the list really moved: a row that's in both the old window and the new one, before and after.
            var moved = (m.SetlistTop - _setLastTop) * SetRowHeight;
            for (var i = m.Setlist.Count - 1; i >= 0; i--)
            {
                if (_setRowAt.TryGetValue(m.SetlistTop + i, out var was))
                {
                    moved = was - y[i];
                    break;
                }
            }
            _setOffset = fast
                ? Math.Clamp(_setOffset + step * 14f, -20f, 20f)
                : Math.Clamp(_setOffset + moved, -SetRowHeight * 2, SetRowHeight * 2);
            if (fast)
            {
                _setDim = 1;
            }

            _setMovedAt = _clock;
        }

        _setLastTop = m.SetlistTop;
        _setRowAt.Clear();
        for (var i = 0; i < y.Length; i++)
        {
            _setRowAt[m.SetlistTop + i] = y[i];
        }

        _setOffset *= MathF.Exp(-(float)delta * 22f);
        if (MathF.Abs(_setOffset) < 0.5f)
        {
            _setOffset = 0;
        }

        if (_clock - _setMovedAt > 0.12)
        {
            _setDim *= MathF.Exp(-(float)delta * 14f);
        }

        _setRowsHost.Position = new Vector2(0, _setOffset);
        _setRowsHost.Modulate = new Color(1, 1, 1, 1 - 0.4f * _setDim);
        var ink = new Color(0.04f, 0.03f, 0.06f);
        for (var i = 0; i < _rowPool.Count; i++)
        {
            var (row, title, sub, best, tag) = _rowPool[i];
            row.Visible = i < m.Setlist.Count;
            var header = _rowHeaders[i];
            header.Visible = row.Visible && m.Setlist[i].Group.Length > 0;
            if (!row.Visible)
            {
                continue;
            }

            var r = m.Setlist[i];
            row.Position = new Vector2(0, y[i]);
            if (header.Visible)
            {
                header.Position = new Vector2(0, y[i] - SetlistWindow.HeaderHeight);
                header.GetChild<Label>(0).Text = r.Group;
                header.GetChild<Label>(1).Text = $"{r.GroupCount}";
            }

            var on = m.SetlistTop + i == m.SetlistIndex;
            title.Text = r.Title;
            title.Active = on;
            title.Label.AddThemeColorOverride("font_color", on ? ink : Colors.White);
            sub.Text = $"{r.Artist}  ·  {r.Detail}";
            sub.AddThemeColorOverride("font_color", on ? new Color(ink, 0.7f) : Brand.Dim);
            best.Text = r.Best;
            best.AddThemeColorOverride("font_color", on ? ink : r.Best == "NEW" ? Brand.Faint : r.Best.StartsWith("FULL COMBO", StringComparison.Ordinal) ? Brand.AmberHot : Colors.White);
            tag.Text = r.Current ? "●  PLAYING NOW" : "";
            var heart = _rowHearts[i];
            heart.Visible = r.Favorite;
            heart.SelfModulate = on ? ink : Brand.Hot;
            heart.QueueRedraw();
            tag.AddThemeColorOverride("font_color", on ? new Color(0.05f, 0.35f, 0.15f) : Brand.Green.Lightened(0.3f));
        }

        var sel = m.SetlistIndex - m.SetlistTop;
        _setBand.Show(sel >= 0 && sel < m.Setlist.Count
            ? new Rect2(0, y[sel] + _setOffset + 3, SetListWidth - 20, SetRowHeight - 6)
            : null);
        _setScroll.QueueRedraw();

        var det = m.Detail;
        if (det == null)
        {
            return;
        }

        _dEyebrow.Text = det.Downloaded ? (det.NowPlaying ? "●  PLAYING NOW" : "FREE SONG  ·  PLAYS RIGHT HERE")
            : det.OwnAudio ? det.HasCover ? "PLAYS ITS OWN AUDIO" : "IMPORTED  ·  PLAYS ITS OWN AUDIO"
            : det.NowPlaying ? "●  PLAYING NOW" : "SELECTED";
        _dEyebrow.AddThemeColorOverride("font_color", det.NowPlaying ? Brand.Green.Lightened(0.3f) : Brand.Amber);
        _dTitle.Text = det.Title;
        _dCoverBox.Visible = det.HasCover;
        _dCover.Texture = det.Cover;
        _dArtist.Text = det.Artist;
        for (var i = 0; i < _dStats.Count; i++)
        {
            var (_, value, label) = _dStats[i];
            value.Text = i < det.Stats.Length ? det.Stats[i].Value : "";
            label.Text = i < det.Stats.Length ? det.Stats[i].Label : "";
        }

        _dNote.Text = det.Note;
        _dSource.Text = det.Source;
        for (var i = 0; i < _dRows.Count; i++)
        {
            var (notes, best, meter) = _dRows[i];
            notes.Text = i < det.Notes.Length ? det.Notes[i].ToString() : "";
            best.Text = i < det.Bests.Length ? det.Bests[i] : "";
            best.AddThemeColorOverride("font_color", best.Text == "—" ? Brand.Faint : Colors.White);
            meter.QueueRedraw();
        }

        var app = m.CueApp.Length > 0 ? m.CueApp : "your music app";
        _dAction.Text = "PLAY IT";
        _dAction.AddThemeColorOverride("font_color", Brand.Amber);
        _dHint.Text = det.Downloaded
            ? "A downloaded song: it plays right here, no music app needed."
            : det.OwnAudio
            ? "Plays right here with its own audio, no music app needed."
            : det.NowPlaying
            ? $"Riffover pauses {app}, rewinds to the top and counts you in."
            : $"Then start this song in {app}. As soon as it plays, the show starts.";
    }

    // --- Settings ------------------------------------------------------------------

    private void BuildSettings(Control root)
    {
        _settings = Group(root);
        _settingsBackdrop = Backdrop(_settings, 0.86f, 0.8f, 0.55f);
        _settingsTitle = Header(_settings, "Tune it up", "SETTINGS", out var settingsEyebrow);
        _settingsEyebrow = (Label)settingsEyebrow.GetChild(0);
        _settingsList = new MenuView(MenuView.Look.Compact, 600, Margin);
        // 42px rows from ContentTop to the footer bar (at 672): twelve fit; a longer list scrolls.
        _settingsList.MaxRows = 12;
        WireMenu(_settingsList);
        Place(_settings, _settingsList, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop));

        // The focused setting, big, with what it does.
        var (box, col) = Fixed(ColumnWidth, 476, 4);
        _settingsSelected = Brand.Eyebrow("Selected");
        col.AddChild(_settingsSelected);
        _settingsName = Lines(Brand.Text("", Brand.Display, 38), ColumnWidth, 1);
        col.AddChild(_settingsName);
        _settingsValue = Lines(Brand.Text("", Brand.Display, 60, Brand.Amber), ColumnWidth, 1);
        _settingsValue.VerticalAlignment = VerticalAlignment.Center;
        col.AddChild(_settingsValue);
        col.AddChild(Gap(6));
        col.AddChild(Hairline(ColumnWidth));
        col.AddChild(Gap(10));
        _settingsHint = Wrap(Brand.Text("", Brand.Sans, 18, Brand.Dim), ColumnWidth);
        col.AddChild(_settingsHint);
        var notes = Col(10);
        col.AddChild(notes);
        for (var i = 0; i < Update.PatchNotes.MaxItems; i++)
        {
            var row = Row(12);
            var dot = Paint(new Vector2(8, 24), d => d.DrawCircle(new Vector2(4, 13), 3.5f, Brand.Amber));
            dot.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            row.AddChild(dot);
            var text = Wrap(Brand.Text("", Brand.Sans, 18, Brand.Paper), ColumnWidth - 20);
            row.AddChild(text);
            notes.AddChild(row);
            _settingsNotes.Add((row, text));
        }

        // Signing in: the sign-in page as a QR code, for a phone, beside where to type the code.
        var qrRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        qrRow.AddThemeConstantOverride("separation", 18);
        _settingsQr = Paint(new Vector2(QrSide, QrSide), DrawQr);
        qrRow.AddChild(_settingsQr);
        var qrText = Col(6);
        qrText.AddChild(Brand.Eyebrow("On your phone"));
        qrText.AddChild(Wrap(Brand.Text("Scan to open the sign-in page with the code filled in.", Brand.Sans, 16, Brand.Dim), ColumnWidth - QrSide - 18));
        _settingsQrPage = Brand.Text("", Brand.MonoTracked, 15, Brand.Paper);
        qrText.AddChild(_settingsQrPage);
        qrRow.AddChild(qrText);
        _settingsQrBox = qrRow;
        col.AddChild(qrRow);
        Place(_settings, box, Control.LayoutPreset.TopRight, new Vector2(-Margin + 8, ContentTop + 4), growLeft: true);
    }

    private const float QrSide = 168;

    /// <summary>Dark modules on a white card with a four-module quiet zone: phone cameras read that far more reliably than light-on-dark.</summary>
    private void DrawQr(Drawn d)
    {
        if (_qrShown is not { } qr)
        {
            return;
        }

        var n = qr.GetLength(0);
        var cells = n + 8;
        var cell = Mathf.Floor(QrSide / cells);
        var side = cell * cells;
        var origin = new Vector2(Mathf.Floor((QrSide - side) / 2), Mathf.Floor((QrSide - side) / 2));
        d.DrawRect(new Rect2(origin, new Vector2(side, side)), Colors.White);
        var dark = new Color("0b0b10");
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                if (qr[y, x])
                {
                    d.DrawRect(new Rect2(origin + new Vector2((x + 4) * cell, (y + 4) * cell), new Vector2(cell, cell)), dark);
                }
            }
        }
    }

    private void ApplySettings()
    {
        var m = _m;
        _settingsList.Apply(m.Menu, m.MenuIndex);
        _settingsBackdrop.Modulate = new Color(1, 1, 1, m.ShowPreview ? 0.3f : m.SettingsPreview ? 0.55f : 1);
        _settingsTitle.Text = m.SettingsPage.Length > 0 ? m.SettingsPage : "SETTINGS";
        _settingsEyebrow.Text = m.SettingsPageParent.Length > 0 ? m.SettingsPageParent : m.SettingsPage.Length > 0 ? "SETTINGS" : "TUNE IT UP";
        var item = m.MenuIndex >= 0 && m.MenuIndex < m.Menu.Count ? m.Menu[m.MenuIndex] : null;
        _settingsName.Text = item?.Label ?? "";
        _settingsSelected.Text = m.SettingsNotes != null ? m.SettingsNotesTitle.ToUpperInvariant() : "SELECTED";
        _settingsValue.Visible = m.SettingsNotes == null;
        _settingsHint.Visible = m.SettingsNotes == null;
        for (var i = 0; i < _settingsNotes.Count; i++)
        {
            var text = m.SettingsNotes != null && i < m.SettingsNotes.Count ? m.SettingsNotes[i] : "";
            _settingsNotes[i].Row.Visible = text.Length > 0;
            _settingsNotes[i].Text.Text = text;
        }

        var value = item == null || item.Value.Length == 0 ? "" : item.Adjustable ? $"◂ {item.Value} ▸" : item.Value;
        if (value != _settingsValue.Text)
        {
            // Long values ("◂ AUTO · MEDIUM ▸") step the font down to fit the column instead of cutting off.
            _settingsValue.Text = value;
            var size = 60;
            while (size > 32 && Brand.Display.GetStringSize(value, HorizontalAlignment.Left, -1, size).X > ColumnWidth)
            {
                size -= 4;
            }

            _settingsValue.AddThemeFontSizeOverride("font_size", size);
        }

        _settingsHint.Text = item?.Hint ?? "";
        _settingsQrBox.Visible = m.AccountQr != null;
        _settingsQrPage.Text = m.AccountPage.ToUpperInvariant();
        if (!ReferenceEquals(_qrShown, m.AccountQr))
        {
            _qrShown = m.AccountQr;
            _settingsQr.QueueRedraw();
        }
    }

    // --- Cue: waiting for the music app to play the picked song ---------------------

    private void BuildCue(Control root)
    {
        _cue = Group(root);
        var card = Card(760);
        var col = Col(8);
        _cueEyebrow = Brand.Eyebrow("Waiting for your music app");
        col.AddChild(_cueEyebrow);
        _cueTitle = Ellipsis(Brand.Text("", Brand.Display, 56), 716);
        col.AddChild(_cueTitle);
        _cueArtist = Brand.Text("", Brand.Sans, 20, Brand.Dim);
        col.AddChild(_cueArtist);
        _cueSpinner = Paint(new Vector2(716, 30), d =>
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
        col.AddChild(Gap(4));
        _cueStatus = Wrap(Brand.Text("", Brand.SansBold, 16, Brand.Faint), 716);
        col.AddChild(_cueStatus);
        card.AddChild(col);
        Place(_cue, card, Control.LayoutPreset.Center, new Vector2(0, -10), center: true);
        Strip(_cue, card);
    }

    // --- Pause ---------------------------------------------------------------------

    private void BuildPause(Control root)
    {
        _pause = Group(root);
        Backdrop(_pause, 0.92f, 0f);
        var col = Col(0);
        col.AddChild(Brand.Eyebrow("Show on hold"));
        _pauseTitle = Brand.Text("PAUSED", Brand.Display, 96);
        Brand.Shadow(_pauseTitle, 12);
        col.AddChild(_pauseTitle);
        _pauseSong = Ellipsis(Brand.Text("", Brand.SansBold, 18, Brand.Dim), 440);
        col.AddChild(_pauseSong);
        _pauseHead = col;
        Place(_pause, col, Control.LayoutPreset.TopLeft, new Vector2(Margin, 120));
        _pauseList = new MenuView(MenuView.Look.Big, 420, Margin);
        WireMenu(_pauseList);
        Place(_pause, _pauseList, Control.LayoutPreset.TopLeft, new Vector2(Margin, 330));
    }

    // --- Toast ---------------------------------------------------------------------

    private void BuildToast(Control root)
    {
        // A console-style notification: a dark slab with an amber edge, top right, over everything. It's square
        // where it meets its amber edge, cut at the bottom right, with the amber chip past the cut.
        _toast = new PanelContainer { CustomMinimumSize = new Vector2(420, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        var s = Cut.Box(new Color(Brand.Ink, 0.94f), Cut.Md, Brand.Amber, 0, flushTl: true);
        s.BorderWidthLeft = 4;
        s.ContentMarginLeft = 18;
        s.ContentMarginRight = 18;
        s.ContentMarginTop = 12;
        s.ContentMarginBottom = 12;
        s.ShadowColor = new Color(0, 0, 0, 0.5f);
        s.ShadowSize = 18;
        _toast.AddThemeStyleboxOverride("panel", s);
        Cut.AddChip(_toast, Cut.Md, () => Brand.Amber);
        var toastCol = Col(2);
        _toastText = Wrap(Brand.Text("", Brand.SansBold, 17, Brand.AmberHot), 380);
        _toastSub = Wrap(Brand.Text("", Brand.Sans, 16, Brand.Dim), 380);
        toastCol.AddChild(_toastText);
        toastCol.AddChild(_toastSub);
        _toast.AddChild(toastCol);
        Place(root, _toast, Control.LayoutPreset.TopRight, new Vector2(-28, 48), growLeft: true);
    }

    private void ApplyToast()
    {
        var m = _m;
        var show = m.Message.Length > 0 && m.Screen is Screen.Menu or Screen.Studio or Screen.Setlist && m.MessageAge < 9;
        _toast.Visible = show;
        if (!show)
        {
            return;
        }

        _toastText.Text = m.Message;
        _toastSub.Text = m.MessageSub;
        _toastSub.Visible = m.MessageSub.Length > 0;
        var fadeIn = (float)Math.Clamp(m.MessageAge / 0.25, 0, 1);
        var fadeOut = (float)Math.Clamp((9 - m.MessageAge) / 0.6, 0, 1);
        _toast.Modulate = new Color(1, 1, 1, fadeIn * fadeOut);
        var slide = 1 - MathF.Pow(1 - fadeIn, 3);
        _toast.Position = new Vector2(_toast.GetParentAreaSize().X - 28 - _toast.Size.X + (1 - slide) * 40, 48);
    }

    // --- Frame ---------------------------------------------------------------------

    private double _lastApply;

    public void Apply(HudModel model)
    {
        _m = model;
        var delta = Math.Clamp(_clock - _lastApply, 0, 0.1);
        _lastApply = _clock;
        var s = model.Screen;
        _menu.Visible = s == Screen.Menu;
        _studio.Visible = s == Screen.Studio;
        _setlist.Visible = s == Screen.Setlist;
        _part.Visible = s == Screen.Part;
        _explore.Visible = s == Screen.Explore;
        _settings.Visible = s == Screen.Settings;
        _cue.Visible = s == Screen.Cue;
        ApplyVocals();
        _learn.Visible = s is Screen.Learning or Screen.Cueing;
        _analyze.Visible = s == Screen.Analyzing;
        _intro.Visible = s == Screen.Intro;
        _play.Visible = s is Screen.Playing or Screen.Paused;
        _scoreHud.Visible = s is Screen.Playing or Screen.Paused or Screen.Intro;
        if (!_scoreHud.Visible)
        {
            HideSeatHuds(); // the band's other scores live on the root: off with the song (Hud.Players.cs)
        }
        _pause.Visible = s == Screen.Paused;
        _results.Visible = s == Screen.Results;
        _bind.Visible = s == Screen.Binding;
        _cal.Visible = s == Screen.Calibrate;
        _tourPage.Visible = s == Screen.Tour;
        ApplyTourResult();
        ApplyResultGoals();

        if (s != _shownScreen)
        {
            _shownScreen = s;
            _screenAt = _clock;
        }

        // Darken the stage behind menus; keep it bright while playing.
        var dim = s switch
        {
            Screen.Settings when model.ShowPreview => 0.15f,
            Screen.Playing or Screen.Intro => 0f,
            Screen.Menu => 0.22f,
            Screen.Paused => 0.35f,
            Screen.Setlist or Screen.Explore or Screen.Settings or Screen.Results or Screen.Part or Screen.Studio or Screen.Tour => 0.55f,
            Screen.Calibrate => 0.8f,
            _ => 0.45f,
        };
        ((ShaderMaterial)_post.Material).SetShaderParameter("dim", dim);

        switch (s)
        {
            case Screen.Menu:
                ApplyMenu();
                break;
            case Screen.Studio:
                ApplyStudio();
                break;
            case Screen.Setlist:
                ApplySetlist(delta);
                break;
            case Screen.Part:
                ApplyPart();
                break;
            case Screen.Tour:
                ApplyTour();
                break;
            case Screen.Explore:
                ApplyExplore(delta);
                break;
            case Screen.Settings:
                ApplySettings();
                break;
            case Screen.Cue:
                _cueTitle.Text = model.Title;
                _cueArtist.Text = model.Artist;
                _cueStatus.Text = model.CueStatus;
                if (model.CueLoading)
                {
                    _cueEyebrow.Text = "LOADING THE SONG'S AUDIO";
                    _cueSteps[0].Text = "Riffover is reading this song's own audio from your songs folder.";
                    _cueSteps[1].Text = "It counts you in as soon as it's ready.";
                    break;
                }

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
                _playTitle.GetParent<Control>().Visible = model.Seats.Count < 3; // a band of three or four hides it (Hud.Players.cs)
                ApplyPlay();
                break;
            case Screen.Paused:
                ApplyPlay();
                _playTitle.GetParent<Control>().Visible = false;
                _pauseTitle.Text = model.PauseTitle;
                _pauseSong.Text = model.Title.Length > 0 ? $"{model.Title}  ·  {model.Artist}" : "";
                _pauseList.Apply(model.Menu, model.MenuIndex);
                // A longer menu (the DIFFICULTY row) moves everything up, clear of the footer.
                var lift = model.Menu.Count switch { > 7 => 104, > 5 => 56, _ => 0 };
                var tight = model.Menu.Count > 8; // nine rows: the title gives way too
                _pauseTitle.AddThemeFontSizeOverride("font_size", tight ? 60 : 96);
                _pauseHead.Position = new Vector2(_pauseHead.Position.X, 120 - lift);
                _pauseList.Position = new Vector2(_pauseList.Position.X, 330 - lift - (tight ? 48 : 0));
                break;
            case Screen.Results:
                ApplyResults();
                break;
            case Screen.Calibrate:
                ApplyCalibrate();
                break;
            case Screen.Binding:
                _bindPrompt.Text = model.BindPrompt;
                _bindPrompt.AddThemeColorOverride("font_color",
                    model.BindLane is >= 0 and < 5 ? (model.BindDrums ? Stage.StageScene.DrumColors : Stage.StageScene.LaneColors)[model.BindLane] : Colors.White);
                _bindEyebrow.Text = model.BindDrums ? "BIND YOUR DRUMS" : "BIND YOUR GUITAR";
                _bindHint.Text = model.BindHint;
                break;
        }

        ApplyCoach();
        ApplyInputs();
        ApplyDialog();
        ApplyConfirm();
        ApplyToast();
        ApplyBar();
        _help.Visible = !_bar.Visible;
        _help.Text = model.Help;
        _debug.Text = model.Debug;
    }

    public override void _Process(double delta)
    {
        _clock += delta;

        // A quick slide and fade as each screen opens.
        if (_groups.TryGetValue(_m.Screen, out var group))
        {
            var t = (float)Math.Clamp((_clock - _screenAt) / 0.22, 0, 1);
            var e = 1 - MathF.Pow(1 - t, 3);
            group.Modulate = new Color(1, 1, 1, e);
            group.Position = new Vector2((1 - e) * -28, 0);
        }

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
                _resSections.QueueRedraw();
                break;
        }
    }

    private static string Time(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }
}
