using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using Riffover.Charts;
using Riffover.Game;

namespace Riffover;

/// <summary>
/// <c>--smoke-play=SECONDS</c>: CI plays every exported build before publishing it (.github/workflows/dev-build.yml).
/// Unlike the dev flags, this works in exported builds; it changes nothing unless asked for. The game writes a short
/// song of its own (a generated chart and silence, so no licensed audio is needed), goes through the first-time setup with
/// a gamepad's buttons (the controller test, then calibration, tapping a little late on purpose), opens the band lobby, seats a
/// second player (on a guitar that shows up as two devices, which must still be one player), picks guitar for both, and plays: the bot (<see cref="TickBot"/>) hits every note. After SECONDS of
/// song it checks every player scored with high accuracy. Then it works the pause menu with a gamepad's buttons, sent as
/// real input events (DIFFICULTY with ◀ ▶, its dialog, back out, pick, Start to resume at the new difficulty), and the
/// bot stops playing: with NO FAIL off, its default, the crowd must give up and the song fail. It prints <c>[smoke] PASS</c> or <c>[smoke] FAIL …</c>, and
/// quits with 0 or 1. With <c>--smoke-watch</c> as well it does one thing instead: the bot plays alone, its run is
/// watched back from its replay, and the score has to be the same at every moment. With <c>--smoke-freestyle</c> on top, the bot improvises a
/// solo with FREESTYLE SOLOS on instead, and nothing outside the solo may be missed. With <c>--smoke-tour</c>, the bot plays two
/// gigs of a tour instead: it wins one, takes a boost, and walks out of the next. Run it with a throwaway user folder: it adds its song folder to the settings.
/// </summary>
public partial class Main
{
    private static readonly double SmokeSeconds =
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--smoke-play=", StringComparison.Ordinal)) is { } arg
        && double.TryParse(arg["--smoke-play=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? Math.Clamp(s, 5, 120) : 0;

    private static bool SmokeOn => SmokeSeconds > 0;

    private const string SmokeTitle = "Riffover smoke test";
    private const double SmokeLength = 140; // seconds of song, past any smoke run
    private const double SmokeTimeout = 215; // seconds from launch before giving up

    private int _smokeStep;
    private double _smokePlayingAt = -1;
    private bool _smokeDone;

    /// <summary>The bot has put its guitar down, so everyone misses and the song has to fail.</summary>
    private bool _smokeSitsOut;

    private int _smokePress;
    private double _smokePressAt;
    private Difficulty _smokeDifficulty;
    private const double SmokeFailWithin = 40; // seconds of nothing but misses: a full crowd meter empties well inside it

    /// <summary>Before the first scan of the songs folders: the smoke test's own song, and its folder in the settings.</summary>
    private void PrepareSmoke()
    {
        if (!SmokeOn)
        {
            return;
        }

        var dir = ProjectSettings.GlobalizePath("user://smoke-song");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "song.ini"),
            $"[song]\nname = {SmokeTitle}\nartist = Riffover\ncharter = Riffover\nsong_length = {(int)(SmokeLength * 1000)}\n");
        File.WriteAllText(Path.Combine(dir, "notes.chart"), SmokeChart());
        File.WriteAllBytes(Path.Combine(dir, "song.wav"), SilentWav(SmokeLength));
        if (!_settings.SongFolders.Contains(dir))
        {
            _settings.SongFolders.Add(dir);
        }

        GD.Print($"[smoke] playing {SmokeSeconds:0} s of a generated song from {dir}");
    }

    /// <summary>120 BPM, a note every half beat across the five lanes with a chord every bar, from two seconds in.</summary>
    private static string SmokeChart()
    {
        const int res = 192;
        var sb = new StringBuilder();
        sb.Append("[Song]\n{\n  Name = \"").Append(SmokeTitle).Append("\"\n  Artist = \"Riffover\"\n  Charter = \"Riffover\"\n  Resolution = ")
            .Append(res).Append("\n  Offset = 0\n}\n[SyncTrack]\n{\n  0 = TS 4\n  0 = B 120000\n}\n[Events]\n{\n").Append(SmokeFreestyle ? "  1920 = E \"section Guitar Solo\"\n  4224 = E \"section Outro\"\n" : "").Append("}\n"); // seconds 5 to 11
        SmokeNotes(sb, "ExpertSingle");
        SmokeNotes(sb, "HardSingle"); // a second difficulty, to switch to
        return sb.ToString();
    }

