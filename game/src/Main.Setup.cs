using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Bridge;
using Riffover.Game;
using Riffover.Platform;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// The first-time setup: three short steps the first time Riffover starts. The screen (fullscreen, borderless or a window, and
/// which monitor or TV), the controller (what's plugged in, and a test where every fret and the strum light up), and
/// calibration (Main.Calibrate.cs). Every step can be skipped, and Settings → HELP → RUN SETUP AGAIN opens it any time.
/// The controller test is also Settings → CONTROLLERS → TEST MY CONTROLLER on its own.
/// </summary>
public partial class Main
{
    private enum SetupStage
    {
        Screen,
        Controller,
        PadTest,
        PadDone,
    }

    private SetupStage _setupStage;

    /// <summary>Only the controller test, opened from Settings.</summary>
    private bool _setupTestOnly;

    /// <summary>Calibration is running as the setup's last step.</summary>
    private bool _setupTiming;

    // The controller test: what's been pressed (frets 0-4, then the strum), on which device.
    private const int PadStrum = Controls.LaneCount;
    private readonly bool[] _padSeen = new bool[PadStrum + 1];
    private int _padDevice = int.MinValue;
    private bool _padDrums, _padUnknown;
    private double _padStrumAt = -100, _padDoneAt = -1;

    private bool PadTestRunning => _phase == Phase.Setup && _setupStage == SetupStage.PadTest;

    /// <summary>At startup: the setup, until it's been finished or skipped once. Never over a link, a shot or a dev flag.</summary>
    private void MaybeFirstSetup()
    {
        var args = OS.GetCmdlineUserArgs();
        if (args.Any(a => a.StartsWith("--tutorial", StringComparison.Ordinal)))
        {
            EnterTutorial(offer: true); // dev builds: --tutorial, or --tutorial=drums; with --bot it plays itself through
        }
        else if (args.Contains("--setup") || (!_settings.SetupDone && args.Length == 0 && DeepLink.FindIn(AllCmdlineArgs()) == null))
        {
            EnterSetup();
        }
    }

    private void EnterSetup()
    {
        _setupTestOnly = false;
        _setupTiming = false;
        _phase = Phase.Setup;
        GoSetup(SetupStage.Screen);
        GD.Print("[setup] opened");
    }

    private void GoSetup(SetupStage stage)
    {
        _phase = Phase.Setup;
        _setupStage = stage;
        _controls.ClearQueue();
        _menuSel[Phase.Setup] = stage == SetupStage.Screen ? "screen:" + (_settings.SetupDone ? _graphics.WindowMode : Game.WindowMode.Fullscreen) : ""; // the first time, the one to suggest
    }

    private void SetupBack()
    {
        if (_setupTestOnly)
        {
            LeavePadTest();
        }
        else if (_setupStage is SetupStage.Controller or SetupStage.PadDone)
        {
            GoSetup(_setupStage == SetupStage.PadDone ? SetupStage.Controller : SetupStage.Screen);
        }
        else
        {
            AskSkipSetup(); // Esc on the first page: asked, so one stray press doesn't lose it
        }
    }

    private void AskSkipSetup() =>
        AskFirst(new ConfirmQuestion("SKIP THE SETUP?", "You can run it any time from Settings → HELP. Calibration is under Settings → CALIBRATION if notes ever feel early or late.",
            "SKIP", "", "Setup") { Danger = false }, () => FinishSetup(skipped: true));

    private void FinishSetup(bool skipped)
    {
        _setupTiming = false;
        _settings.SetupDone = true;
        _settings.Save();
        GD.Print(skipped ? "[setup] skipped" : "[setup] done");
        if (!skipped && NewPlayer)
        {
            EnterMenu("", "");
            EnterTutorial(offer: true); // everything works: want to learn how to play?
            return;
        }

        EnterMenu(skipped ? "" : "You're all set", skipped ? "" : "Change any of it in Settings.");
    }

    private void StartSetupTiming()
    {
        _setupTiming = true;
        EnterCalibration();
    }

