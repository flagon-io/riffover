using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Riffover.Audio;
using Riffover.Bridge;
using Riffover.Game;
using Riffover.Stage;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Building the game a piece a frame behind the loading screen (Boot.cs), so the window keeps drawing and answering the
/// OS however slow the PC is. It draws between pieces, which also hands the engine the stage's shaders a few at a time
/// instead of all at once; the camera sees none of it until Main.Warmup.cs brings it in. Without a loading screen
/// (screenshots, headless runs) it all happens in one go.
/// </summary>
public partial class Main
{
    /// <summary>Pieces are built for this long a frame, then the loading screen gets to draw.</summary>
    private const double StartupBudgetSec = 0.008;

    /// <summary>After a frame slower than this, one piece only: the engine is busy with the last one's shaders.</summary>
    private const double StartupSlowSec = 0.05;

    private IEnumerator<bool>? _startup; // null once the game is built
    private double _startupLast;
    private Task<IMediaBridge>? _systemStarting;

    private void BeginStartup()
    {
        _startupLast = Time.GetTicksUsec() / 1e6;
        _startup = Startup(staged: LoadingScreen.Current != null);
        if (LoadingScreen.Current == null)
        {
            while (_startup.MoveNext())
            {
            }

            _startup = null;
        }
    }

    private void TickStartup()
    {
        _pacer?.BeginIteration(); // from here on it's what draws
        var now = Time.GetTicksUsec() / 1e6;
        var until = now - _startupLast > StartupSlowSec ? now : now + StartupBudgetSec;
        _startupLast = now;
        try
        {
            do
            {
                if (!_startup!.MoveNext())
                {
                    _startup = null;
                    return;
                }
            }
            while (_startup.Current && Time.GetTicksUsec() / 1e6 < until);
        }
        catch
        {
            _startup = null;
            LoadingScreen.Current?.Leave(); // never stuck on it
            throw;
        }
    }

    /// <summary>Everything the game is made of, in order. Yields after each piece: true to carry on while there's time, false to wait a frame.</summary>
    private IEnumerator<bool> Startup(bool staged)
    {
        // The music app's side takes a while to load and touches nothing of Godot's: it starts while the stage is built.
        var pinned = _settings.PinnedPlayerAppId;
        _systemStarting = Task.Run(() =>
        {
            var bridge = MediaBridgeFactory.Create();
            bridge.PinnedAppId = pinned;
            bridge.Start();
            return bridge;
        });

        Scores.Log = msg => GD.Print(msg);
        _scores = Scores.Load();
        _controls = new Controls(_settings);
        ResolveAutoGraphics();
        ApplyViewport(); // before anything draws: the shaders depend on it
        yield return true;

        _stage = new StageScene { Name = "Stage", Staged = staged, GlowAtFirst = _graphics.Glow };
        AddChild(_stage);
        if (staged)
        {
            foreach (var _ in _stage.Build())
            {
                yield return true;
            }
        }

        InitPlayers();
        P1.Judge.SetLeniency(_settings.Leniency);
        InitGraphics();
        yield return true;
        _crowd = new Crowd { Name = "Crowd", VolumeDb = _settings.CrowdVolumeDb };
        AddChild(_crowd);
        InitFreestyle();
        _preview = new SongPreview { Name = "SongPreview" };
        AddChild(_preview);
        yield return true;

        _hud = new Hud { Name = "Hud", Staged = staged, Visible = !staged }; // Main.Warmup.cs shows it
        AddChild(_hud);
        if (staged)
        {
            foreach (var _ in _hud.Build())
            {
                yield return true;
            }
        }

        _hud.Ui += OnUi;

        while (staged && !_systemStarting.IsCompleted)
        {
            yield return false;
        }

        var system = _systemStarting.GetAwaiter().GetResult();
        InitCatalog(system);
        _bridge = _switch; // the music app, or the game's own player for downloaded songs
        yield return true;
        InitExplore();
        PrepareSmoke(); // Main.Smoke.cs: --smoke-play, CI playing a build before it's published
        InitImport();
        yield return true;
        _recorder = AudioRecorderFactory.Create();
        _guitars = XboxOneGuitarsFactory.Create();
        _guitars.Start();
        InitTwins();
        yield return true;
        InitDrums();
        _extras = GuitarExtrasFactory.Create(_guitars.Has);
        _extras.Start();
        yield return true;
        InitSteam(); // Main.Steam.cs: before the updater, which leaves a copy Steam updates alone
        StartUpdater();
        StartPatchNotes();
        InitUsage(); // Main.Usage.cs

        InitAccount();
        InitShare();
        InitSonglists();
        _tour = ShotRequested ? new Tour() : Tour.Load(TourPath); // Main.Tour.cs
        yield return true;
        _stage.SetProcess(true);
        _hud.SetProcess(true);
        EnterMenu("", "");
        InitShot();
        InitDeepLinks();
        MaybeFirstSetup(); // Main.Setup.cs: a new player's screen, controller and calibration
        WarmStage(); // Main.Warmup.cs: the stage comes in once its shaders are ready
    }

    /// <summary>Closed while still starting: the music app's side may be running with nobody to stop it yet.</summary>
    private void DisposeStartup()
    {
        if (_bridge != null || _systemStarting is not { } starting)
        {
            return;
        }

        try
        {
            if (starting.Wait(TimeSpan.FromSeconds(2)))
            {
                starting.Result.Dispose();
            }
        }
        catch (AggregateException)
        {
            // It never started: nothing to stop.
        }
    }
}
