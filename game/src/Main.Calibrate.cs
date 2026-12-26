using System;
using System.Collections.Generic;
using Godot;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// SETTINGS → CALIBRATION → CALIBRATE (and the last step of the first-time setup): two short runs that set the offsets for
/// this setup. Each one opens on a page that says what's about to happen, with a preview, and starts only on START:
/// nobody has to read and play at once. A run opens with <see cref="CalCountIn"/> beats that don't count, to get the beat,
/// and Esc, Start or Select stops it and goes back to its page.
/// 1. SOUND: clicks play (no picture to follow) and the player strums on each one. The taps, against what's coming out
///    of the speakers (the same reading the song clock locks to), give how late hits arrive: the audio offset.
/// 2. PICTURE: the sound is off and a gem falls to the strike line; the player strums as it crosses. Judged with the new
///    audio offset, the taps give how far the picture is off the judge: the video offset.
/// The arithmetic is <see cref="Calibration"/>; each step can be kept, retried or skipped.
/// </summary>
public partial class Main
{
    private enum CalStage
    {
        AudioReady,
        AudioRun,
        AudioDone,
        VideoReady,
        VideoRun,
        VideoDone,
        MicReady, // Main.Voice.cs: clicks play and the microphone listens for them
        MicRun,
        MicDone,
    }

    /// <summary>Beats to get the feel of it first; taps on them don't count.</summary>
    private const int CalCountIn = 4;

    /// <summary>Clicks (and gems) that count, and how far apart: 100 BPM, an easy tempo to tap to.</summary>
    private const int CalBeats = 16;
    private const double CalPeriod = 0.6;

    /// <summary>Silence before the first click or gem.</summary>
    private const double CalLead = 1.6;

    /// <summary>The first beat that counts, and the end of a run.</summary>
    private const double CalFirst = CalLead + CalCountIn * CalPeriod;
    private const double CalEnd = CalFirst + (CalBeats - 1) * CalPeriod + 0.8;

    private CalStage _calStage;
    private readonly List<double> _calTaps = new();
    private int _calHeard; // taps in the part that counts, to show the player they arrive
    private double _calTapAt = -100;
    private CalibrationResult? _calResult;
    private AudioStreamPlayer? _calPlayer;
    private double _calStart; // local time the run's timeline starts (video), or the click stream started (audio)
    private double _calHeardOffset = double.NaN; // heard stream position minus local time, smoothed
    private double _calLastLocal;
    private double _calSampleUntil = -1; // HEAR THE CLICK is playing

    private bool CalibrationRunning => _phase == Phase.Calibrate && _calStage is CalStage.AudioRun or CalStage.VideoRun or CalStage.MicRun;

    private void EnterCalibration()
    {
        _phase = Phase.Calibrate;
        ReadyAudioCalibration();
    }

    private void ReadyAudioCalibration() => CalReady(CalStage.AudioReady);

    private void ReadyVideoCalibration() => CalReady(CalStage.VideoReady);

    /// <summary>A step's page: what's about to happen, and START. Nothing runs yet.</summary>
    private void CalReady(CalStage stage)
    {
        _calPlayer?.Stop();
        _calSampleUntil = -1;
        _calStage = stage;
        _calResult = null;
        _calStart = Now; // the preview's timeline
        _controls.ClearQueue();
        _menuSel[Phase.Calibrate] = "start";
    }

    /// <summary>Esc, Start or Select in a run: stop it and go back to its page.</summary>
    private void StopCalibrationRun()
    {
        if (_calStage == CalStage.MicRun)
        {
            StopMicRun();
        }

        _crowd.MenuBack();
        CalReady(_calStage switch
        {
            CalStage.MicRun => CalStage.MicReady,
            CalStage.VideoRun => CalStage.VideoReady,
            _ => CalStage.AudioReady,
        });
    }

    private void PlayClicks()
    {
        if (_calPlayer == null)
        {
            _calPlayer = new AudioStreamPlayer { Name = "CalibrationClicks", Stream = ClickTrack() };
            AddChild(_calPlayer);
        }

        _calPlayer.Play();
    }

    private void BeginCalibrationRun(CalStage stage)
    {
        _calPlayer?.Stop();
        _calSampleUntil = -1;
        _calStage = stage;
        _calTaps.Clear();
        _calHeard = 0;
        _calTapAt = -100;
        _calResult = null;
        _calHeardOffset = double.NaN;
        _controls.ClearQueue();
    }

