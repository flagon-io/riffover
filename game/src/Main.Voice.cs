using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game.Vocals;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Voices: what a vocal part is sung with. A microphone (Godot's AudioStreamMicrophone into a
/// silent bus with an AudioEffectCapture, downmixed and read for pitch at about 16 kHz), or the
/// virtual singer (<see cref="VirtualSinger"/>), which sings the part itself so vocals can be
/// played with no microphone. Either one hands back pitch readings in song time, the microphone's
/// moved back by its delay (Settings → CONTROLLERS → MICROPHONE). Microphones are untested with Riffover so far
/// and the game says so wherever they're offered.
/// </summary>
public partial class Main
{
    /// <summary>A voice: started for a song, polled every frame for readings in song time.</summary>
    private interface IVoice
    {
        string Name { get; }

        /// <summary>The loudness of the last poll, dBFS (-120 for silence or nothing heard).</summary>
        double LevelDb { get; }

        void Start();

        void Stop();

        /// <summary>Readings since the last poll, in song time (<paramref name="songAt"/> turns a local time into song time).</summary>
        void Poll(double now, Func<double, double> songAt, Action<PitchReading> onReading);

        /// <summary>How far behind the song a reading can arrive (the microphone's delay, the pitch window, a frame): phrases settle that much later.</summary>
        double LagSec { get; }
    }

    /// <summary>The rate the microphone is read for pitch at: the mix rate divided down to about this.</summary>
    private const int VoiceRate = 16000;

    private sealed class MicVoice : IVoice
    {
        private const string BusName = "Voice";
        private readonly Main _main;
        private AudioStreamPlayer? _player;
        private AudioEffectCapture? _capture;
        private PitchTracker? _tracker;
        private int _factor = 3;
        private int _rate = VoiceRate;
        private double _acc;
        private int _accN;
        private float[] _chunk = Array.Empty<float>();

        /// <summary>When set, every downmixed sample is kept here too (mic calibration), with the local time of the first.</summary>
        public List<float>? Recording;
        public double RecordingStart = double.NaN;

        public MicVoice(Main main) => _main = main;

        public string Name => _main._settings.MicDevice ?? "Default microphone";

        public double LagSec => _main._settings.MicDelayMs / 1000.0 + (_tracker?.Detector.WindowSize ?? VoiceRate / 20) / (double)(_rate > 0 ? _rate : VoiceRate) + 0.05;

        public double LevelDb { get; private set; } = -120;

        public int Rate => _rate;

        public void Start()
        {
            var bus = AudioServer.GetBusIndex(BusName);
            if (bus < 0)
            {
                AudioServer.AddBus();
                bus = AudioServer.BusCount - 1;
                AudioServer.SetBusName(bus, BusName);
                AudioServer.SetBusSend(bus, "Master");
                AudioServer.SetBusVolumeDb(bus, -80); // heard by the capture (before the fader), never by the player
                AudioServer.AddBusEffect(bus, new AudioEffectCapture { BufferLength = 0.5f });
            }

            _capture = (AudioEffectCapture)AudioServer.GetBusEffect(bus, 0);
            _capture.ClearBuffer();
            AudioServer.InputDevice = _main._settings.MicDevice is { } device && AudioServer.GetInputDeviceList().Contains(device) ? device : "Default";

            var mix = (int)AudioServer.GetMixRate();
            _factor = Math.Max(1, (int)Math.Round(mix / (double)VoiceRate));
            _rate = mix / _factor;
            _tracker = new PitchTracker(_rate);
            _acc = 0;
            _accN = 0;
            if (_player == null)
            {
                _player = new AudioStreamPlayer { Name = "Microphone", Stream = new AudioStreamMicrophone(), Bus = BusName };
                _main.AddChild(_player);
            }

            _player.Play();
            GD.Print($"[voice] microphone on: {AudioServer.InputDevice} at {mix} Hz (read at {_rate} Hz)");
        }

        public void Stop()
        {
            _player?.Stop();
            _capture?.ClearBuffer();
            LevelDb = -120;
        }

        public void Poll(double now, Func<double, double> songAt, Action<PitchReading> onReading)
        {
            if (_capture == null || _tracker == null)
            {
                return;
            }

            var frames = _capture.GetFramesAvailable();
            if (frames <= 0)
            {
                return;
            }

            var buf = _capture.GetBuffer(frames);
            if (_chunk.Length < buf.Length / _factor + 1)
            {
                _chunk = new float[buf.Length / _factor + 1];
            }

            var n = 0;
            double energy = 0;
            foreach (var f in buf)
            {
                var mono = (f.X + f.Y) * 0.5;
                energy += mono * mono;
                _acc += mono;
                if (++_accN == _factor)
                {
                    _chunk[n++] = (float)(_acc / _factor);
                    _acc = 0;
                    _accN = 0;
                }
            }

            LevelDb = buf.Length > 0 && energy > 0 ? 10 * Math.Log10(energy / buf.Length) : -120;
            if (Recording != null)
            {
                if (double.IsNaN(RecordingStart))
                {
                    RecordingStart = now - n / (double)_rate;
                }

                Recording.AddRange(_chunk.AsSpan(0, n).ToArray());
            }

            // The chunk's last sample arrived now; each reading is that much earlier, less the microphone's delay.
            var delay = _main._settings.MicDelayMs / 1000.0;
            var end = _tracker.Time + n / (double)_rate; // stream time of the chunk's last sample
            _tracker.Push(_chunk.AsSpan(0, n), r =>
            {
                var local = now - (end - r.T) - delay;
                onReading(r with { T = songAt(local) });
            });
        }
    }

    /// <summary>The virtual singer as a voice: it sings the part in time with the song (restarting on a seek back).</summary>
    private sealed class VirtualVoice : IVoice
    {
        private readonly VocalPart _part;
        private VirtualSinger _singer;
        private PitchTracker _tracker = new(VoiceRate);
        private double _rendered = double.NaN;
        private double _base;

        public VirtualVoice(VocalPart part)
        {
            _part = part;
            _singer = Fresh();
        }

        public string Name => "Virtual singer";

        public double LagSec => _tracker.Detector.WindowSize / (double)VoiceRate + 0.02;

        public double LevelDb { get; private set; } = -120;

        private VirtualSinger Fresh() => new(_part, VoiceRate) { OffBy = 0.2, Skip = 0.05 };

        public void Start() => _rendered = double.NaN;

        public void Stop() => LevelDb = -120;

        public void Poll(double now, Func<double, double> songAt, Action<PitchReading> onReading)
        {
            var song = songAt(now);
            if (double.IsNaN(_rendered) || song < _rendered - 0.05 || song - _rendered > 1)
            {
                // A start, a seek or a stall: begin again from here.
                _singer = Fresh();
                _tracker = new PitchTracker(VoiceRate);
                _base = song;
                _rendered = song;
                return;
            }

            var samples = _singer.Render(_rendered, song);
            if (samples.Length == 0)
            {
                return;
            }

            _rendered += samples.Length / (double)VoiceRate;
            double energy = 0;
            foreach (var s in samples)
            {
                energy += s * s;
            }

            LevelDb = energy > 0 ? 10 * Math.Log10(energy / samples.Length) : -120;
            var start = _base;
            _tracker.Push(samples, r => onReading(r with { T = start + r.T }));
        }
    }

    private MicVoice? _mic;

    /// <summary>The microphone, made once.</summary>
    private MicVoice Mic => _mic ??= new MicVoice(this);

    /// <summary>The voice a vocal part is sung with now: the microphone, or the virtual singer for this part.</summary>
    private IVoice VoiceFor(VocalPart part) => _settings.VoiceInput == "virtual" ? new VirtualVoice(part) : Mic;

    // --- Settings → CONTROLLERS → MICROPHONE --------------------------------------------------------------------------------

    /// <summary>The microphone runs while its settings section is open, so the player sees it hearing them.</summary>
    private bool _micMonitoring;
    private PitchReading? _micLast;

    private void TickMicMonitor(double now)
    {
        var want = _phase == Phase.Settings && _settingsSection == "mic" && _settingsPage == SettingsPage.Main && _settings.VoiceInput == "mic";
        if (want != _micMonitoring)
        {
            _micMonitoring = want;
            if (want)
            {
                Mic.Start();
            }
            else
            {
                Mic.Stop();
                _micLast = null;
            }
        }

        if (_micMonitoring)
        {
            Mic.Poll(now, t => t, r => _micLast = r.Voiced || _micLast is not { Voiced: true } last || r.T - last.T > 0.3 ? r : last);
        }
    }

    /// <summary>"▮▮▮▯▯▯ · A3": how loud the microphone hears and the note it reads, for the MICROPHONE row.</summary>
    private string MicMeter()
    {
        var level = _micMonitoring ? Mic.LevelDb : -120;
        var bars = (int)Math.Clamp(Math.Round((level + 60) / 10), 0, 6);
        var note = _micLast is { Voiced: true } r ? "  ·  " + NoteName(r.Midi) : "";
        return new string('▮', bars) + new string('▯', 6 - bars) + note;
    }

    private static string NoteName(double midi)
    {
        string[] names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        var n = (int)Math.Round(midi);
        return $"{names[((n % 12) + 12) % 12]}{n / 12 - 1}";
    }

    /// <summary>The MICROPHONE section's rows (Main.SettingsSections.cs shows them).</summary>
    private List<MenuEntry> VoiceEntries()
    {
        var s = _settings;
        var devices = AudioServer.GetInputDeviceList();
        var device = s.MicDevice ?? "Default";
        var list = new List<MenuEntry>
        {
            new("voiceinput", new MenuItem("SING WITH", s.VoiceInput == "virtual" ? "VIRTUAL SINGER" : "MICROPHONE",
                s.VoiceInput == "virtual"
                    ? "The virtual singer sings vocal parts for you, a little sharp and missing a note now and then: to try vocals with no microphone."
                    : $"A microphone sings vocal parts. {Platform.Untested.Microphones}",
                Adjustable: true, Badge: s.VoiceInput == "mic" ? Platform.Untested.Badge : ""),
                () => ToggleVoice(), _ => ToggleVoice()),
        };

        if (s.VoiceInput == "mic")
        {
            list.Add(new("micdevice", new MenuItem("MICROPHONE", Short(device.ToUpperInvariant(), 28),
                    $"Hearing: {MicMeter()}. ◀ ▶ to pick another microphone ({devices.Length} found). Sing or talk: the bars should move.", Adjustable: true),
                () => StepMic(devices, 1), d => StepMic(devices, d)));
            list.Add(new("micdelay", new MenuItem("MIC DELAY", $"{s.MicDelayMs} MS",
                    "How late your microphone hears. CALIBRATE MIC measures it; or nudge it if your singing is judged late (raise it) or early (lower it).", Adjustable: true),
                null, d =>
                {
                    s.MicDelayMs = Math.Clamp(s.MicDelayMs + d * 5, 0, 400);
                    s.Save();
                }));
            list.Add(new("miccal", new MenuItem("CALIBRATE MIC", "",
                    "Clicks play and the microphone listens for them: put it near your speakers. With headphones on, clap on each click instead."),
                EnterMicCalibration));
        }

        return list;

        void ToggleVoice()
        {
            s.VoiceInput = s.VoiceInput == "virtual" ? "mic" : "virtual";
            s.Save();
        }

        void StepMic(string[] names, int d)
        {
            var options = new List<string?> { null };
            options.AddRange(names.Where(n => n != "Default"));
            var i = Math.Max(0, options.IndexOf(s.MicDevice));
            s.MicDevice = options[(i + Math.Sign(d) + options.Count) % options.Count];
            s.Save();
            if (_micMonitoring)
            {
                Mic.Stop();
                Mic.Start();
            }
        }
    }

    // --- CALIBRATE MIC ----------------------------------------------------------------------------------------

    private MicDelay? _micResult;

    private void EnterMicCalibration()
    {
        _micMonitoring = false;
        _phase = Phase.Calibrate;
        CalReady(CalStage.MicReady);
    }

    /// <summary>A run stopped before its end: throw away what was recorded.</summary>
    private void StopMicRun()
    {
        Mic.Recording = null;
        Mic.Stop();
    }

    private void StartMicCalibration()
    {
        BeginCalibrationRun(CalStage.MicRun);
        _micResult = null;
        Mic.Recording = new List<float>();
        Mic.RecordingStart = double.NaN;
        Mic.Start();
        PlayClicks();
        _calStart = Now;
    }

    /// <summary>The mic run each frame: keep the recording coming in.</summary>
    private void TickMicCalibration(double now) => Mic.Poll(now, t => t, _ => { });

    /// <summary>The mic run is over: find the clicks in the recording against when they came out of the speakers.</summary>
    private void FinishMicCalibration()
    {
        var rec = Mic.Recording ?? new List<float>();
        var start = Mic.RecordingStart;
        Mic.Recording = null;
        Mic.Stop();
        if (rec.Count == 0 || double.IsNaN(start) || double.IsNaN(_calHeardOffset))
        {
            _micResult = null;
            GD.Print("[calibrate] mic: nothing recorded");
            return;
        }

        // A click came out of the speakers at local time (its stream time - heard offset); in the recording's own time, less its start.
        var clicks = Enumerable.Range(0, CalCountIn + CalBeats).Select(k => CalLead + k * CalPeriod - _calHeardOffset - start).ToList();
        _micResult = MicCalibration.Analyze(rec.ToArray(), Mic.Rate, clicks);
        GD.Print($"[calibrate] mic: {rec.Count} samples → " + (_micResult is { } r ? $"{r.DelayMs} ms from {r.Used}, spread {r.SpreadMs} ms" : "no result"));
    }

    private List<MenuEntry> MicCalibrationMenu()
    {
        if (_calStage == CalStage.MicReady)
        {
            return new List<MenuEntry>
            {
                new("start", new MenuItem("START", Hint: "The clicks begin a moment after you press this."), StartMicCalibration),
                new("sample", new MenuItem("HEAR THE CLICK", Hint: "Plays four clicks, so you can set your volume. Nothing is measured."), SampleClicks),
                CalBackEntry(),
            };
        }

        var list = new List<MenuEntry>();
        if (_micResult is { } r)
        {
            list.Add(new MenuEntry("use", new MenuItem("USE IT", $"{r.DelayMs} MS", $"Mic delay {_settings.MicDelayMs} → {r.DelayMs} ms, from {r.Used} clicks."),
                () =>
                {
                    _settings.MicDelayMs = r.DelayMs;
                    _settings.Save();
                    Toast("Microphone calibrated", $"Mic delay {r.DelayMs} ms · {Platform.Untested.Connected(Mic.Name)}");
                    LeaveCalibration(done: true);
                }));
        }

        list.Add(new MenuEntry("again", new MenuItem("TRY AGAIN", Hint: _micResult == null
                ? "The microphone didn't hear enough clicks. Turn the speakers up and put the microphone near them, or clap on each click."
                : "Run it again."),
            () => CalReady(CalStage.MicReady)));
        list.Add(new MenuEntry("skip", new MenuItem("KEEP MY MIC DELAY", $"{_settings.MicDelayMs} MS", "Leave it as it is."), () => LeaveCalibration()));
        return list;
    }
}
