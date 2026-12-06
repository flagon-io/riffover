using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Audio;
using Riffover.Bridge;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Stage;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// The show runner. Menus (main, setlist, settings) lead into one of two flows:
///
///   AUTO CHART (STUDIO → CREATE): now-playing track → rewind → Learning (listen to the whole song) → Analyzing → menu
///   PLAY:  Intro (pause the app, rewind, count-in, play) → Playing ⇄ Paused → Results
///
/// Your music app is the jukebox: whichever app Windows' media controls show (or the one pinned
/// in Settings). Nothing happens to it unless the player asks: learning and playing always
/// start from a menu choice. While a song is in progress the bridge is locked to the app playing it.
/// Downloaded free songs are the exception: they play in the game's own player, which the bridge
/// switches to for them (Main.Local.cs), through the same flows.
/// Menu input lives in Main.Menus.cs, the HUD model in Main.Hud.cs.
/// </summary>
public partial class Main : Node
{
    private enum Phase
    {
        Menu,
        Studio,
        Setlist,
        Part,
        Explore,
        Settings,
        Cue,
        Learning,
        Analyzing,
        Intro,
        Playing,
        Paused,
        Results,
        Binding,
        Editor,
        Calibrate,
    }

    private enum IntroStage
    {
        Pausing,
        Counting,
        Starting,
    }

    private enum LearnStage
    {
        Rewinding,
        Listening,
    }

    private const double PauseSettleSec = 0.35;
    private const double PauseGiveUpSec = 1.5;
    /// <summary>A beat of quiet between the intro card and the first count-in click.</summary>
    private const double CountLeadSec = 0.6;

    // Track changes must hold this long before we act: SMTC publishes title/artist/position
    // separately, so a track change briefly shows half-updated metadata.
    private const double TrackSettleSec = 0.6;

    // Learning needs the whole song. Further in than this and we restart it first. Matches the
    // Previous button in most apps, which restarts the song only past ~3s (else goes back a track).
    private const double RewindToleranceSec = 3.5;
    private const double RewindGiveUpSec = 5.0;

    // Learning starts from the very top: only a song this close to 0:00 (and playing) is heard
    // as is; anything later is restarted first, so the intro is in the chart.
    private const double LearnFromTopSec = 0.75;

    // A title change this early in a learn pass is SMTC correcting stale metadata, not a skip.
    private const double MetadataCorrectionSec = 10;

    // A learn pass that heard at least this much of the song counts as complete.
    private const double CompleteCoverage = 0.9;

    // The music app paused under us for this long while playing: open the pause menu.
    private const double ExternalPauseSec = 0.35;

    private Settings _settings = null!;
    private Controls _controls = null!;
    private IMediaBridge _bridge = null!;
    private IAudioRecorder _recorder = null!;
    private readonly SongClock _clock = new();
    private readonly Judge _judge = new();
    private readonly Health _health = new();
    private bool _failPending;

    /// <summary>No fail: the setting, or the build's default (on for dev builds and the editor).</summary>
    private bool NoFail => _settings.NoFail ?? (ThisBuild.IsDev || OS.HasFeature("editor"));
    private Crowd _crowd = null!;
    private StageScene _stage = null!;
    private Hud _hud = null!;
    private Scores _scores = null!;

    private IReadOnlyList<SongEntry> _library = Array.Empty<SongEntry>();
    private HashSet<string> _learnedKeys = new();
    private bool _libraryDirty = true;

    private Phase _phase = Phase.Menu;
    private string _toast = "";
    private string _toastSub = "";
    private double _toastAt = -100;
    private ResultsInfo? _results;

    // Current song
    private Chart? _chart;
    private string _songKey = "";
    private MediaSnapshot _songSnap = MediaSnapshot.None;

    // Track-change debounce
    private string _candidateKey = "";
    private double _candidateSince;

    // Learning
    private LearnStage _learnStage;
    private double _rewindAt;
    private double _learnStartPos;
    private double _learnLatency;
    private double _notPlayingSince = -1;
    private Task? _rewindTask;
    private Task<LearnResult>? _learnTask;
    private LearnRequest? _learnRequest;

    // Intro
    private IntroStage _introStage;
    private double _countStartAt;
    private double _songStartAt;
    private double _beatLen;
    private int _clicksPlayed;
    private bool _playSent;
    private bool _resuming;
    private Task? _introCue;
    private double _introCueDoneAt = -1;
    private bool _introRestarted;
    private bool _cueSeekSent;

    // Playing
    private double _notPlayingSincePlay = -1;

    private IXboxOneGuitars _guitars = null!;

    /// <summary>Who's playing what. One seat today; built so more can join later.</summary>
    private readonly List<PlayerSlot> _players = new();
    private IGuitarExtras _extras = null!;

    private static double Now => Time.GetTicksUsec() / 1_000_000.0;
    private double OffsetSec => _settings.AudioOffsetMs / 1000.0;
    private double SongTimeAt(double local) => _clock.PositionAt(local) - OffsetSec;

    /// <summary>
    /// The song time the highway draws: judging time, plus the video offset and, with VSync, one screen refresh, since a
    /// frame shows up on screen at least a refresh after it's drawn. The audio offset keeps judging on the beat you hear;
    /// this keeps the gems crossing the line on it too. Every game we looked at keeps the two apart.
    /// </summary>
    private double RenderTimeAt(double local) => SongTimeAt(local) + VideoLeadSec;

    private double VideoLeadSec => _settings.VideoOffsetMs / 1000.0 + (_graphics.VSync ? _refreshSec : 0);

    /// <summary>One refresh of the screen the game is on, in seconds (60 Hz when it can't tell).</summary>
    private double _refreshSec = 1 / 60.0;
    private bool Settled => Now - _candidateSince >= TrackSettleSec;