    private void StartAudioCalibration()
    {
        BeginCalibrationRun(CalStage.AudioRun);
        PlayClicks();
        _calStart = Now;
    }

    private void StartVideoCalibration()
    {
        BeginCalibrationRun(CalStage.VideoRun);
        _calStart = Now;
    }

    /// <summary>HEAR THE CLICK: a few clicks to set the volume by, with nothing measured.</summary>
    private void SampleClicks()
    {
        PlayClicks();
        _calPlayer!.Seek((float)(CalLead - 0.1));
        _calSampleUntil = Now + 0.1 + 4 * CalPeriod - 0.2;
    }

    /// <summary>Back from a page: the picture step goes to the sound step, the first page leaves.</summary>
    private void CalibrationBack()
    {
        if (_calStage is CalStage.VideoReady or CalStage.VideoDone or CalStage.AudioDone)
        {
            CalReady(_calStage == CalStage.VideoDone ? CalStage.VideoReady : CalStage.AudioReady);
            return;
        }

        LeaveCalibration();
    }

    private void LeaveCalibration(bool done = false)
    {
        _calPlayer?.Stop();
        _calSampleUntil = -1;
        _controls.ClearQueue();
        var mic = _calStage is CalStage.MicReady or CalStage.MicRun or CalStage.MicDone;
        if (_setupTiming)
        {
            LeaveSetupTiming(done); // Main.Setup.cs: on to the end, or back to the controller step
            return;
        }

        EnterSettings();
        _settingsSection = mic ? "mic" : "sync";
        _menuSel[Phase.Settings] = mic ? "miccal" : "calibrate";
    }

    /// <summary>The click stream's position as heard (what's coming out of the speakers), on the local clock.</summary>
    private double HeardClickAt(double local) => double.IsNaN(_calHeardOffset) ? local - _calStart : local + _calHeardOffset;

    /// <summary>Video run: the judge's time for a local time (the run's timeline, less the audio offset).</summary>
    private double CalJudgeAt(double local) => local - _calStart - OffsetSec;

    private void TickCalibration(double now)
    {
        if (_calStage is CalStage.AudioRun or CalStage.MicRun && _calPlayer is { Playing: true } player)
        {
            // Lock onto the heard position the way the song clock does: the error halves every 0.1 s.
            var heard = player.GetPlaybackPosition() + AudioServer.GetTimeSinceLastMix() - AudioServer.GetOutputLatency();
            var offset = heard - now;
            var dt = Math.Clamp(now - _calLastLocal, 0, 0.1);
            _calHeardOffset = double.IsNaN(_calHeardOffset) ? offset : _calHeardOffset + (offset - _calHeardOffset) * (1 - Math.Pow(2, -dt / 0.1));
        }

        _calLastLocal = now;
        while (_controls.TryDequeue(out var input))
        {
            if (input.Kind is PlayInputKind.Strum or PlayInputKind.FretDown)
            {
                var tap = _calStage == CalStage.VideoRun ? CalJudgeAt(input.LocalTime) : HeardClickAt(input.LocalTime);
                if (tap >= CalFirst - CalPeriod / 2 && input.LocalTime - _calTapAt > 0.12) // a fret and the strum after it are one tap
                {
                    _calHeard++;
                }

                _calTapAt = input.LocalTime;
                _calTaps.Add(tap);
            }
        }

        var at = _calStage == CalStage.VideoRun ? CalJudgeAt(now) : HeardClickAt(now);
        if (_calStage == CalStage.MicRun)
        {
            TickMicCalibration(now);
            _calTaps.Clear(); // the microphone listens; taps don't count
            if (at >= CalEnd)
            {
                _calPlayer?.Stop();
                FinishMicCalibration();
                _calStage = CalStage.MicDone;
                _menuSel[Phase.Calibrate] = _micResult != null ? "use" : "again";
            }

            return;
        }

        if (at < CalEnd)
        {
            return;
        }

        _calPlayer?.Stop();
        _calResult = Calibration.Analyze(_calTaps, CalFirst, CalPeriod, CalBeats);
        _calStage = _calStage == CalStage.AudioRun ? CalStage.AudioDone : CalStage.VideoDone;
        _menuSel[Phase.Calibrate] = _calResult is { Steady: true } ? "use" : "again";
        GD.Print($"[calibrate] {(_calStage == CalStage.AudioDone ? "audio" : "video")}: {_calTaps.Count} taps → "
            + (_calResult is { } r ? $"{r.OffsetMs:+0;-0;0} ms from {r.Used}, spread {r.SpreadMs} ms" : "no result"));
    }