    /// <summary>Out of calibration in the setup: finished (or left for later), or back to the controller step.</summary>
    private void LeaveSetupTiming(bool done)
    {
        _setupTiming = false;
        if (done)
        {
            FinishSetup(skipped: false);
        }
        else
        {
            GoSetup(SetupStage.Controller);
        }
    }

    private List<MenuEntry> SetupMenu() => _setupStage switch
    {
        SetupStage.Screen => SetupScreenMenu(),
        SetupStage.PadDone => PadDoneMenu(),
        _ => SetupControllerMenu(),
    };

    private List<MenuEntry> SetupScreenMenu()
    {
        var list = WindowModes.Select(w => new MenuEntry("screen:" + w.Mode,
            new MenuItem(w.Label, Hint: w.Hint, Badge: _graphics.WindowMode == w.Mode ? "ON" : ""),
            () =>
            {
                SetWindowMode(w.Mode);
                _menuSel[Phase.Setup] = "next"; // see it, then go on (or pick another)
            })).ToList();
        if (MonitorEntry() is { } monitor)
        {
            list.Add(monitor);
        }

        list.Add(new("next", new MenuItem("NEXT: YOUR CONTROLLER", Hint: "Looks good? On to your guitar."), () => GoSetup(SetupStage.Controller)));
        list.Add(new("skipall", new MenuItem("SKIP SETUP", Hint: "Straight to the main menu. Settings → HELP runs this again."), AskSkipSetup));
        return list;
    }

    private bool ControllerPlugged => _controllerNames.Count > 0;

    private MenuEntry SetupNextEntry(string label) => new("next", new MenuItem(label, Hint: "Calibration: it lines the notes up with your sound and screen. About a minute, and you can leave it for later."), StartSetupTiming);

    private List<MenuEntry> SetupControllerMenu()
    {
        var list = new List<MenuEntry>();
        if (ControllerPlugged)
        {
            list.Add(new("test", new MenuItem("TEST IT", Hint: "Press every fret and strum, and watch each one light up."), StartPadTest));
            list.Add(SetupNextEntry("NEXT: LINE IT UP"));
        }
        else
        {
            list.Add(SetupNextEntry("PLAY ON THE KEYBOARD"));
        }

        list.Add(new("back", new MenuItem("BACK"), () => GoSetup(SetupStage.Screen)));
        return list;
    }

    private bool PadAllSeen => _padDrums ? _padSeen.Take(PadStrum).All(x => x) : _padSeen.All(x => x);

    private List<MenuEntry> PadDoneMenu()
    {
        var next = _setupTestOnly ? new MenuEntry("next", new MenuItem("DONE"), LeavePadTest) : SetupNextEntry("NEXT: LINE IT UP");
        var again = new MenuEntry("test", new MenuItem("TEST AGAIN"), StartPadTest);
        var bind = new MenuEntry("bind", new MenuItem(_padDrums ? "BIND DRUMS" : "BIND GUITAR",
            Hint: _padDrums ? "Hit each pad when asked, and Riffover remembers which is which." : "Press each fret and strum when asked, and Riffover remembers which is which."), () => BeginBinding(_padDrums));
        return PadAllSeen ? new() { next, again, bind } : new() { bind, again, next };
    }

    // --- TEST MY CONTROLLER --------------------------------------------------------

    private MenuEntry TestControllerEntry() => new("testpad", new MenuItem("TEST MY CONTROLLER", ControllerPlugged ? "" : "NONE FOUND",
        ControllerPlugged ? $"{_controllerNames[0]}. Press every fret and strum, and watch each one light up." : "Plug in your guitar, drums or controller and it shows up here. The keyboard can be tested too."),
        () =>
        {
            _setupTestOnly = true;
            _phase = Phase.Setup;
            StartPadTest();
        });

    private MenuEntry SetupEntry() => new("setup", new MenuItem("RUN SETUP AGAIN", Hint: "The steps from the first time you started Riffover: your screen, your controller, and calibration."), EnterSetup);

    private void LeavePadTest()
    {
        _setupTestOnly = false;
        EnterSettings();
        _settingsSection = "controllers";
        _menuSel[Phase.Settings] = "testpad";
    }

