using System;
using System.Collections.Generic;
using Godot;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// SETTINGS → CALIBRATE: two short runs that set the offsets for this setup.
/// 1. AUDIO: clicks play (no picture to follow) and the player strums on each one. The taps, against what's coming out
///    of the speakers (the same reading the song clock locks to), give how late hits arrive: the audio offset.
/// 2. VIDEO: the sound is off and a gem falls to the strike line; the player strums as it crosses. Judged with the new
///    audio offset, the taps give how far the picture is off the judge: the video offset.
/// The arithmetic is <see cref="Calibration"/>; each step can be kept, retried or skipped.
/// </summary>
public partial class Main
{
    private enum CalStage
    {
        AudioRun,
        AudioDone,
        VideoRun,
        VideoDone,
    }

    /// <summary>Clicks (and gems) per run, and how far apart: 100 BPM, an easy tempo to tap to.</summary>
    private const int CalBeats = 20;
    private const double CalPeriod = 0.6;

    /// <summary>Silence before the first click or gem, to get ready.</summary>
    private const double CalLead = 1.6;

    private CalStage _calStage;
    private readonly List<double> _calTaps = new();
    private CalibrationResult? _calResult;
    private AudioStreamPlayer? _calPlayer;
    private double _calStart; // local time the run's timeline starts (video), or the click stream started (audio)
    private double _calHeardOffset = double.NaN; // heard stream position minus local time, smoothed
    private double _calLastLocal;

    private bool CalibrationRunning => _phase == Phase.Calibrate && _calStage is CalStage.AudioRun or CalStage.VideoRun;

    private void EnterCalibration()
    {
        _phase = Phase.Calibrate;
        _menuSel.Remove(Phase.Calibrate);
        StartAudioCalibration();
    }

    private void StartAudioCalibration()
    {
        _calStage = CalStage.AudioRun;
        _calTaps.Clear();
        _calResult = null;
        _calHeardOffset = double.NaN;
        _controls.ClearQueue();
        if (_calPlayer == null)
        {
            _calPlayer = new AudioStreamPlayer { Name = "CalibrationClicks", Stream = ClickTrack() };
            AddChild(_calPlayer);
        }

        _calPlayer.Play();
        _calStart = Now;
    }

    private void StartVideoCalibration()
    {
        _calPlayer?.Stop();
        _calStage = CalStage.VideoRun;
        _calTaps.Clear();
        _calResult = null;
        _controls.ClearQueue();
        _calStart = Now;
    }

    private void LeaveCalibration()
    {
        _calPlayer?.Stop();
        _controls.ClearQueue();
        EnterSettings();
        _menuSel[Phase.Settings] = "calibrate";
    }

    /// <summary>The click stream's position as heard (what's coming out of the speakers), on the local clock.</summary>
    private double HeardClickAt(double local) => double.IsNaN(_calHeardOffset) ? local - _calStart : local + _calHeardOffset;

    /// <summary>Video run: the judge's time for a local time (the run's timeline, less the audio offset).</summary>
    private double CalJudgeAt(double local) => local - _calStart - OffsetSec;