    public override void _Ready()
    {
        if (ForwardDeepLink())
        {
            return; // another copy took the riffover:// link; this one is quitting
        }

        Input.UseAccumulatedInput = false;

        _settings = Settings.Load();
        Scores.Log = msg => GD.Print(msg);
        _scores = Scores.Load();
        _players.Add(new PlayerSlot(0, _settings.LastPart));
        _controls = new Controls(_settings);
        _judge.SetLeniency(_settings.Leniency);

        _stage = new StageScene { Name = "Stage" };
        AddChild(_stage);
        InitGraphics();
        _crowd = new Crowd { Name = "Crowd", VolumeDb = _settings.CrowdVolumeDb };
        AddChild(_crowd);
        _hud = new Hud { Name = "Hud" };
        AddChild(_hud);
        _hud.Ui += OnUi;

        var system = MediaBridgeFactory.Create();
        system.PinnedAppId = _settings.PinnedPlayerAppId;
        system.Start();
        InitCatalog(system);
        InitExplore();
        InitImport();
        _bridge = _switch; // the music app, or the game's own player for downloaded songs
        _recorder = AudioRecorderFactory.Create();
        _guitars = XboxOneGuitarsFactory.Create();
        _guitars.Start();
        _extras = GuitarExtrasFactory.Create(_guitars.Has);
        _extras.Start();
        StartUpdater();

        _judge.NoteHit += n =>
        {
            if (n.Open && !OnDrums)
            {
                _stage.HitOpen();
            }
            else
            {
                _stage.Hit(n.Lane);
            }
        };
        _judge.SurgePhraseCompleted += () =>
        {
            _crowd.Cheer();
            _stage.CrowdBurst(0.4f);
            Banner(_judge.SurgeReady ? "SURGE READY!" : "SURGE +25%");
        };
        _judge.SurgeChanged += on =>
        {
            if (on)
            {
                _crowd.Roar();
                _stage.CrowdBurst(1f);
                Banner("SURGE!");
            }
        };
        _judge.Judged += OnJudged;
        _judge.StreakMilestone += n =>
        {
            _crowd.Cheer(n >= 100 ? 1f : n >= 50 ? 0.6f : 0.35f);
            _stage.CrowdBurst(n >= 100 ? 1f : 0.6f);
            Banner($"{n} NOTE STREAK!");
        };
        _judge.SoloEnded += (hit, total, bonus) =>
        {
            if (hit == total)
            {
                _crowd.Cheer(1f);
                _stage.CrowdBurst(1f);
            }
            else if (hit * 2 >= total)
            {
                _crowd.Cheer(0.5f);
                _stage.CrowdBurst(0.5f);
            }

            Banner(hit == total ? $"PERFECT SOLO! +{bonus:N0}" : $"SOLO {hit * 100 / Math.Max(1, total)}%  +{bonus:N0}");
        };
        _judge.EndingSettled += (paid, points) =>
        {
            if (paid && points > 0)
            {
                _crowd.Roar();
                _stage.CrowdBurst(1f);
                Banner($"BIG FINISH! +{points:N0}");
            }
        };
        _judge.StreakBroken += lost =>
        {
            if (lost >= 15)
            {
                _crowd.Groan();
            }
        };

        InitTwoPlayer();
        InitAccount();
        InitSonglists();
        EnterMenu("", "");
        InitShot();
        InitDeepLinks();
    }

    public override void _ExitTree()
    {
        _guitars?.Dispose();
        _extras?.Dispose();
        _updater?.Dispose();
        _catalog?.Dispose();
        DisposeExplore();
        DisposeDeepLinks();
        DisposeAccount();
        _recorder?.Dispose();
        _bridge?.Dispose();
    }

    public override void _Notification(int what)
    {
        // Alt-tabbing out mid-song pauses, like any game should.
        if (what == NotificationApplicationFocusOut && _phase is Phase.Playing && _shot == null)
        {
            EnterPause(sendPause: true);
        }
    }

    // --- Input ---------------------------------------------------------------

    public override void _Input(InputEvent e)
    {
        _inInput = true;
        HandleInput(e, Now);
        _inInput = false;
    }

    private bool _inInput;