    /// <summary>On a page: end the click sample after its four clicks.</summary>
    private void TickCalibrationPage(double now)
    {
        if (_calSampleUntil >= 0 && now >= _calSampleUntil)
        {
            _calPlayer?.Stop();
            _calSampleUntil = -1;
        }
    }

    private MenuEntry CalBackEntry(string label = "BACK") => new("back", new MenuItem(label), () => CalibrationBack());

    private List<MenuEntry> CalibrationMenu()
    {
        switch (_calStage)
        {
            case CalStage.MicReady or CalStage.MicDone:
                return MicCalibrationMenu();
            case CalStage.AudioReady:
                var ready = new List<MenuEntry>
                {
                    new("start", new MenuItem("START", Hint: "Ready? The clicks begin a moment after you press this. The first four are just to get the beat."), StartAudioCalibration),
                    new("sample", new MenuItem("HEAR THE CLICK", Hint: "Plays four clicks, so you can set your volume. Nothing is measured."), SampleClicks),
                };
                if (_setupTiming)
                {
                    ready.Add(new("later", new MenuItem("DO THIS LATER", Hint: "It's in Settings → CALIBRATION whenever you want it. Do it if notes ever feel early or late."), () => LeaveCalibration(done: true)));
                }
                else
                {
                    ready.Add(new("skip", new MenuItem("SKIP TO THE PICTURE STEP", Hint: $"Keeps your audio offset as it is ({_settings.AudioOffsetMs:+0;-0;0} ms)."), ReadyVideoCalibration));
                }

                ready.Add(CalBackEntry());
                return ready;
            case CalStage.VideoReady:
                return new List<MenuEntry>
                {
                    new("start", new MenuItem("START", Hint: "Ready? The first four gems are just to get the beat."), StartVideoCalibration),
                    new("skip", new MenuItem("SKIP THIS STEP", Hint: $"Keeps your video offset as it is ({_settings.VideoOffsetMs:+0;-0;0} ms)."), () => LeaveCalibration(done: true)),
                    CalBackEntry("BACK TO THE SOUND STEP"),
                };
        }

        var list = new List<MenuEntry>();
        var audio = _calStage == CalStage.AudioDone;
        var old = audio ? _settings.AudioOffsetMs : _settings.VideoOffsetMs;
        var again = new MenuEntry("again", new MenuItem("TRY AGAIN", Hint: _calResult == null ? "Back to the instructions, to have another go when you're ready." : "Do this step again."),
            audio ? ReadyAudioCalibration : ReadyVideoCalibration);
        if (_calResult is { } r)
        {
            var next = audio ? r.OffsetMs : old + r.OffsetMs;
            list.Add(new MenuEntry("use", new MenuItem("USE IT", $"{next:+0;-0;0} MS",
                    $"{(audio ? "Audio" : "Video")} offset {old:+0;-0;0} → {next:+0;-0;0} ms, from {r.Used} taps."),
                () =>
                {
                    _settings.Calibrated = true;
                    if (audio)
                    {
                        _settings.AudioOffsetMs = next;
                        _settings.Save();
                        ReadyVideoCalibration();
                    }
                    else
                    {
                        _settings.VideoOffsetMs = next;
                        _settings.Save();
                        Toast("Calibrated", $"Audio offset {_settings.AudioOffsetMs:+0;-0;0} ms · video offset {_settings.VideoOffsetMs:+0;-0;0} ms");
                        LeaveCalibration(done: true);
                    }
                }));
        }

        list.Insert(_calResult is { Steady: false } ? 0 : list.Count, again); // uneven taps: another go comes first
        list.Add(new MenuEntry("skip", new MenuItem("KEEP WHAT I HAD", $"{old:+0;-0;0} MS",
                audio ? "Leaves your audio offset as it was, and goes on to the picture step." : "Leaves your video offset as it was."),
            () =>
            {
                if (audio)
                {
                    ReadyVideoCalibration();
                }
                else
                {
                    LeaveCalibration(done: true);
                }
            }));
        return list;
    }