    private void TickCalibration(double now)
    {
        if (_calStage == CalStage.AudioRun && _calPlayer is { Playing: true } player)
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
                _calTaps.Add(_calStage == CalStage.AudioRun ? HeardClickAt(input.LocalTime) : CalJudgeAt(input.LocalTime));
            }
        }

        var end = CalLead + (CalBeats - 1) * CalPeriod + 0.8;
        var at = _calStage == CalStage.AudioRun ? HeardClickAt(now) : CalJudgeAt(now);
        if (at < end)
        {
            return;
        }

        _calPlayer?.Stop();
        _calResult = Calibration.Analyze(_calTaps, CalLead, CalPeriod, CalBeats);
        _calStage = _calStage == CalStage.AudioRun ? CalStage.AudioDone : CalStage.VideoDone;
        _menuSel[Phase.Calibrate] = _calResult != null ? "use" : "again";
        GD.Print($"[calibrate] {(_calStage == CalStage.AudioDone ? "audio" : "video")}: {_calTaps.Count} taps → "
            + (_calResult is { } r ? $"{r.OffsetMs:+0;-0;0} ms from {r.Used}, spread {r.SpreadMs} ms" : "no result"));
    }

    private List<MenuEntry> CalibrationMenu()
    {
        var list = new List<MenuEntry>();
        var audio = _calStage == CalStage.AudioDone;
        var old = audio ? _settings.AudioOffsetMs : _settings.VideoOffsetMs;
        if (_calResult is { } r)
        {
            var next = audio ? r.OffsetMs : old + r.OffsetMs;
            var steady = r.Steady ? "Your taps were steady." : "Your taps were a little uneven: TRY AGAIN for a surer number.";
            list.Add(new MenuEntry("use", new MenuItem("USE IT", $"{next:+0;-0;0} MS",
                    $"{(audio ? "Audio" : "Video")} offset {old:+0;-0;0} → {next:+0;-0;0} ms, from {r.Used} taps. {steady}"),
                () =>
                {
                    if (audio)
                    {
                        _settings.AudioOffsetMs = next;
                        _settings.Save();
                        StartVideoCalibration();
                    }
                    else
                    {
                        _settings.VideoOffsetMs = next;
                        _settings.Save();
                        Toast("Calibrated", $"Audio offset {_settings.AudioOffsetMs:+0;-0;0} ms · video offset {_settings.VideoOffsetMs:+0;-0;0} ms");
                        LeaveCalibration();
                    }
                }));
        }

        list.Add(new MenuEntry("again", new MenuItem("TRY AGAIN", Hint: _calResult == null
                ? "Not enough taps landed near the beat. Strum once on every one, as evenly as you can."
                : "Run this step again."),
            () =>
            {
                if (audio)
                {
                    StartAudioCalibration();
                }
                else
                {
                    StartVideoCalibration();
                }
            }));
        list.Add(new MenuEntry("skip", new MenuItem(audio ? "KEEP MY AUDIO OFFSET" : "KEEP MY VIDEO OFFSET", $"{old:+0;-0;0} MS",
                audio ? "Leave the audio offset as it is and go on to the video step." : "Leave the video offset as it is."),
            () =>
            {
                if (audio)
                {
                    StartVideoCalibration();
                }
                else
                {
                    LeaveCalibration();
                }
            }));
        list.Add(new MenuEntry("back", new MenuItem("BACK"), LeaveCalibration));
        return list;
    }

    /// <summary>What the calibration screen shows.</summary>
    private void BuildCalibrationHud(HudModel m, double now)
    {
        var audio = _calStage is CalStage.AudioRun or CalStage.AudioDone;
        m.CalStep = audio ? "STEP 1 OF 2  ·  AUDIO" : "STEP 2 OF 2  ·  VIDEO";
        m.CalRunning = CalibrationRunning;
        m.CalVideo = _calStage == CalStage.VideoRun;
        m.CalGems.Clear();
        switch (_calStage)
        {
            case CalStage.AudioRun:
                m.CalTitle = "STRUM ON EVERY CLICK";
                m.CalLede = "Listen, and strum (or press Enter) right on each click, as evenly as you can. There's nothing to watch: this measures your sound, not your screen. Pause any music first.";
                break;
            case CalStage.VideoRun:
                m.CalTitle = "STRUM AS THE GEM HITS THE LINE";
                m.CalLede = "The sound is off. Watch the gem and strum (or press Enter) the moment it crosses the line.";
                var r = CalJudgeAt(now) + VideoLeadSec;
                for (var k = 0; k < CalBeats; k++)
                {
                    var until = CalLead + k * CalPeriod - r;
                    if (until is > -0.25 and < 1.6)
                    {
                        m.CalGems.Add((float)until);
                    }
                }

                break;
            default:
                m.CalTitle = _calResult == null ? "LET'S TRY THAT AGAIN" : $"{(audio ? "AUDIO" : "VIDEO")} OFFSET  {(audio ? _calResult.OffsetMs : _settings.VideoOffsetMs + _calResult.OffsetMs):+0;-0;0} MS";
                m.CalLede = _calResult == null
                    ? "Too few taps landed near the beat to measure."
                    : audio
                        ? "How late your hits arrive against what you hear, from your speakers or headphones, controller and you. Riffover moves when hits count by this much."
                        : "How far your screen is off the beat. Riffover draws the highway this much ahead (on top of one screen refresh with VSync).";
                break;
        }

        var heardAt = audio ? HeardClickAt(now) : CalJudgeAt(now);
        var beat = (int)Math.Floor((heardAt - CalLead) / CalPeriod) + 1;
        m.CalStatus = CalibrationRunning
            ? heardAt < CalLead - 0.3 ? "GET READY…" : $"{Math.Clamp(beat, 0, CalBeats)} / {CalBeats}  ·  {_calTaps.Count} TAPS"
            : "";
    }

    /// <summary>The click track: <see cref="CalLead"/> s of silence, then a short click every beat (the first of each four higher).</summary>
    private static AudioStreamWav ClickTrack()
    {
        const int rate = 44100;
        var total = (int)((CalLead + CalBeats * CalPeriod + 1.0) * rate);
        var data = new byte[total * 2];
        for (var k = 0; k < CalBeats; k++)
        {
            var start = (int)Math.Round((CalLead + k * CalPeriod) * rate);
            var freq = k % 4 == 0 ? 2000.0 : 1500.0;
            for (var i = 0; i < rate * 0.03 && start + i < total; i++)
            {
                var t = i / (double)rate;
                var v = Math.Sin(2 * Math.PI * freq * t) * Math.Exp(-t * 140) * 0.8;
                var s = (short)(v * short.MaxValue);
                data[(start + i) * 2] = (byte)(s & 0xff);
                data[(start + i) * 2 + 1] = (byte)((s >> 8) & 0xff);
            }
        }

        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = false, Data = data };
    }
}