    /// <summary>Only Godot's own events are being dispatched through the viewport; the guitar poller's aren't.</summary>
    private void MarkHandled()
    {
        if (_inInput)
        {
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>
    /// Xbox One/Series guitars arrive from their own poller with the time each change happened; they go
    /// through the same path as Godot's joypad events, stamped with that time instead of now.
    /// </summary>
    private void DrainXboxOneGuitars()
    {
        while (_guitars.TryDequeue(out var g))
        {
            var e = new InputEventJoypadButton { Device = g.Device, ButtonIndex = g.Button, Pressed = g.Pressed };
            HandleInput(e, g.LocalTime);
        }
    }

    private void HandleInput(InputEvent e, double now)
    {
        TrackPadExtras(e);
        StampControllerInput(e);

        if (CalibrationRunning)
        {
            if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape })
            {
                LeaveCalibration();
            }
            else
            {
                _controls.Handle(e, now); // every strum, fret and Enter is a tap, timed as it arrived
            }

            MarkHandled();
            return;
        }

        if (_phase == Phase.Binding)
        {
            _controls.Handle(e, now);
            if (!_controls.IsBinding)
            {
                EnterSettings();
                Toast("Guitar bound", "Strum away.");
            }

            MarkHandled();
            return;
        }

        if (e is InputEventKey { Pressed: true } key && HandleGlobalKey(key))
        {
            MarkHandled();
            return;
        }

        if (IsMenuPhase)
        {
            // Two players: joining on part select, and whose keyboard or guitar it is (Main.TwoPlayer.cs).
            if ((e is InputEventKey { Pressed: true } playersKey && HandlePlayersKey(playersKey)) || HandlePlayersPadEvent(e))
            {
                MarkHandled();
                return;
            }

            if (e is InputEventKey { Pressed: true } menuKey && HandleMenuKey(menuKey))
            {
                MarkHandled();
                return;
            }

            // In EXPLORE, Start switches a downloaded song's chart and Select deletes it.
            if (_phase == Phase.Explore && e is InputEventJoypadButton { Pressed: true } explorePad
                && explorePad.ButtonIndex is JoyButton.Back or JoyButton.Start)
            {
                ExploreAction(explorePad.ButtonIndex == JoyButton.Start ? ExploreActionChart : ExploreActionDelete);
                MarkHandled();
                return;
            }

            // Select forgets and Start re-learns the highlighted setlist song (guitar or pad).
            if (SongsShown && e is InputEventJoypadButton { Pressed: true } pad
                && pad.ButtonIndex is JoyButton.Back or JoyButton.Start)
            {
                if (pad.ButtonIndex == JoyButton.Back)
                {
                    Forget();
                }
                else
                {
                    RelearnSelected();
                }

                MarkHandled();
                return;
            }

            if (HandleMenuPad(e))
            {
                MarkHandled();
                return;
            }

            // Guitars drive menus too: queued here, read in DrainMenuInputs.
            if (e is InputEventJoypadButton or InputEventJoypadMotion && _controls.Handle(e, now))
            {
                MarkHandled();
            }

            return;
        }

        if (_phase == Phase.Editor)
        {
            // The chart editor reads keys itself; the guitar's frets and strum still go through Controls.
            if (HandleEditorInput(e, now) || (e is InputEventJoypadButton or InputEventJoypadMotion && _controls.Handle(e, now)))
            {
                MarkHandled();
            }

            return;
        }

        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape })
        {
            OnEscapeInSong();
            MarkHandled();
            return;
        }

        // Start pauses too, on any player's guitar or pad (unless the binding wizard made it a fret).
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start } startPad && _phase is Phase.Intro or Phase.Playing
            && !FretOrStrumButton(JoyButton.Start) && PlayerOfDevice(startPad.Device) >= 0)
        {
            OnEscapeInSong();
            MarkHandled();
            return;
        }

        // Surge: Select on a guitar or pad, or Shift on the keyboard, for the player it belongs to. (Tilt is read per frame.)
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back } surgePad)
        {
            TryActivateSurgeFor(PlayerOfDevice(surgePad.Device));
            MarkHandled();
            return;
        }

        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Shift })
        {
            TryActivateSurgeFor(PlayerOfDevice(InputDevices.Keyboard));
            MarkHandled();
            return;
        }

        if (_controls.Handle(e, now))
        {
            MarkHandled();
        }
    }

    /// <summary>Xbox 360-style guitars put the whammy on the right stick's X and tilt on its Y (kept per player).</summary>
    private void TrackPadExtras(InputEvent e)
    {
        if (e is not InputEventJoypadMotion m || m.Device >= InputDevices.FirstXboxOne)
        {
            return;
        }

        var player = PlayerOfDevice(m.Device);
        if (player is not (0 or 1))
        {
            return;
        }

        if (m.Axis == JoyAxis.RightX)
        {
            _padWhammyBy[player] = Math.Clamp((m.AxisValue + 1) / 2, 0, 1); // rests at -1
        }
        else if (m.Axis == JoyAxis.RightY)
        {
            _padTiltBy[player] = Math.Clamp(-m.AxisValue, 0, 1);
        }
    }

    private void TryActivateSurge()
    {
        if (_phase != Phase.Playing)
        {
            return;
        }

        _replayRec?.Surge(SongTimeAt(Now));
        if (_judge.ActivateSurge())
        {
            GD.Print($"[surge] on at {SongTimeAt(Now):0.00}s");
        }
    }

    /// <summary>Per frame while playing: whammy to each player's judge, and tilting up starts their Surge.</summary>
    private void PollGuitarExtras()
    {
        for (var p = 0; p < (TwoPlaying ? 2 : 1); p++)
        {
            var judge = p == 0 ? _judge : _judge2;
            var extras = ExtrasPlayer == p;
            var whammy = Math.Max(extras ? _extras.Whammy : 0, _padWhammyBy[p]) > 0.5f;
            if (p == 0 && whammy != judge.Whammy)
            {
                _replayRec?.Whammy(SongTimeAt(Now), whammy);
            }

            judge.Whammy = whammy;
            var tilt = Math.Max(extras ? _extras.Tilt : 0, _padTiltBy[p]);
            if (!_tiltUpBy[p] && tilt > 0.6f)
            {
                _tiltUpBy[p] = true;
                TryActivateSurgeFor(p);
            }
            else if (_tiltUpBy[p] && tilt < 0.4f)
            {
                _tiltUpBy[p] = false;
            }
        }
    }

    /// <summary>"0.1.0-dev.42" on development builds, "0.1.0 (local)" otherwise: recorded in charts.</summary>
    private static string GameVersion => ThisBuild.Label;

    private bool IsMenuPhase => _phase is Phase.Menu or Phase.Studio or Phase.Setlist or Phase.Part or Phase.Explore or Phase.Settings or Phase.Cue or Phase.Paused or Phase.Results
        || (_phase == Phase.Calibrate && !CalibrationRunning);

    private bool HandleGlobalKey(InputEventKey key)
    {
        switch (key.PhysicalKeycode)
        {
            case Key.F3 when !key.Echo:
                _showDebug = !_showDebug;
                return true;
            case Key.F11 when !key.Echo:
            case Key.Enter when key.AltPressed && !key.Echo:
                ToggleFullscreen();
                return true;
            case Key.Bracketleft:
                AdjustOffset(key.ShiftPressed ? -25 : -5);
                return true;
            case Key.Bracketright:
                AdjustOffset(key.ShiftPressed ? 25 : 5);
                return true;
            default:
                return false;
        }
    }

    private void OnEscapeInSong()
    {
        switch (_phase)
        {
            case Phase.Learning:
                CancelLearning("Learning cancelled", "Nothing was saved.");
                break;
            case Phase.Intro or Phase.Playing when _edit is { Testing: true }:
                EndTest(); // TEST FROM HERE: straight back to the editor
                break;
            case Phase.Intro or Phase.Playing:
                EnterPause(sendPause: true);
                break;
        }
    }

    private void AdjustOffset(int ms)
    {
        _settings.AudioOffsetMs += ms;
        _settings.Save();
        Toast($"Audio offset {_settings.AudioOffsetMs:+0;-0;0} ms", "Notes early? Raise it. Late? Lower it.");
    }

    /// <summary>Player 1's part (the only seat for now; see <see cref="PlayerSlot"/>).</summary>
    private PlayerSlot Player1 => _players[0];

    private Part MyPart => Player1.Part;

    private bool OnDrums => MyPart.Instrument == Instrument.Drums;

    /// <summary>Bar lines of the chart being played (from its time signatures), for the stage.</summary>
    private List<double> _barLines = new();

    /// <summary>Load the chart's notes for my part into the judge, with the chart's HOPO rule and Surge phrases.</summary>
    private void LoadJudge(double playableFrom)
    {
        if (_rec != null)
        {
            LoadRecording();
            return;
        }

        var chart = _chart!;

        // Play a difficulty the part has: the nearest one (the easier on a tie; Expert+ falls back
        // to Expert). The setting keeps the player's choice for songs that have it.
        var have = chart.Difficulties(MyPart.Instrument);
        if (have.Count > 0 && !have.Contains(MyPart.Difficulty))
        {
            var nearest = have.OrderBy(d => Math.Abs((int)d - (int)MyPart.Difficulty)).ThenBy(d => d).First();
            Player1.Part = MyPart with { Difficulty = nearest };
        }

        var instrument = MyPart.Instrument;
        var difficulty = MyPart.Difficulty;
        _judge.SetLeniency(_settings.Leniency, difficulty, OnDrums);
        _judge.Load(chart.NotesFor(instrument, difficulty), playableFrom, chart.BeatLengthAt, hopos: !OnDrums,
            chart.HopoThreshold, chart.SurgeFor(instrument, difficulty) ?? SurgePlanner.Plan(chart, instrument));
        _judge.UseLanes(chart.LanesFor(instrument, difficulty), trillsAsTaps: !OnDrums);
        _judge.UseSolos(chart.SolosFor(instrument, difficulty));
        if (OnDrums)
        {
            _judge.UseFills(chart.FillsFor(instrument, difficulty));
        }

        var ending = chart.BigRockEndingsFor(instrument)?.FirstOrDefault();
        _judge.UseBigRockEnding(ending);
        _barLines = chart.BarLines();

        // What the stage marks on the highway: a lane strip on each lane with notes in a lane
        // marker (never the kick), the solos, the ending, and the fills (shown while Surge is ready).
        _zones.Clear();
        _inSolo = _inEnding = false;
        foreach (var lane in chart.LanesFor(instrument, difficulty) ?? new List<LaneMarker>())
        {
            var lanes = _judge.Notes.Where(n => lane.Contains(n.T) && !(OnDrums && n.Lane == Stage.StageScene.DrumKickLane) && !(n.Open && !OnDrums))
                .Select(n => n.Lane).Distinct();
            _zones.AddRange(lanes.Select(l => new Stage.StageZone(lane.T, lane.Len, Stage.ZoneKind.Lane, l)));
        }

        _zones.AddRange((chart.SolosFor(instrument, difficulty) ?? new List<Phrase>()).Select(p => new Stage.StageZone(p.T, p.Len, Stage.ZoneKind.Solo)));
        if (OnDrums)
        {
            _zones.AddRange((chart.FillsFor(instrument, difficulty) ?? new List<Phrase>()).Select(p => new Stage.StageZone(p.T, p.Len, Stage.ZoneKind.Fill)));
        }

        if (ending != null)
        {
            _zones.Add(new Stage.StageZone(ending.T, ending.Len, Stage.ZoneKind.Ending));
        }

        if (_edit != null)
        {
            _replayRec = null; // TEST FROM HERE is never a scored run
        }
        else
        {
            StartReplay(chart, playableFrom);
        }

        LoadSecondPlayer(chart, playableFrom);
    }

    private void SetPart(Part part)
    {
        Player1.Part = part;
        _settings.Remember(part);
    }

    private void Toast(string text, string sub)
    {
        _toast = text;
        _toastSub = sub;
        _toastAt = Now;
    }

    // --- Frame loop ----------------------------------------------------------

    public override void _Process(double delta)
    {
        _pacer.BeginIteration();
        _pacer.Precise = _phase is Phase.Intro or Phase.Playing || _edit is { Playing: true };
        DrainXboxOneGuitars();
        var now = Now;
        PollControllers(now);
        TickUpdater();
        TickCatalog();
        TickImport();
        TickDeepLinks();
        TickAccount();
        TickSonglists();
        TickGraphics(delta);
        var snap = _bridge.Current;
        TickExplore(snap);
        if (_libraryDirty && IsMenuPhase)
        {
            RefreshLibrary();
        }

        if (KeyOf(snap) != _candidateKey)
        {
            _candidateKey = KeyOf(snap);
            _candidateSince = now;
        }

        if (TickShot())
        {
            DriveStage(now);
            UpdateHud(_shot is "studio" or "studio-learn" or "studio-getchart" ? _songSnap : snap);
            return;
        }

        switch (_phase)
        {
            case Phase.Menu or Phase.Studio or Phase.Setlist or Phase.Part or Phase.Explore or Phase.Settings or Phase.Paused or Phase.Results:
                DrainMenuInputs();
                TickPendingStart(snap);
                break;
            case Phase.Cue:
                DrainMenuInputs();
                TickCue(snap, now);
                break;
            case Phase.Learning:
                TickLearning(snap, now);
                _controls.ClearQueue();
                break;
            case Phase.Analyzing:
                TickAnalyzing();
                _controls.ClearQueue();
                break;
            case Phase.Intro:
                TickIntro(snap, now);
                DrainPlayInputs();
                break;
            case Phase.Playing:
                TickPlaying(snap, now, delta);
                break;
            case Phase.Editor:
                TickEditor(snap, now);
                break;
            case Phase.Calibrate when CalibrationRunning:
                TickCalibration(now);
                break;
            case Phase.Calibrate:
                DrainMenuInputs();
                break;
        }

        DriveStage(now);
        UpdateHud(snap);
    }

    private void DrainPlayInputs()
    {
        // Replay the queue with the frets as they were at each input (a strum and a fret change
        // in the same frame are judged in the order they happened). Frets are held per device and
        // each input goes to its player's seat: with one player, every device is player 1's.
        var held = _controls.HeldBeforeQueue();
        var router = Router;
        _seat1.Part = MyPart;
        _seat2.Part = P2Part;
        while (_controls.TryDequeue(out var input))
        {
            var t = SongTimeAt(input.LocalTime);
            var player = router.Route(input, held, out var frets);
            if (player == 1)
            {
                if (!_seat2.Out)
                {
                    _seat2.Apply(input, t, frets, _settings.KeyboardTapMode);
                }

                continue;
            }

            if (player != 0)
            {
                continue; // a third device while two play
            }

            if (_rec?.Live is { } live)
            {
                RecordInput(live, input, t, frets); // RECORD: every input is a note, nothing is judged
                continue;
            }

            if (_seat1.Out)
            {
                continue;
            }

            // The replay gets exactly the calls the judge gets, in the same order (Online/Replay.cs).
            _replayRec?.Device(input.FromGuitar);
            switch (_seat1.Apply(input, t, frets, _settings.KeyboardTapMode))
            {
                case SeatCall.Strum:
                    _replayRec?.Strum(t, frets);
                    break;
                case SeatCall.TapOpen:
                    _replayRec?.TapOpen(t, frets);
                    break;
                case SeatCall.Tap:
                    _replayRec?.Tap(t, input.Lane, frets);
                    break;
                case SeatCall.Frets:
                    _replayRec?.Frets(t, frets);
                    break;
                case SeatCall.Held:
                    _replayRec?.Held(t, frets);
                    break;
            }
        }
    }

    private void OnJudged(Judgement j)
    {
        var ms = (int)Math.Round(j.OffsetSec * 1000);
        DuckOnJudgement(j.Kind, MyPart);
        if (_phase == Phase.Playing)
        {
            switch (j.Kind)
            {
                case JudgementKind.Perfect or JudgementKind.Good:
                    _health.Hit(_judge.SurgeActive);
                    break;
                case JudgementKind.Miss:
                    _health.Miss();
                    break;
                case JudgementKind.Overstrum:
                    _health.Overstrum();
                    break;
            }

            // Ending the song mid-judge would pull the chart out from under the judge: TickPlaying does it.
            // With two players, the one who emptied drops out and the song goes on (Main.TwoPlayer.cs).
            if (_health.Empty && !NoFail && _edit == null)
            {
                SeatEmptied(0);
            }
        }

        switch (j.Kind)
        {
            case JudgementKind.Perfect:
                ShowJudgement("PERFECT", j.Hopo ? "HAMMER-ON" : "", Brand.AmberHot);
                break;
            case JudgementKind.Good:
                ShowJudgement("GOOD", $"{Math.Abs(ms)} MS {(ms > 0 ? "LATE" : "EARLY")}", Colors.White);
                break;
            case JudgementKind.Miss:
                ShowJudgement("MISS", "", new Color("ff4d5e"));
                if (_settings.MissSounds)
                {
                    _crowd.Miss();
                }

                break;
            case JudgementKind.Overstrum:
                ShowJudgement("OVERSTRUM", "", new Color("ff4d5e"));
                if (_settings.MissSounds)
                {
                    _crowd.Miss();
                }

                break;
        }

        if (j.Kind is JudgementKind.Perfect or JudgementKind.Good && _judge.Streak is 10 or 20 or 30)
        {
            Banner($"{_judge.Multiplier}× MULTIPLIER");
        }
    }

    // --- Menu state ----------------------------------------------------------

    private void EnterMenu(string toast, string sub)
    {
        GD.Print($"[flow] menu: {toast} {sub}".TrimEnd());
        if (toast.Length > 0)
        {
            Toast(toast, sub);
        }

        EndRecording();
        EndEditor();
        _phase = Phase.Menu;
        DeactivateLocal();
        _bridge.LockedAppId = null; // follow whatever's playing again
        _chart = null;
        _judge.Load(Array.Empty<Note>(), 0);
        _clock.Reset();
        _controls.ClearQueue();
        _crowd.SongEnded();
        _libraryDirty = true;
        _menuSel.Remove(Phase.Menu); // land on the primary choice
    }

    /// <summary>Back to STUDIO (where learning starts) with a message: a learn that was cancelled or failed.</summary>
    private void EnterStudio(string toast, string sub)
    {
        EnterMenu(toast, sub);
        _phase = Phase.Studio;
        _studioLearn = true;
        _studioMade = null;
        _chartsList = false;
        _versionsKey = null;
        _versionOpen = null;
        _menuSel.Remove(Phase.Studio);
    }

    /// <summary>A chart was just made: STUDIO's "what next" page for it (PLAY IT, AUTO CHART AGAIN, and what's coming).</summary>
    private void EnterStudioMade(string title, string toast, string sub)
    {
        EnterStudio(toast, sub);
        _studioMade = (_songKey, title);
    }

    // --- Learning ------------------------------------------------------------

    private void BeginLearning(MediaSnapshot snap)
    {
        // A downloaded song is charted straight from its files: nothing to listen to.
        if (PlayingLocal && _localSong != null)
        {
            GenerateLocalChart(_localSong);
            return;
        }

        if (!_recorder.IsAvailable)
        {
            EnterStudio("Can't learn songs on this platform", _recorder.LastError ?? "");
            return;
        }

        if (!snap.TimelineOk)
        {
            EnterStudio(NoTimelineTitle(snap), NoTimelineHint);
            return;
        }

        _songKey = KeyOf(snap);
        _songSnap = snap;
        _bridge.LockedAppId = snap.AppId;
        _notPlayingSince = -1;
        _learnLatency = 0;
        _phase = Phase.Learning;

        var atTop = PositionNow(snap) <= LearnFromTopSec;
        var playing = snap.State == PlaybackState.Playing;
        if (!atTop || !playing)
        {
            // Rewind to 0:00 and/or press play, then start listening once the app confirms.
            _learnStage = LearnStage.Rewinding;
            GD.Print($"[flow] cueing {_songKey} from {PositionNow(snap):0.00}s (playing={playing})");
            _rewindAt = Now;
            var bridge = _bridge;
            _rewindTask = Task.Run(async () =>
            {
                if (!atTop)
                {
                    await bridge.RestartAsync();
                }

                if (!playing)
                {
                    await bridge.PlayAsync();
                }
            });
            return;
        }

        StartListening(snap);
    }

    private void StartListening(MediaSnapshot snap)
    {
        _learnStartPos = PositionNow(snap);
        if (!_recorder.Start(snap.AppId))
        {
            DiscardLearnAudio();
            EnterStudio("Couldn't start listening", _recorder.LastError ?? "");
            return;
        }

        _learnStage = LearnStage.Listening;
        GD.Print($"[flow] learning {_songKey} from {_learnStartPos:0.00}s of {snap.DurationSec:0.0}s, hearing {_recorder.Source}");
    }

    private void DiscardLearnAudio()
    {
        _recorder.Stop();
        _recorder.TakeClip(); // drop it
    }

    private static string NoTimelineTitle(MediaSnapshot snap) =>
        $"{(snap.AppName.Length > 0 ? snap.AppName : "This app")} doesn't report song position";

    private const string NoTimelineHint =
        "Riffover needs to know where the song is to line up the notes. Try a desktop player (browser players are hit or miss).";

    /// <summary>
    /// SMTC's position, extrapolated at most a second. An app's update timestamp can be stale
    /// right after a track change, and an unbounded extrapolation jumps to the end of the song.
    /// </summary>
    private static double PositionNow(MediaSnapshot snap)
    {
        if (snap.State != PlaybackState.Playing || snap.PositionUpdatedAt == DateTimeOffset.MinValue)
        {
            return snap.PositionSec;
        }

        var elapsed = Math.Clamp((DateTimeOffset.UtcNow - snap.PositionUpdatedAt).TotalSeconds, 0, 1.0);
        return snap.PositionSec + elapsed;
    }

    /// <summary>A different track has been playing for long enough to trust (see TrackSettleSec).</summary>
    private bool SongChanged(MediaSnapshot snap, double now) =>
        snap.HasTrack && KeyOf(snap) != _songKey && now - _candidateSince >= TrackSettleSec;

    private double LearnedThroughSec => _learnStartPos + _recorder.RecordedSeconds;

    private void CancelLearning(string banner, string sub)
    {
        DiscardLearnAudio();
        EnterStudio(banner, sub);
    }

    private void TickLearning(MediaSnapshot snap, double now)
    {
        var changedTrack = SongChanged(snap, now);

        if (_learnStage == LearnStage.Rewinding)
        {
            // A restart can briefly show the previous track (and then skip back), so only judge
            // the result once the rewind has finished.
            if (_rewindTask is { IsCompleted: false })
            {
                _rewindAt = now;
                return;
            }

            if (changedTrack)
            {
                EnterStudio("Song changed", "Choose AUTO CHART again on the song you want.");
            }
            else if (snap.State == PlaybackState.Playing && PositionNow(snap) <= RewindToleranceSec && now - _rewindAt > 0.25)
            {
                StartListening(snap);
            }
            else if (now - _rewindAt > RewindGiveUpSec)
            {
                EnterStudio($"Couldn't rewind “{_songSnap.Title}”", $"Restart it in {AppLabel(_songSnap)} from the beginning, then choose AUTO CHART.");
            }

            return;
        }

        if (!snap.TimelineOk)
        {
            CancelLearning(NoTimelineTitle(snap), NoTimelineHint);
            return;
        }

        if (_learnLatency == 0)
        {
            _learnLatency = _recorder.StartLatencySec;
        }

        if (changedTrack && _recorder.RecordedSeconds < MetadataCorrectionSec)
        {
            GD.Print($"[flow] track identity changed early ({_songKey} -> {KeyOf(snap)}); restarting learn");
            DiscardLearnAudio();
            BeginLearning(snap);
            return;
        }

        var duration = _songSnap.DurationSec;
        var through = LearnedThroughSec;
        var heardAll = duration > 0 && through >= duration - 0.75;
        var stopped = snap.State == PlaybackState.Stopped;

        if (heardAll || changedTrack || stopped)
        {
            // Hold the app here so autoplay doesn't roll into another song behind the player's back.
            _ = _bridge.PauseAsync();
            if (duration <= 0 || through >= duration * CompleteCoverage)
            {
                FinishLearning(_recorder.RecordedSeconds);
            }
            else
            {
                CancelLearning("Song ended early, so nothing was learned",
                    $"Heard {FormatTime(through)} of {FormatTime(duration)}. Let “{_songSnap.Title}” play all the way through to learn it.");
            }

            return;
        }

        if (snap.State != PlaybackState.Playing)
        {
            if (_notPlayingSince < 0)
            {
                _notPlayingSince = now;
            }
            else if (now - _notPlayingSince > 1.0)
            {
                CancelLearning("Paused while learning", "Choose AUTO CHART again and let it play all the way through.");
            }

            return;
        }

        _notPlayingSince = -1;
    }

    private void FinishLearning(double recorded)
    {
        var latency = _learnLatency > 0 ? _learnLatency : _recorder.StartLatencySec;
        GD.Print($"[flow] learned {_songKey}: heard {recorded:0.0}s, start {_learnStartPos:0.00}s, latency {latency * 1000:0}ms");
        _recorder.Stop();
        _learnLatency = 0;
        var clip = _recorder.TakeClip();
        if (clip == null)
        {
            EnterStudio("Couldn't build a chart", "No audio was heard from the music app.");
            return;
        }

        // The library's file for this song if it has one (re-learning), else a new one.
        var existing = SongLibrary.Find(_library, _songSnap.Artist, _songSnap.Title, _songSnap.DurationSec);
        if (existing != null)
        {
            KeepCurrentVersion(existing); // charting again makes a new version; the one it has is kept
        }

        _learnRequest = new LearnRequest(
            Audio: clip,
            ChartPath: SongLibrary.LearnPath(existing, _songSnap.Artist, _songSnap.Title, _songSnap.DurationSec, _songKey),
            Title: _songSnap.Title,
            Artist: _songSnap.Artist,
            DurationSec: _songSnap.DurationSec,
            StartOffsetSec: _learnStartPos + latency,
            Source: new SourceMedia
            {
                Title = _songSnap.Title,
                Artist = _songSnap.Artist,
                Album = _songSnap.Album,
                DurationSec = _songSnap.DurationSec,
                App = PlayerApps.DisplayName(_songSnap.AppId),
            },
            GameVersion: GameVersion,
            DebugName: _settings.KeepRecordings ? ChartLibrary.Slug(_songKey) : null);
        _learnTask = LearnRunner.RunAsync(_learnRequest);
        _phase = Phase.Analyzing;
    }

    private void TickAnalyzing()
    {
        if (_learnTask is not { IsCompleted: true })
        {
            return;
        }

        var result = _learnTask.Result;
        var request = _learnRequest!;
        _learnTask = null;

        if (result.Ok)
        {
            KeepNewVersion(request.ChartPath);
        }

        if (result.Ok && request.Source.App == CatalogAppName)
        {
            _libraryDirty = true;
            EnterStudioMade(request.Title, $"Charted “{Short(request.Title)}”!", "A fresh chart from Riffover's charter is the version PLAY uses now; the hand-made one is kept in VERSIONS.");
        }
        else if (result.Ok)
        {
            _libraryDirty = true;
            EnterStudioMade(request.Title, $"Charted “{Short(request.Title)}”!", "It's in your setlist on all four difficulties. PLAY IT now, or AUTO CHART AGAIN for another version.");
        }
        else
        {
            EnterStudio("Couldn't build a chart", result.Message);
        }
    }

    // --- Intro ---------------------------------------------------------------

    private void BeginIntro(MediaSnapshot snap)
    {
        if (!snap.TimelineOk)
        {
            EnterMenu(NoTimelineTitle(snap), NoTimelineHint);
            return;
        }

        if (_rec != null)
        {
            BeginRecordIntro(snap); // RECORD: a take, not a scored run
            return;
        }

        // The player may have switched to their music app to start the song, and Windows only
        // sends Xbox One guitars to the window in front. Come back to the front for the show.
        DisplayServer.WindowMoveToForeground();

        var song = FindSong(snap);
        if (song == null)
        {
            EnterMenu($"“{snap.Title}” isn't in your setlist", "Chart it in STUDIO first.");
            return;
        }

        var chart = ChartLibrary.TryLoad(song.Path, out var error);
        if (chart == null)
        {
            EnterMenu("Couldn't load chart", error ?? "");
            return;
        }

        _playingVersion = VersionInUse(song);

        // Never start a part the chart doesn't have (an older chart, or a part added since):
        // that would be an empty highway and a zero score saved over nothing. Pick again instead.
        if (!chart.Has(MyPart.Instrument))
        {
            var info = Instruments.Info(MyPart.Instrument);
            var (title, why) = Instruments.Explain(Instruments.StateOf(song, MyPart.Instrument) is var st && st == PartState.Ready ? PartState.NotInChart : st, info);
            GD.Print($"[flow] {song.TrackKey} has no {MyPart.Instrument} part ({title}); back to part select");
            EnterPartSelect(song, Phase.Menu);
            Toast($"{info.Name}: {title.ToLowerInvariant()}", why);
            return;
        }

        GD.Print($"[flow] intro {song.TrackKey} from {snap.AppName} ({MyPart}, {_settings.Leniency})");
        StartIntro(chart, song.TrackKey, snap);
    }

    /// <summary>The count-in for <paramref name="chart"/>: the song restarts in the app (or the game's player), pauses, then counts in.</summary>
    private void StartIntro(Chart chart, string key, MediaSnapshot snap)
    {
        _chart = chart;
        _songKey = key;
        _songSnap = snap;
        _bridge.LockedAppId = snap.AppId;
        _results = null;
        _resuming = false;
        _phase = Phase.Intro;
        _introStage = IntroStage.Pausing;
        _clicksPlayed = 0;
        _playSent = false;
        _clock.Reset();
        _judge.SetLeniency(_settings.Leniency);
        _judge.Load(Array.Empty<Note>(), 0);
        _judge2.Load(Array.Empty<Note>(), 0);

        // Always play from the top: restart the track if it's underway, then pause for the count-in.
        _cueSeekSent = false;
        _introRestarted = PositionNow(snap) > Math.Max(0, chart.ChartStartSec) + RewindToleranceSec;
        _introCueDoneAt = -1;
        var restart = _introRestarted;
        var bridge = _bridge;
        _introCue = Task.Run(async () =>
        {
            if (restart)
            {
                await bridge.RestartAsync();
                await Task.Delay(150);
            }

            await bridge.PauseAsync();
        });
    }

    /// <summary>Back from the pause menu: count in again from where the app is paused.</summary>
    private void BeginResume()
    {
        GD.Print($"[flow] resume {_songKey}");
        _resuming = true;
        _phase = Phase.Intro;
        _introStage = IntroStage.Pausing;
        _introRestarted = false;
        _cueSeekSent = false;
        _introCue = _bridge.PauseAsync();
        _introCueDoneAt = -1;
        _clicksPlayed = 0;
        _playSent = false;
    }

    private void TickIntro(MediaSnapshot snap, double now)
    {
        // While the restart runs, the app can briefly show the previous track (then skip back).
        if (_introCue is not { IsCompleted: false } && SongChanged(snap, now))
        {
            _crowd.StopMurmur(0.3f);
            EnterMenu($"Song changed in {AppLabel(_songSnap)}", "Pick it again from the menu or your setlist.");
            return;
        }

        switch (_introStage)
        {
            case IntroStage.Pausing:
                if (_introCue is { IsCompleted: false })
                {
                    break;
                }

                if (_introCueDoneAt < 0)
                {
                    _introCueDoneAt = now;
                }

                var elapsed = now - _introCueDoneAt;
                // After a restart, wait for SMTC to report the new position, not the stale one.
                var positioned = !_introRestarted || snap.PositionSec <= RewindToleranceSec || elapsed >= PauseGiveUpSec;
                if (snap.State == PlaybackState.Paused && elapsed >= PauseSettleSec && positioned)
                {
                    // Put the app exactly where the count-in will start, when it can seek. Its paused
                    // position can't be trusted: a restart plays on for a few hundred ms before the
                    // pause lands, and some apps report a stale position on top of that, so the music
                    // came in ~0.4 s ahead of the notes and the highway jumped. Resuming starts where
                    // the highway stopped; a fresh start from the top (or where it's paused).
                    var at = _resuming ? _clock.PositionAt(now) : _introRestarted ? 0 : snap.PositionSec;
                    if (!_cueSeekSent && snap.CanSeek)
                    {
                        _cueSeekSent = true;
                        _introCue = _bridge.SeekAsync(at);
                        _introCueDoneAt = -1;
                        break;
                    }

                    var seeked = _cueSeekSent && _introCue is Task<bool> { IsCompletedSuccessfully: true, Result: true };
                    StartCountIn(seeked ? at : snap.PositionSec, now);
                }
                else if (elapsed >= PauseGiveUpSec + 1.0)
                {
                    GD.PrintErr($"[intro] {_songSnap.AppName} didn't pause; starting live.");
                    StartPlaying(snap.EstimatePosition(DateTimeOffset.UtcNow));
                }

                break;

            case IntroStage.Counting:
                if (snap.State == PlaybackState.Playing && !_playSent)
                {
                    StartPlaying(snap.EstimatePosition(DateTimeOffset.UtcNow));
                    return;
                }

                // Clicks are sent early by the output latency, like the song itself, so you hear them on the count.
                var clickAt = _countStartAt + _clicksPlayed * _beatLen - AudioServer.GetOutputLatency();
                if (_clicksPlayed < 4 && now >= clickAt)
                {
                    _crowd.Click(accent: _clicksPlayed == 0);
                    _clicksPlayed++;
                }

                // The game's own player starts on the next audio mix: only the output latency to cover.
                var latency = PlayingLocal ? AudioServer.GetOutputLatency() : _settings.PlayLatencyFor(PlayerApps.Key(_songSnap.AppId)) / 1000.0;
                if (!_playSent && now >= _songStartAt - latency)
                {
                    _ = _bridge.PlayAsync();
                    _playSent = true;
                    _introStage = IntroStage.Starting;
                }

                break;

            case IntroStage.Starting:
                if (now >= _songStartAt)
                {
                    _crowd.SongStarted();
                }

                if (snap.State == PlaybackState.Playing && now >= _songStartAt + 0.2)
                {
                    _phase = Phase.Playing;
                    _notPlayingSincePlay = -1;
                }
                else if (now >= _songStartAt + 3.0)
                {
                    EnterMenu($"{AppLabel(_songSnap, capital: true)} didn't resume", $"Press play in {AppLabel(_songSnap)}, then try again.");
                }

                break;
        }
    }

    private void StartCountIn(double resumePos, double now)
    {
        _beatLen = Math.Clamp(_chart!.BeatLengthAt(resumePos), 0.35, 1.0);
        _countStartAt = now + (_resuming ? 0.4 : CountLeadSec);
        _songStartAt = _countStartAt + 4 * _beatLen;

        // Run the clock from before the song so notes scroll in during the count-in.
        _clock.Set(resumePos - (_songStartAt - now), now, running: true);
        if (!_resuming)
        {
            LoadJudge(resumePos + 0.05);
        }

        _switch.Local.UnduckAll();
        _introStage = IntroStage.Counting;
    }

    private void StartPlaying(double position)
    {
        _clock.Set(position, Now, running: true);
        if (!_resuming)
        {
            LoadJudge(position + 0.3);
            _health.Reset(MyPart.Difficulty);
            _failPending = false;
        }

        _crowd.SongStarted();
        _phase = Phase.Playing;
        _notPlayingSincePlay = -1;
    }

    // --- Playing -------------------------------------------------------------

    private void TickPlaying(MediaSnapshot snap, double now, double delta)
    {
        if (SongChanged(snap, now))
        {
            ShowResults(abandoned: false);
            return;
        }

        _clock.Precise = PlayingLocal;
        _clock.Observe(snap, now, DateTimeOffset.UtcNow);
        if (PlayingLocal && snap.State == PlaybackState.Playing)
        {
            // How far the highway's clock is from what's coming out of the speakers, for the end-of-song log.
            var off = Math.Abs(_clock.PositionAt(now) - snap.EstimatePosition(DateTimeOffset.UtcNow));
            _syncSum += off;
            _syncMax = Math.Max(_syncMax, off);
            _syncN++;
        }
        PollGuitarExtras();
        DrainPlayInputs();

        var songTime = SongTimeAt(now);
        TickRecording(songTime);
        if (snap.State == PlaybackState.Playing)
        {
            _notPlayingSincePlay = -1;
            if (!_seat1.Out)
            {
                _judge.Update(songTime, delta, HeldNow(0));
            }
        }
        else if (_notPlayingSincePlay < 0)
        {
            _notPlayingSincePlay = now;
        }

        TickSecondPlayer(songTime, delta, snap.State == PlaybackState.Playing);
        if (_failPending)
        {
            _failPending = false;
            FailSong();
            return;
        }

        var lastNoteEnd = _judge.Notes.Concat(_judge2.Notes).Select(n => n.End).DefaultIfEmpty(0).Max();
        var songOver = snap.State == PlaybackState.Stopped
            || (snap.DurationSec > 0 && songTime >= snap.DurationSec - 0.3)
            || (_judge.Notes.Count + _judge2.Notes.Count > 0 && songTime > lastNoteEnd + 4 && songTime > snap.DurationSec - 5);
        if (songOver)
        {
            ShowResults(abandoned: false);
            return;
        }

        // Paused from the app itself (or a headset button): bring up the pause menu.
        if (_notPlayingSincePlay >= 0 && now - _notPlayingSincePlay > ExternalPauseSec)
        {
            EnterPause(sendPause: false, stoppedAt: _notPlayingSincePlay);
        }
    }

    /// <param name="stoppedAt">When the music stopped, if before now (the app paused it), so the highway stops there too.</param>
    private void EnterPause(bool sendPause, double? stoppedAt = null)
    {
        if (_edit is { Testing: true })
        {
            EndTest(); // the app paused during TEST FROM HERE: back to the editor
            return;
        }

        GD.Print($"[flow] paused {_songKey}");
        if (sendPause)
        {
            _ = _bridge.PauseAsync();
        }

        var now = Now;
        _clock.Set(_clock.PositionAt(Math.Min(stoppedAt ?? now, now)), now, running: false);
        _controls.ClearQueue();
        _crowd.StopMurmur(0.2f);
        _phase = Phase.Paused;
        _menuSel.Remove(Phase.Paused);
    }

    /// <summary>The judge's summary for the song just played (or left), for checking fret rules and timing.</summary>
    private double _syncSum, _syncMax;
    private int _syncN;

    private void LogJudge()
    {
        if (_syncN > 0)
        {
            GD.Print($"[clock] highway vs audio over {_syncN} frames: mean {_syncSum / _syncN * 1000:0.0} ms, max {_syncMax * 1000:0.0} ms");
            _syncSum = _syncMax = 0;
            _syncN = 0;
        }

        GD.Print($"[judge] {MyPart}: hits {_judge.Hits} (perfect {_judge.Perfects}), missed {_judge.Misses}, overstrums {_judge.Overstrums} "
            + $"(wrong frets {_judge.WrongFretStrums}, nothing near {_judge.StrayStrums}), mean offset "
            + (_judge.MeanOffsetSec is { } m ? $"{m * 1000:+0;-0;0} ms" : "n/a") + $", audio offset {_settings.AudioOffsetMs:0} ms");
        // Which frets were down on strummed hits, as GRYBO bits (held → chord), most common first.
        static string Frets(int mask) => string.Concat(Enumerable.Range(0, 5).Select(i => (mask >> i & 1) == 1 ? "GRYBO"[i] : '-'));
        GD.Print($"[judge] hits by strum {_judge.StrumHits}, strum grace {_judge.GraceHits}, hammer-on {_judge.HopoHits}; held → chord on strummed hits: "
            + string.Join(", ", _judge.StrumHitMasks.OrderByDescending(kv => kv.Value).Take(12).Select(kv => $"{Frets(kv.Key.Held)}→{Frets(kv.Key.Chord)} ×{kv.Value}"))
            + $"; guitar: {string.Join(", ", _guitars.Connected)}, tap mode {_controls.TapMode}");
    }

    /// <summary>The crowd meter emptied with fail on: the song stops here.</summary>
    private void FailSong()
    {
        var at = SongTimeAt(Now);
        GD.Print($"[flow] failed {_songKey} at {at:0.0}s");
        _crowd.Groan();
        ShowResults(abandoned: true, failedAt: at);
    }

    private void ShowResults(bool abandoned, double failedAt = -1)
    {
        if (_rec != null)
        {
            FinishTake(); // a take ended: the TAKE page, not results
            return;
        }

        if (_edit is { Testing: true })
        {
            EndTest();
            return;
        }

        ShowSecondResults(abandoned);
        if (TwoPlaying && _seat1.Out)
        {
            // Player 1 dropped out earlier and player 2 played on: player 1's run ended there.
            abandoned = true;
            failedAt = _seat1OutAt;
        }

        _phase = Phase.Results;
        _ = _bridge.PauseAsync(); // stop at the end instead of letting autoplay start the next track
        _crowd.SongEnded();
        var pct = (int)Math.Round(_judge.Accuracy * 100);
        var previousBest = _scores.Get(_songKey, MyPart.Instrument, MyPart.Difficulty);
        var version = _playingVersion;
        var previousOnVersion = version is { } pv ? _scores.GetVersion(_songKey, pv, MyPart.Instrument, MyPart.Difficulty) : null;
        var record = !abandoned && _judge.Playable > 0
            ? _scores.Record(_songKey, MyPart, _judge.Score, pct, _judge.MaxStreak, version)
            : default;
        var newBest = record.SongBest || record.VersionBest;
        var failed = failedAt >= 0;
        var onVersion = version is { } vn ? $" on version {vn}" : "";
        var banner = failed ? "Song failed" : abandoned ? "Show's over" : pct >= 95 ? "Legendary!" : pct >= 85 ? "Encore!" : pct >= 70 ? "Nice set" : pct >= 40 ? "Keep rocking" : "Keep practicing";
        var bestLine = failed
            ? $"The crowd gave up at {FormatTime(failedAt)}. Turn on NO FAIL in Settings to play through."
            : record.SongBest
            ? previousBest == null ? $"First score on {Chart.DisplayName(MyPart.Difficulty)}!" : $"New best! (was {previousBest.Score:N0})"
            : record.VersionBest && previousBest != null
            ? $"{(previousOnVersion == null ? "First score" : "New best")}{onVersion}! Your best on the song: {previousBest.Score:N0}{(previousBest.Version is { } bv ? $" on version {bv}" : "")}"
            : previousBest != null ? $"Best on {Chart.DisplayName(MyPart.Difficulty)}: {previousBest.Score:N0} · {previousBest.AccuracyPct}%{(previousBest.Version is { } bv2 && bv2 != version ? $" (version {bv2})" : "")}" : "";
        var replaySource = _replayRec?.Replay.Source;
        FinishReplay(failed ? "failed" : abandoned ? "quit" : "completed", failed ? failedAt : SongTimeAt(Now));
        OfferRating(!abandoned && !failed ? replaySource : null); // only a finished run can rate its chart
        var stars = _judge.Hits == 0 ? 0 : pct >= 95 ? 5 : pct >= 85 ? 4 : pct >= 70 ? 3 : pct >= 50 ? 2 : 1;

        // Timing advice: the trimmed mean of how early/late the hits were.
        _timingFixMs = 0;
        var timing = "";
        if (_judge.MeanOffsetSec is { } mean)
        {
            var ms = (int)Math.Round(mean * 1000);
            timing = Math.Abs(ms) < 12 ? "TIMING: SPOT ON" : $"YOU HIT {Math.Abs(ms)} MS {(ms > 0 ? "LATE" : "EARLY")} ON AVERAGE";
            if (Math.Abs(ms) >= 12)
            {
                _timingFixMs = (int)(Math.Round(ms / 5.0) * 5);
            }
        }

        _results = new ResultsInfo(_songSnap.Title, _songSnap.Artist, banner, abandoned ? 0 : stars, _judge.Score, pct, _judge.Hits, _judge.Playable,
            _judge.MaxStreak, _judge.Perfects, bestLine, newBest, abandoned, timing);
        GD.Print($"[flow] results {_songKey}: {_judge.Score} pts, {pct}%, {_judge.Hits}/{_judge.Playable}, timing {timing}");
        LogJudge();
        _menuSel.Remove(Phase.Results);
        _libraryDirty = true;

        if (!abandoned)
        {
            _crowd.Applause(pct / 100f);
            if (pct >= 85)
            {
                _stage.CrowdBurst(1f);
            }
        }

        _clock.Reset();
        _chart = null;
    }

    // --- Helpers -------------------------------------------------------------

    private void RefreshLibrary()
    {
        _libraryDirty = false;
        _stemsBySource.Clear(); // a rescan may have changed what's in the songs folder
        EnsureCatalogCharts();
        _library = SongLibrary.Scan();
        VersionsChanged();
        _diskSize.Clear();
        _learnedKeys = _library.Select(s => s.TrackKey).ToHashSet();
        _scores.Migrate(_library);
        _keyFor = null;
        RefilterSetlist();
    }

    private MediaSnapshot? _keyFor;
    private string _keyCached = "";

    /// <summary>
    /// The library's key for the song a snapshot describes, whichever app reports it and even if
    /// its length differs by a second or two; or the snapshot's own key for songs not learned yet.
    /// Cached per snapshot (the bridge publishes a new one per poll).
    /// </summary>
    private string KeyOf(MediaSnapshot snap)
    {
        if (!ReferenceEquals(snap, _keyFor))
        {
            _keyFor = snap;
            _keyCached = !snap.HasTrack ? "" : FindSong(snap)?.TrackKey ?? snap.TrackKey;
        }

        return _keyCached;
    }

    private SongEntry? FindSong(MediaSnapshot snap) =>
        snap.HasTrack ? SongLibrary.Find(_library, snap.Artist, snap.Title, snap.DurationSec) : null;

    /// <summary>The app's name as Windows shows it, or "your music app" when it isn't known.</summary>
    private static string AppLabel(MediaSnapshot snap, bool capital = false) =>
        snap.AppName.Length > 0 ? snap.AppName : capital ? "Your music app" : "your music app";

    private static string FormatTime(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }
}