    /// <summary>What the calibration screen shows.</summary>
    private void BuildCalibrationHud(HudModel m, double now)
    {
        m.CalLesson = null;
        var micStage = _calStage is CalStage.MicReady or CalStage.MicRun or CalStage.MicDone;
        var audio = _calStage is CalStage.AudioReady or CalStage.AudioRun or CalStage.AudioDone;
        var guitar = _controls.LastInputWasGuitar;
        m.CalEyebrow = _setupTiming ? "SETUP" : "SETTINGS";
        m.CalHeader = _setupTiming ? "LINE IT UP" : "CALIBRATE";
        m.CalStep = micStage ? "MICROPHONE  ·  UNTESTED" : (_setupTiming ? "STEP 3 OF 3  ·  " : "") + (audio ? "PART 1 OF 2  ·  SOUND" : "PART 2 OF 2  ·  PICTURE");
        m.CalRunning = CalibrationRunning;
        m.CalVideo = _calStage is CalStage.VideoReady or CalStage.VideoRun;
        m.CalPoints = Array.Empty<string>();
        m.CalPads = null;
        m.CalGems.Clear();
        m.CalDots = _calStage is CalStage.AudioRun or CalStage.VideoRun ? CalBeats : 0;
        m.CalTaps = _calHeard;
        m.CalTapAge = now - _calTapAt;
        m.CalProgress = -1;
        m.CalStatus = "";
        var tap = guitar ? "strum" : "press Enter";
        switch (_calStage)
        {
            case CalStage.AudioReady:
                m.CalTitle = guitar ? "STRUM ALONG TO A CLICK" : "TAP ALONG TO A CLICK";
                m.CalLede = "Lines the notes up with your sound. Nothing starts until you press START.";
                m.CalPoints = new[]
                {
                    "Pause other music, and use the speakers you'll play with.",
                    "You'll hear a steady click. Just listen to the first four.",
                    $"Then {tap} once on every click. Go by ear, nice and even.",
                };
                break;
            case CalStage.VideoReady:
                m.CalTitle = "NOW, WITH YOUR EYES";
                m.CalLede = "Lines the notes up with your screen, with no sound. This is a preview: nothing counts until you press START.";
                m.CalPoints = new[]
                {
                    "On a TV? Turn on its GAME MODE first: it cuts the picture's delay.",
                    "Gems fall toward the line. Just watch the first four (they're gray).",
                    $"Then {tap} at the moment each green gem touches the line.",
                };
                PreviewGems(m, now);
                break;
            case CalStage.MicReady:
                m.CalTitle = "LET YOUR MIC LISTEN";
                m.CalLede = "Clicks play, and your microphone listens for them to find out how late it hears. Nothing starts until you press START.";
                m.CalPoints = new[]
                {
                    "Put your microphone near your speakers and turn them up a little.",
                    "Stay quiet while it listens, about 14 seconds.",
                    "Wearing headphones? Clap once on every click instead.",
                };
                break;
            case CalStage.AudioRun:
                m.CalTitle = guitar ? "STRUM ON EVERY CLICK" : "TAP ON EVERY CLICK";
                m.CalLede = "Keep it steady, right on the click.";
                break;
            case CalStage.MicRun:
                m.CalTitle = "LISTENING FOR THE CLICKS";
                m.CalLede = "Stay quiet, or clap once on every click if you're wearing headphones.";
                break;
            case CalStage.MicDone:
                m.CalTitle = _micResult == null ? "LET'S TRY THAT AGAIN" : $"MIC DELAY  {_micResult.DelayMs} MS";
                m.CalLede = _micResult == null
                    ? "The microphone didn't hear enough of the clicks."
                    : $"How late your microphone hears. Riffover moves your singing back by this much. Steady to within {_micResult.SpreadMs} ms.";
                break;
            case CalStage.VideoRun:
                m.CalTitle = guitar ? "STRUM AS IT TOUCHES THE LINE" : "TAP AS IT TOUCHES THE LINE";
                m.CalLede = "Go by eye. No sound this time.";
                AddGems(m, CalJudgeAt(now) + VideoLeadSec);
                break;
            default:
                BuildCalibrationResult(m, audio);
                break;
        }

        if (!CalibrationRunning)
        {
            return;
        }

        var at = _calStage == CalStage.VideoRun ? CalJudgeAt(now) : HeardClickAt(now);
        m.CalProgress = (float)Math.Clamp(at / CalEnd, 0, 1);
        m.CalStatus = at < CalLead - 0.2 ? "GET READY…"
            : _calStage == CalStage.MicRun ? "LISTENING…"
            : at < CalFirst - CalPeriod / 2 ? audio ? "JUST LISTEN…" : "JUST WATCH…"
            : _calHeard == 0 && at > CalFirst + 3.5 * CalPeriod ? "NO TAPS YET: STRUM, PRESS A FRET, OR PRESS ENTER"
            : "GO!";
    }