    private void StartPadTest()
    {
        ResetPadTest(int.MinValue);
        GoSetup(SetupStage.PadTest);
    }

    private void ResetPadTest(int device)
    {
        Array.Clear(_padSeen);
        _padDevice = device;
        _padDrums = device != int.MinValue && IsDrumDevice(device);
        _padUnknown = false;
        _padDoneAt = -1;
        _padStrumAt = -100;
    }

    /// <summary>Esc, or Start or Select on a controller (unless the wizard made it a fret): stops a calibration run or the controller test.</summary>
    private bool IsStopPress(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape } => true,
        InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start or JoyButton.Back } pad => !FretOrStrumButton(pad.ButtonIndex) && !IsDrumDevice(pad.Device),
        _ => false,
    };

    private void StopRun()
    {
        if (CalibrationRunning)
        {
            StopCalibrationRun();
        }
        else if (PadTestRunning)
        {
            _crowd.MenuBack();
            EndPadTest();
        }
    }

    /// <summary>Every press during a calibration run or the controller test: it's a tap, or it lights up. Nothing reaches a menu.</summary>
    private void HandleRunInput(InputEvent e, double now)
    {
        if (IsStopPress(e))
        {
            StopRun();
            return;
        }

        if (!_controls.Handle(e, now) && PadTestRunning && e is InputEventJoypadButton { Pressed: true })
        {
            _padUnknown = true; // it arrives, but nothing says what it is
        }
    }

    private void TickPadTest(double now)
    {
        while (_controls.TryDequeue(out var input))
        {
            if (input.Device != _padDevice)
            {
                ResetPadTest(input.Device); // one controller at a time: another one starts its own test
            }

            if (input.Kind == PlayInputKind.Strum)
            {
                _padSeen[PadStrum] = true;
                _padStrumAt = now;
            }
            else if (input.Kind == PlayInputKind.FretDown && input.Lane is >= 0 and < PadStrum)
            {
                _padSeen[input.Lane] = true;
            }
        }

        if (!PadAllSeen)
        {
            return;
        }

        if (_padDoneAt < 0)
        {
            _padDoneAt = now;
            _crowd.MenuConfirm();
        }
        else if (now - _padDoneAt > 0.7)
        {
            EndPadTest(); // a moment with everything lit first
        }
    }

    private void EndPadTest()
    {
        GD.Print($"[setup] controller test on {_padDevice}: {string.Concat(_padSeen.Select(x => x ? '1' : '0'))}{(_padUnknown ? ", unknown buttons too" : "")}");
        GoSetup(SetupStage.PadDone);
        _menuSel[Phase.Setup] = PadAllSeen ? "next" : "bind";
    }

    // --- The page ------------------------------------------------------------------

    /// <summary>A guided page (Hud.Calibrate.cs) with nothing on it, for the setup and the tutorial to fill in.</summary>
    private static void ClearGuidedPage(HudModel m)
    {
        m.CalStep = m.CalTitle = m.CalLede = m.CalStatus = "";
        m.CalRunning = m.CalVideo = false;
        m.CalGems.Clear();
        m.CalPoints = Array.Empty<string>();
        m.CalDots = 0;
        m.CalProgress = -1;
        m.CalPads = null;
        m.CalLesson = null;
    }

    /// <summary>The setup's page, in the calibration screen's layout (Hud.Calibrate.cs).</summary>
    private void BuildSetupHud(HudModel m, double now)
    {
        ClearGuidedPage(m);
        m.CalEyebrow = _setupTestOnly ? "SETTINGS" : "SETUP";
        m.CalHeader = _setupTestOnly ? "CONTROLLER TEST" : "WELCOME TO RIFFOVER";
        m.CalStep = _setupTestOnly ? "" : _setupStage == SetupStage.Screen ? "STEP 1 OF 3  ·  SCREEN" : "STEP 2 OF 3  ·  CONTROLLER";
        m.CalRunning = PadTestRunning;
        var name = ControllerPlugged ? _controllerNames[0].ToUpperInvariant() : "";
        switch (_setupStage)
        {
            case SetupStage.Screen:
                m.CalTitle = "HOW DO YOU WANT IT TO LOOK?";
                m.CalLede = "Pick one and it changes right away. On a TV, go FULLSCREEN.";
                break;
            case SetupStage.Controller when ControllerPlugged:
                m.CalTitle = _controllerGuitar ? "WE SEE YOUR GUITAR" : _controllerDrums ? "WE SEE YOUR DRUMS" : "WE SEE YOUR CONTROLLER";
                m.CalLede = $"{name}{(_controllerNames.Count > 1 ? $", and {_controllerNames.Count - 1} more" : "")}. Give it a quick test, so you know every button works before your first song.";
                break;
            case SetupStage.Controller:
                m.CalTitle = "PLUG IN YOUR GUITAR";
                m.CalLede = "It shows up here by itself. Nothing to plug in? The keyboard plays too: A S D F G are the frets, and notes hit as you press them.";
                break;
            case SetupStage.PadTest:
                m.CalTitle = _padDrums ? "HIT EVERY PAD" : "PRESS EVERY FRET, THEN STRUM";
                m.CalLede = "Each one lights up when Riffover hears it. Something staying dark? "
                    + (_controls.LastInputWasGuitar ? "Press Start (or Esc on the keyboard)" : "Press Esc") + " to stop, and we'll sort it out.";
                m.CalStatus = _padDoneAt >= 0 ? "THAT'S ALL OF THEM!"
                    : _padUnknown ? $"WE HEARD A BUTTON WE DON'T KNOW: {(_padDrums ? "BIND DRUMS" : "BIND GUITAR")} CAN TEACH US"
                    : $"{_padSeen.Take(_padDrums ? PadStrum : PadStrum + 1).Count(x => x)} OF {(_padDrums ? PadStrum : PadStrum + 1)}";
                break;
            case SetupStage.PadDone:
                m.CalTitle = PadAllSeen ? "EVERYTHING WORKS" : "LET'S SORT IT OUT";
                m.CalLede = PadAllSeen
                    ? "Riffover hears all of it."
                    : _padSeen.Any(x => x)
                        ? $"Some of it didn't light up. {(_padDrums ? "BIND DRUMS" : "BIND GUITAR")} teaches Riffover your {(_padDrums ? "pads, one hit" : "buttons, one press")} at a time."
                        : "We didn't hear anything. Check it's plugged in and switched on, then test again. If it still stays dark, BIND GUITAR teaches Riffover its buttons.";
                break;
        }

        if (_setupStage is SetupStage.PadTest or SetupStage.PadDone)
        {
            var lit = new bool[PadStrum + 1];
            if (_setupStage == SetupStage.PadTest)
            {
                Array.Copy(_controls.HeldSnapshot(d => d == _padDevice), lit, PadStrum);
                lit[PadStrum] = now - _padStrumAt < 0.15;
            }

            m.CalPads = new PadLights((bool[])_padSeen.Clone(), lit, _padDrums);
        }
    }

    // --- The binding wizard, from wherever it was opened -----------------------------

    private Phase _bindFrom;

    private void BeginBinding(bool drums)
    {
        _bindFrom = _phase;
        _phase = Phase.Binding;
        _controls.BeginBinding(drums);
    }

    /// <summary>The wizard finished or was cancelled: back to where it was opened, saying "bound" only when it was.</summary>
    private void EndBinding(bool drums)
    {
        var saved = !_controls.BindingCancelled;
        if (_bindFrom == Phase.Setup)
        {
            GoSetup(SetupStage.Controller);
            if (saved || _setupTestOnly)
            {
                StartPadTest(); // see that it took
            }
        }
        else if (_bindFrom == Phase.Menu)
        {
            _phase = Phase.Menu;
        }
        else
        {
            EnterSettings();
            _settingsSection = "controllers";
            _menuSel[Phase.Settings] = drums ? "binddrums" : "bind";
        }

        if (saved)
        {
            Toast(drums ? "Drums bound" : "Guitar bound", drums ? "Pick drums on part select, or any part: pads play five lanes too." : "Strum away.");
        }
    }
}