    private static void SmokeNotes(StringBuilder sb, string section)
    {
        const int res = 192;
        sb.Append('[').Append(section).Append("]\n{\n");
        var halfBeats = (int)((SmokeLength - 4) * 4); // two per beat, two beats a second
        for (var i = 0; i < halfBeats; i++)
        {
            var tick = 4 * res + i * res / 2;
            var lane = i % 5;
            sb.Append("  ").Append(tick).Append(" = N ").Append(lane).Append(" 0\n");
            if (i % 8 == 0)
            {
                sb.Append("  ").Append(tick).Append(" = N ").Append((lane + 2) % 5).Append(" 0\n");
            }
        }

        sb.Append("}\n");
    }

    /// <summary>Silence as a WAV: 8 kHz, 8-bit, mono.</summary>
    private static byte[] SilentWav(double seconds)
    {
        const int rate = 8000;
        var samples = (int)(seconds * rate);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + samples);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1); // PCM
        w.Write((short)1); // mono
        w.Write(rate);
        w.Write(rate); // bytes a second
        w.Write((short)1); // block align
        w.Write((short)8); // bits
        w.Write("data"u8);
        w.Write(samples);
        w.Write(Enumerable.Repeat((byte)128, samples).ToArray()); // 8-bit silence is the middle value
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Each frame: the next step of the smoke test, and the verdict.</summary>
    private void TickSmoke()
    {
        if (!SmokeOn || _smokeDone || Loading)
        {
            return;
        }

        if (Now > SmokeTimeout)
        {
            SmokeFinish(false, $"timed out at step {_smokeStep} on {_phase} ({_library.Count} songs)");
            return;
        }

        var song = _library.FirstOrDefault(x => x.Title == SmokeTitle);
        if (SmokeWatch)
        {
            TickSmokeWatch(song);
            return;
        }

        if (SmokeDrop)
        {
            TickSmokeDrop(song);
            return;
        }

        if (SmokeTour)
        {
            TickSmokeTour(song);
            return;
        }

        switch (_smokeStep)
        {
            case 0 when !_smokeSetUp:
                if (Now >= _smokePressAt && SmokeSetup() is { } setupWrong)
                {
                    SmokeFinish(false, $"the setup: {setupWrong} (step {_smokePress}, on {_phase}, {_setupStage}, {_calStage}, row {_menuSel.GetValueOrDefault(_phase)})");
                }

                break;
            case 0 when _phase == Phase.Menu && song != null:
                (_smokePress, _smokeStep) = (0, 11);
                break;
            case 11:
                if (Now >= _smokePressAt && SmokeNotesPopover() is { } notesWrong)
                {
                    SmokeFinish(false, $"WHAT'S NEW: {notesWrong} (press {_smokePress}, on {_phase}, {_hud.NotesAt} down)");
                }

                break;
            case 10:
                if (Now >= _smokePressAt && SmokeSort() is { } sortWrong)
                {
                    SmokeFinish(false, $"SORT SONGS: {sortWrong} (press {_smokePress}, on {_phase}, {_settings.SongSort}, row {_menuSel.GetValueOrDefault(_phase)})");
                }

                break;
            case 1 when BandLobbyOpen && song != null:
                // Player 2 joins with a guitar that shows up as two devices, pressing Green twice: still one player.
                if (_smokePress < 2)
                {
                    if (Now >= _smokePressAt)
                    {
                        _smokePressAt = Now + 0.3;
                        var both = _smokePress++ == 0 ? new[] { 2, InputDevices.FirstXboxOne + 2 } : new[] { InputDevices.FirstXboxOne + 2, 2 };
                        SmokePressPad(JoyButton.A, both);
                    }

                    break;
                }

                if (Now < _smokePressAt)
                {
                    break;
                }

                if (_lobby.Count != 2 || _lobby.SeatOf(2) != 1)
                {
                    SmokeFinish(false, $"one guitar seen as two devices made {_lobby.Count} players");
                    break;
                }

                _smokePress = 0;
                EnterPartSelect(song, Phase.Room);
                _smokeStep = 2;
                break;
            case 2 when _phase == Phase.Part:
                foreach (var p in _plays.Where(p => p.Lobby.Owner.IsLocal && p.Step < 2))
                {
                    PartConfirm(p);
                }

                break;
            case 2 when _phase is Phase.Intro or Phase.Playing:
                _smokeStep = 3;
                break;
            case 3 when _phase == Phase.Playing && _smokePlayingAt < 0:
                _smokePlayingAt = Now;
                break;
            case 3 when _smokePlayingAt >= 0 && Now - _smokePlayingAt >= SmokeSeconds:
                var players = LocalOnStage.ToList();
                var report = string.Join(", ", players.Select(p => $"{p.Label}: {StateOf(p).Score} ({StateOf(p).AccuracyPct}%)"));
                var ok = players.Count >= 2 && players.All(p => StateOf(p).Score > 0 && StateOf(p).AccuracyPct >= 90);
                GD.Print($"[smoke] {players.Count} players: {report}");
                if (!ok)
                {
                    SmokeFinish(false, $"{players.Count} players: {report}");
                    break;
                }

                _smokeDifficulty = P1.Part.Difficulty;
                OnEscapeInSong();
                _smokePressAt = Now + 0.3;
                _smokeStep = 4;
                break;
            case 4 when Now >= _smokePressAt:
                _smokePressAt = Now + 0.15;
                if (SmokePauseMenu() is { } wrong)
                {
                    SmokeFinish(false, $"the pause menu: {wrong} (press {_smokePress}, on {_phase}, row {_menuSel.GetValueOrDefault(_phase)})");
                }

                break;
            case 5 when _phase == Phase.Playing && _smokePlayingAt < 0:
                _smokePlayingAt = Now;
                if (P1.Part.Difficulty == _smokeDifficulty)
                {
                    SmokeFinish(false, $"resumed still on {_smokeDifficulty}");
                }

                break;
            case 5 when _phase == Phase.Results:
                SmokeFinish(_results is { Abandoned: true } && OnStage.All(p => p.Seat.Out), $"switched to {P1.Part.Difficulty}, then failed after {Now - _smokePlayingAt:0.0}s of misses");
                break;
            case 5 when _smokePlayingAt >= 0 && Now - _smokePlayingAt > SmokeFailWithin:
                SmokeFinish(false, $"nobody failed in {SmokeFailWithin:0}s of misses (no fail {(NoFail ? "on" : "off")}, crowd meter {P1.Health.Value:0.00})");
                break;
        }
    }

    private static readonly bool SmokeWatch = OS.GetCmdlineUserArgs().Contains("--smoke-watch");
    private static readonly bool SmokeFreestyle = OS.GetCmdlineUserArgs().Contains("--smoke-freestyle");
    private Online.GhostRun? _smokeGhost;
    private int _smokeSolo;
    private int _smokeOff;

    /// <summary>--smoke-watch: play alone, end the run, WATCH IT BACK, and compare the score with the run's own all the way.</summary>
    private void TickSmokeWatch(SongEntry? song)
    {
        var t = SongTimeAt(Now);
        switch (_smokeStep)
        {
            case 0 when song != null && Now > 2:
                _settings.SetupDone = true;
                EnterMenu("", "");
                P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
                _mods = _mods with { FreeSolos = SmokeFreestyle };
                P1.Judge.FreestyleEnded += r => _smokeSolo = r.Notes;
                StartSong(song);
                _smokeStep = 1;
                break;
            case 1 when _phase == Phase.Playing && t > SmokeSeconds:
                if (SmokeFreestyle)
                {
                    SmokeFinish(_smokeSolo >= 10 && P1.Judge.Misses == 0 && P1.Judge.Hits > 10 && _run.Modified,
                        $"{_smokeSolo} notes in the freestyle solo, {P1.Judge.Hits} hits and {P1.Judge.Misses} misses outside it");
                    break;
                }

                ShowResults(abandoned: false);
                _smokeStep = 2;
                break;
            case 2 when _phase == Phase.Results:
                var entry = _lastReplay == null ? null : ResultsMenu().FirstOrDefault(e => e.Id == "watch");
                if (entry == null || !Bests.Has(_songKey, P1.Part))
                {
                    SmokeFinish(false, $"the run left {(_lastReplay == null ? "no replay" : entry == null ? "nothing to watch" : "no best run")}");
                    break;
                }

                _smokeGhost = Online.GhostRun.From(_lastReplay!, "");
                entry.Activate!();
                _smokeStep = 3;
                break;
            case 3 when _phase == Phase.Playing:
                var (shown, then) = (P1.Judge.Score, _smokeGhost!.At(t));
                _smokeOff = Math.Max(_smokeOff, Math.Abs(shown - then));
                if (t > SmokeSeconds - 1)
                {
                    SmokeFinish(Rewatching && shown > 0 && P1.Judge.Misses == 0 && _smokeOff <= 400 && !_run.Ranked,
                        $"watched a run back: {shown} points, {_smokeOff} at most from the run's own (one frame is up to a chord)");
                }

                break;
        }
    }

    private static readonly bool SmokeDrop = OS.GetCmdlineUserArgs().Contains("--smoke-drop");

    /// <summary>--smoke-drop: play alone, let a second player in from the pause menu, play on together, and take them off stage again.</summary>
    private void TickSmokeDrop(SongEntry? song)
    {
        if (Now < _smokePressAt)
        {
            return;
        }

        _smokePressAt = Now + 0.3;
        var row = _menuSel.GetValueOrDefault(_phase) ?? "";
        bool Must(bool ok, string wrong)
        {
            if (!ok)
            {
                SmokeFinish(false, $"{wrong} (step {_smokeStep}, on {_phase}, {_dropStep}, row {row}, {_lobby.Count} players)");
            }

            return ok;
        }

        switch (_smokeStep)
        {
            case 0 when song != null && Now > 2:
                _settings.SetupDone = true;
                EnterMenu("", "");
                P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
                EnterPartSelect(song, Phase.Setlist);
                _smokeStep = 1;
                break;
            case 1 when _phase == Phase.Part:
                PartConfirm(P1);
                break;
            case 1 or 7 when _phase == Phase.Playing && SongTimeAt(Now) > (_smokeStep == 1 ? 4 : _smokeAt + 5):
                if (_smokeStep == 7)
                {
                    var p2 = _plays[1];
                    // The bot lets the odd one go on a slow frame.
                    if (!Must(_lobby.Count == 2 && p2.Seat.Hits > 4 && p2.Seat.Misses <= 2 && P1.Seat.Misses <= 3 && P1.Seat.Hits > _smokeOff + 4,
                            $"player 1 hit {P1.Seat.Hits} (from {_smokeOff}) and missed {P1.Seat.Misses}, player 2 hit {p2.Seat.Hits} and missed {p2.Seat.Misses}"))
                    {
                        break;
                    }
                }

                _playedDevice = 0; // the bot has no controller: player 1's is the first
                (_smokeOff, _smokeAt) = (P1.Seat.Hits, SongTimeAt(Now));
                OnEscapeInSong();
                _smokeStep++;
                break;
            case 2 or 8 when _phase == Phase.Paused:
                if (row != "players")
                {
                    SmokePressPad(JoyButton.DpadDown, 0);
                    Must(++_smokeBeat < 24, "d-pad down never reached PLAYERS");
                    break;
                }

                SmokePressPad(JoyButton.A, 0);
                _smokeStep++;
                break;
            case 3 when Must(_dropStep == DropStep.Wait, "PLAYERS didn't ask for a new player"):
                SmokePressPad(JoyButton.A, 2);
                _smokeStep = 4;
                break;
            case 4 when Must(_dropStep == DropStep.Part, "Green on another controller didn't join"):
                SmokePressPad(JoyButton.A, 2);
                _smokeStep = 5;
                break;
            case 5 when Must(_dropStep == DropStep.Difficulty, "picking a part didn't go on to the difficulty"):
                SmokePressPad(JoyButton.A, 2);
                _smokeStep = 6;
                break;
            case 6 when Must(_dropStep == DropStep.Closed && _lobby.Count == 2 && _lobby.SeatOf(2) == 1 && _lobby.SeatOf(0) == 0 && row == "resume", "the new player didn't get a seat"):
                SmokePressPad(JoyButton.A, 2);
                _smokeStep = 7;
                break;
            case 9 when Must(_dropStep == DropStep.List && row is "drop1" or "", "PLAYERS didn't list player 2"):
                SmokePressPad(JoyButton.A, 0);
                _smokeStep = 10;
                break;
            case 10:
                SmokeFinish(_dropStep == DropStep.Closed && _lobby.Count == 1 && _phase == Phase.Paused && P1.Seat.Hits == _smokeOff && _run.Ranked,
                    $"player 2 joined at {_plays[1].JoinedAt:0.0}s and left at {_smokeAt:0.0}s; player 1 played on ({P1.Seat.Hits} hits)");
                break;
        }
    }

    private double _smokeAt;

    private static readonly bool SmokeTour = OS.GetCmdlineUserArgs().Contains("--smoke-tour");

    /// <summary>--smoke-tour: a gig from the cards to its results and back, a boost, and leaving the next one, all through the menus' own rows.</summary>
    private void TickSmokeTour(SongEntry? song)
    {
        void Press(string id)
        {
            _entries = BuildEntries(_bridge.Current);
            if (_entries.FirstOrDefault(e => e.Id == id) is not { Item.Enabled: true, Activate: { } go })
            {
                SmokeFinish(false, $"no {id} to choose at step {_smokeStep} on {_phase}: {string.Join(", ", _entries.Select(e => e.Id))}");
                return;
            }

            go();
            _smokeStep++;
        }

        switch (_smokeStep)
        {
            case 0 when song != null && Now > 2:
                _settings.SetupDone = true;
                EnterMenu("", "");
                P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
                EnterTour();
                Press("start");
                _tour.Run!.Offers[0] = _tour.Run.Offers[0] with { Goal = new TourGoal(GoalKind.Accuracy, 1) }; // the smoke run stops long before the song's end
                _tour.Run.Boosts.AddRange(new[] { TourBoost.LoyalCrowd, TourBoost.LooseHands });
                _mods = RunMods.None with { Order = NoteOrder.Mirror }; // left on from before: no part of a gig
                break;
            case 1:
                Press("gig0");
                break;
            case 2 or 7 when _phase == Phase.Part:
                PartConfirm(P1);
                break;
            case 2 when _phase == Phase.Playing && SongTimeAt(Now) > SmokeSeconds:
                if (!P1.Health.Loyal)
                {
                    SmokeFinish(false, "LOYAL CROWD did nothing");
                    break;
                }

                ShowResults(abandoned: false);
                _smokeStep = 3;
                break;
            case 3 when _phase == Phase.Results:
                if (_scores.Get(_songKey, Instrument.Guitar, Difficulty.Expert) != null || _scores.Get(_songKey + "#ms10", Instrument.Guitar, Difficulty.Expert) == null)
                {
                    SmokeFinish(false, "a gig with LOOSE HANDS wasn't kept apart from the song's own best");
                    break;
                }

                Press("tour");
                break;
            case 4 when _phase == Phase.Tour:
                if (_tour.Run is not { Stop: 1, Chances: 3, Fans: > 0 } run || !_run.Modified)
                {
                    SmokeFinish(false, $"the first gig left stop {_tour.Run?.Stop}, {_tour.Run?.Chances} chances, {_tour.Run?.Fans} fans");
                    break;
                }

                run.BoostOffers[0] = TourBoost.HotStart;
                Press("boost0");
                break;
            case 5:
                Press("gig1");
                _smokeStep = 7;
                break;
            case 7 when _phase == Phase.Playing && SongTimeAt(Now) > 1:
                if (P1.Judge.SurgeMeter < 0.5f || !_run.Modified)
                {
                    SmokeFinish(false, $"HOT START gave {P1.Judge.SurgeMeter:0.00} Surge (kept apart: {_run.Modified})");
                    break;
                }

                OnEscapeInSong();
                _smokeStep = 8;
                break;
            case 8 when _phase == Phase.Paused:
                Press("leave");
                SmokeFinish(_phase == Phase.Tour && _tour.Run is { Stop: 1, Chances: 2 } && Tour.Load(TourPath).Run is { Chances: 2 },
                    $"toured: {_tour.Fans} fans, then left a gig with {_tour.Run?.Chances} chances to go");
                break;
        }
    }

    private bool _smokeSetUp;
    private int _smokeBeat;
    private const double SmokeTapLate = 0.03;

    /// <summary>
    /// The first-time setup, a press at a time: nothing may start by itself, a run must stop on Start, and tapping late must
    /// come out as an offset. Says what's wrong, or null.
    /// </summary>
    private string? SmokeSetup()
    {
        var row = _entries.Count == 0 ? "" : _entries[SelectedIndex(_entries)].Id;
        void Next(double wait, params JoyButton[] buttons)
        {
            foreach (var b in buttons)
            {
                SmokePressPad(b, 0);
            }

            _smokePress++;
            _smokePressAt = Now + wait;
        }

        switch (_smokePress)
        {
            case 0 when _phase != Phase.Menu:
                return null; // still starting
            case 0:
                EnterSetup();
                Next(0.3);
                return null;
            case 1:
                Next(0.3, JoyButton.DpadDown); // from FULLSCREEN to WINDOWED: CI's screen stays as it is
                return row == "screen:Fullscreen" ? null : "didn't open on the screen step";
            case 2:
                Next(0.3, JoyButton.DpadDown);
                return null;
            case 3:
                Next(0.3, JoyButton.A);
                return row == "screen:Windowed" ? null : "d-pad down didn't reach WINDOWED";
            case 4:
                Next(0.3, JoyButton.A);
                return row == "next" ? null : "picking a screen didn't go to NEXT";
            case 5:
                if (_setupStage != SetupStage.Controller)
                {
                    return "NEXT didn't go to the controller step";
                }

                StartPadTest();
                Next(0.3, JoyButton.A, JoyButton.B, JoyButton.Y, JoyButton.X, JoyButton.LeftShoulder);
                return null;
            case 6:
                Next(1.2, JoyButton.DpadDown);
                return PadTestRunning && _padSeen.Count(x => x) == 5 ? null : "five frets didn't light up five lights";
            case 7:
                Next(1.0, JoyButton.A);
                return _setupStage == SetupStage.PadDone && PadAllSeen && row == "next" ? null : "every light on didn't finish the controller test";
            case 8:
                Next(1.0, JoyButton.A); // a second after opening, it must still be waiting
                return _phase == Phase.Calibrate && _calStage == CalStage.AudioReady && row == "start" ? null : "calibration didn't wait on its page";
            case 9:
                Next(0.3, JoyButton.Start);
                return _calStage == CalStage.AudioRun ? null : "START didn't start the clicks";
            case 10:
                _smokeBeat = 0;
                Next(0.1, JoyButton.A);
                return _calStage == CalStage.AudioReady ? null : "Start didn't stop the run";
            case 11 or 13 when CalibrationRunning:
                var at = _calStage == CalStage.VideoRun ? CalJudgeAt(Now) : HeardClickAt(Now);
                if (at >= CalLead + _smokeBeat * CalPeriod + SmokeTapLate)
                {
                    _smokeBeat++;
                    SmokePressPad(JoyButton.DpadDown, 0);
                }

                return null;
            case 11 or 13:
                var found = _calResult;
                GD.Print($"[smoke] calibration tapped {SmokeTapLate * 1000:0} ms late: {(found is null ? "no result" : $"{found.OffsetMs} ms from {found.Used} taps")}");
                _menuSel[Phase.Calibrate] = "use";
                Next(0.5, JoyButton.A);
                return found is not { OffsetMs: > -20 and < 150 } ? "calibration didn't measure the taps" : null;
            case 12:
                _smokeBeat = 0;
                Next(0.1, JoyButton.A);
                return _calStage == CalStage.VideoReady ? null : "the picture step didn't wait on its page";
            case 14:
                Next(0.3, JoyButton.A);
                return _phase == Phase.Tutorial && _tutorial?.Stage == TutorialStage.Offer && row == "start" ? null : "finishing didn't offer LEARN TO PLAY";
            case 15:
                Next(0, JoyButton.A); // too soon after the page opened, like a fret still held: it must not start
                return _tutorial?.Stage == TutorialStage.Ready ? null : "SHOW ME didn't open the first lesson";
            case 16 when Now - _tutorial!.PageAt < TutorialGuardSec + 0.2:
                return _phase == Phase.Tutorial && !_tutorial.Waiting ? null : "a lesson started without START";
            case 16:
                Next(1, JoyButton.A);
                return null;
            case 17 when _phase is Phase.Intro or Phase.Playing || _tutorial is { Waiting: true }:
                return Now - _smokePressAt > 60 ? "the first lesson never ended" : null; // the bot plays it
            case 17:
                GD.Print($"[smoke] first lesson: {_tutorial?.LastPct}%, now on {_tutorial?.Index}");
                Next(TutorialGuardSec + 0.3);
                return _phase == Phase.Tutorial && _tutorial is { LastPct: >= 90, Index: 1, Stage: TutorialStage.Ready } ? null : "playing the first lesson didn't open the second";
            case 18:
                Next(0.4, JoyButton.B);
                return null;
            case 19:
                Next(0.5, JoyButton.DpadDown, JoyButton.A); // from STAY to LEAVE
                return Asking != null ? null : "Red on a lesson's page didn't ask before leaving";
            default:
                var ok = _phase == Phase.Menu && _tutorial == null && !PlayingLocal && _settings is { SetupDone: true, Calibrated: true };
                _settings.AudioOffsetMs = _settings.VideoOffsetMs = 0; // the bot plays the song without them
                _settings.Save();
                _smokeSetUp = true;
                _smokePress = 0;
                return ok ? null : "finishing didn't go to the main menu";
        }
    }

    /// <summary>One press on the patch notes over the main menu, after checking what the one before did.</summary>
    private string? SmokeNotesPopover()
    {
        var row = _menuSel.GetValueOrDefault(Phase.Menu) ?? "";
        var open = _notes != null && _phase == Phase.Menu;
        if (_smokePress == 0)
        {
            _smokeRow = row;
        }

        (bool Ok, string Wrong, Action? Next) step = _smokePress switch
        {
            0 => (_notes == null, "it was open already", () => SmokePressKey(Key.F2)),
            1 => (open && _hud.NotesAt == 0, "F2 didn't open it at the top", () => SmokePressKey(Key.Down)),
            2 => (open && _hud.NotesAt > 0 && row == _smokeRow, "down didn't read on, or moved the menu behind it", () => SmokePressPad(JoyButton.DpadUp, 0)),
            3 => (open && _hud.NotesAt == 0, "d-pad up didn't read back", () => SmokePressKey(Key.End)),
            4 => (open && _hud.NotesAt > 1000, "End didn't reach the builds before", () => SmokePressPad(JoyButton.B, 0)),
            5 => (_notes == null && _phase == Phase.Menu, "B didn't close it", () => SmokePressKey(Key.F2)),
            6 => (open && _hud.NotesAt == 0, "F2 didn't open it at the top again", () => SmokePressPad(JoyButton.A, 0)),
            _ => (_notes == null && _phase == Phase.Menu && row == _smokeRow, "A didn't press DONE, or pressed the menu behind it", null),
        };
        if (!step.Ok)
        {
            return step.Wrong;
        }

        _smokePressAt = Now + 0.15;
        if (step.Next == null)
        {
            EnterSetlist();
            (_smokePress, _smokeStep) = (0, 10);
            return null;
        }

        _smokePress++;
        step.Next();
        return null;
    }

    private string _smokeRow = "";

    /// <summary>One press on the setlist's SORT SONGS, by keyboard and by controller, after checking what the one before did.</summary>
    private string? SmokeSort()
    {
        var row = _entries.Count == 0 ? "" : _entries[SelectedIndex(_entries)].Id;
        var (sort, turned) = (_settings.SongSort, _settings.SongSortReversed);
        (bool Ok, string Wrong, Action? Next) step = _smokePress switch
        {
            0 => (SongsShown && sort == SongSort.Artist && !turned, "a new player's setlist isn't by artist", () => SmokePressKey(Key.Tab)),
            1 => (_sortOpen && row == SortId(SongSort.Artist), "Tab didn't open it on the current sort", () => SmokePressKey(Key.Down)),
            2 => (row == SortId(SongSort.Title) && sort == SongSort.Artist, "down didn't move to the next sort", () => SmokePressKey(Key.Right)),
            3 => (sort == SongSort.Title && _sortOpen, "right didn't sort by the row", () => SmokePressKey(Key.Right)),
            4 => (sort == SongSort.Title && turned, "right again didn't turn it round", () => SmokePressKey(Key.X)),
            5 => (_sortOpen && _query.Length == 0, "typing went to the search behind it", () => SmokePressKey(Key.Enter)),
            6 => (SongsShown && sort == SongSort.Title && turned, "Enter didn't keep the sort and close", () => SmokePressPad(JoyButton.Start, 0)),
            7 => (_sortOpen, "Start didn't open it", () => SmokePressPad(JoyButton.DpadUp, 0)),
            8 => (row == SortId(SongSort.Artist), "d-pad up didn't move", () => SmokePressPad(JoyButton.A, 0)),
            9 => (SongsShown && sort == SongSort.Artist && !turned, "A didn't pick the row", () => SmokePressPad(JoyButton.Start, 0)),
            10 => (_sortOpen, "Start didn't open it again", () => SmokePressPad(JoyButton.B, 0)),
            _ => (SongsShown && sort == SongSort.Artist, "B didn't close it and stay on the setlist", null),
        };
        if (!step.Ok)
        {
            return step.Wrong;
        }

        _smokePressAt = Now + 0.15;
        if (step.Next == null)
        {
            _smokePress = 0;
            EnterRoomScreen(online: false); // PLAY: the band lobby
            _smokeStep = 1;
            return null;
        }

        _smokePress++;
        step.Next();
        return null;
    }

    private static void SmokePressKey(Key key)
    {
        foreach (var down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = down && key == Key.X ? 'x' : 0, Pressed = down });
        }
    }

    /// <summary>One press on the pause menu, after checking what the one before did. Says what's wrong, or null.</summary>
    private string? SmokePauseMenu()
    {
        var row = _entries.Count == 0 ? "" : _entries[SelectedIndex(_entries)].Id;
        var picked = PickedDifficulty(P1);
        var toOther = _smokeDifficulty == Difficulty.Hard ? JoyButton.DpadRight : JoyButton.DpadLeft;
        var toSame = toOther == JoyButton.DpadLeft ? JoyButton.DpadRight : JoyButton.DpadLeft;
        (bool Ok, string Wrong, JoyButton Next) step = _smokePress switch
        {
            0 => (_phase == Phase.Paused && row == "resume", "didn't open on RESUME", JoyButton.DpadDown),
            1 => (row == "difficulty", "d-pad down didn't reach DIFFICULTY", toOther),
            2 => (picked != _smokeDifficulty, "d-pad left/right didn't change DIFFICULTY", toSame),
            3 => (picked == _smokeDifficulty, "d-pad left/right didn't change DIFFICULTY back", JoyButton.A),
            4 => (_phase == Phase.Paused && PickingDifficulty != null && row == DifficultyId(_smokeDifficulty), "A didn't open the dialog on the current difficulty", JoyButton.B),
            5 => (_phase == Phase.Paused && PickingDifficulty == null && row == "difficulty", "B didn't go back to the pause menu", JoyButton.A),
            6 => (PickingDifficulty != null, "A didn't open the dialog again", JoyButton.DpadUp),
            7 => (row != DifficultyId(_smokeDifficulty), "d-pad up didn't move in the dialog", JoyButton.A),
            8 => (_phase == Phase.Paused && PickingDifficulty == null && picked != _smokeDifficulty, "picking didn't go back to the pause menu with the new difficulty", JoyButton.Start),
            _ => (_phase is Phase.Intro or Phase.Playing, "Start didn't resume", JoyButton.Invalid),
        };
        if (!step.Ok)
        {
            return step.Wrong;
        }

        if (step.Next == JoyButton.Invalid)
        {
            _smokeSitsOut = true;
            _smokePlayingAt = -1;
            _smokeStep = 5;
            return null;
        }

        _smokePress++;
        SmokePressPad(step.Next, 0);
        return null;
    }

    /// <summary>Down and up again, as real input events, from each of these devices at once.</summary>
    private static void SmokePressPad(JoyButton button, params int[] devices)
    {
        foreach (var down in new[] { true, false })
        {
            foreach (var device in devices)
            {
                Input.ParseInputEvent(new InputEventJoypadButton { Device = device, ButtonIndex = button, Pressed = down });
            }
        }
    }

    private void SmokeFinish(bool ok, string detail)
    {
        _smokeDone = true;
        GD.Print(ok ? $"[smoke] PASS {detail}" : $"[smoke] FAIL {detail}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