    /// <summary>What a run found, in words: how late (or early) things reach the player, before the number.</summary>
    private void BuildCalibrationResult(HudModel m, bool audio)
    {
        if (_calResult is not { } r)
        {
            m.CalTitle = "LET'S TRY THAT AGAIN";
            m.CalLede = _calHeard == 0
                ? "We didn't get any taps. Strum, press a fret, or press Enter on the keyboard. If your guitar does nothing, test it under Settings → CONTROLLERS."
                : audio ? "Not enough of your taps landed near a click to measure. Listen to a few first, then strum once on each."
                : "Not enough of your taps landed near the line to measure. Watch a few first, then strum once on each.";
            return;
        }

        var ms = Math.Abs(r.OffsetMs);
        m.CalTitle = !r.Steady ? "A LITTLE UNEVEN" : ms < 5 ? "RIGHT ON THE BEAT" : "GOT IT";
        var found = audio
            ? ms < 5 ? "Your sound and controller have almost no delay." : $"Your taps land {ms:0} ms {(r.OffsetMs > 0 ? "after" : "before")} the click. That's your setup, not you, and Riffover makes up for it."
            : ms < 5 ? "Your screen is right in step." : $"Your picture is {ms:0} ms {(r.OffsetMs > 0 ? "late" : "early")}. Riffover moves the notes to make up for it.";
        m.CalLede = r.Steady ? found : found + " Your taps were spread out, though, so another try will give a surer number.";
    }

    private static void AddGems(HudModel m, double at)
    {
        for (var k = 0; k < CalCountIn + CalBeats; k++)
        {
            var until = CalLead + k * CalPeriod - at;
            if (until is > -0.25 and < 1.6)
            {
                m.CalGems.Add(((float)until, k < CalCountIn));
            }
        }
    }

    /// <summary>The picture step's page: the same gems falling, over and over, to watch before starting.</summary>
    private void PreviewGems(HudModel m, double now)
    {
        var t = (now - _calStart) % (CalPeriod * 8);
        for (var k = -1; k < 12; k++)
        {
            var until = k * CalPeriod - t;
            if (until is > -0.25 and < 1.6)
            {
                m.CalGems.Add(((float)until, (k + 8) % 8 < 4));
            }
        }
    }

    /// <summary>The click track: <see cref="CalLead"/> s of silence, then the count-in's drumstick click every beat (the first of each four accented).</summary>
    private static AudioStreamWav ClickTrack()
    {
        const int rate = 44100;
        const int beats = CalCountIn + CalBeats;
        var total = (int)((CalLead + beats * CalPeriod + 1.0) * rate);
        var data = new byte[total * 4]; // 16-bit stereo
        var ticks = new[] { Audio.Synth.StickClick(accent: true), Audio.Synth.StickClick(accent: false) };
        for (var k = 0; k < beats; k++)
        {
            var start = (int)Math.Round((CalLead + k * CalPeriod) * rate);
            var tick = ticks[k % 4 == 0 ? 0 : 1];
            for (var i = 0; i < tick.Length / 2 && start + i < total; i++)
            {
                for (var ch = 0; ch < 2; ch++)
                {
                    var s = (short)Math.Clamp((int)(tick[i * 2 + ch] * short.MaxValue), short.MinValue, short.MaxValue);
                    var at = ((start + i) * 2 + ch) * 2;
                    data[at] = (byte)(s & 0xff);
                    data[at + 1] = (byte)((s >> 8) & 0xff);
                }
            }
        }

        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = true, Data = data };
    }
}
