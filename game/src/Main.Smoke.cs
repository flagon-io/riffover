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
/// song of its own (a generated chart and silence, so no licensed audio is needed), opens the band lobby, seats a
/// second player (on a guitar that shows up as two devices, which must still be one player), picks guitar for both, and plays: the bot (<see cref="TickBot"/>) hits every note. After SECONDS of
/// song it checks every player scored with high accuracy. Then it works the pause menu with a gamepad's buttons, sent as
/// real input events (DIFFICULTY with ◀ ▶, its dialog, back out, pick, Start to resume at the new difficulty), and the
/// bot stops playing: with NO FAIL off, its default, the crowd must give up and the song fail. It prints <c>[smoke] PASS</c> or <c>[smoke] FAIL …</c>, and
/// quits with 0 or 1. Run it with a throwaway user folder: it adds its song folder to the settings.
/// </summary>
public partial class Main
{
    private static readonly double SmokeSeconds =
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--smoke-play=", StringComparison.Ordinal)) is { } arg
        && double.TryParse(arg["--smoke-play=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? Math.Clamp(s, 5, 120) : 0;

    private static bool SmokeOn => SmokeSeconds > 0;

    private const string SmokeTitle = "Riffover smoke test";
    private const double SmokeLength = 140; // seconds of song, past any smoke run
    private const double SmokeTimeout = 180; // seconds from launch before giving up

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
            .Append(res).Append("\n  Offset = 0\n}\n[SyncTrack]\n{\n  0 = TS 4\n  0 = B 120000\n}\n[Events]\n{\n}\n");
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
        if (!SmokeOn || _smokeDone)
        {
            return;
        }

        if (Now > SmokeTimeout)
        {
            SmokeFinish(false, $"timed out at step {_smokeStep} on {_phase} ({_library.Count} songs)");
            return;
        }

        var song = _library.FirstOrDefault(x => x.Title == SmokeTitle);
        switch (_smokeStep)
        {
            case 0 when _phase == Phase.Menu && song != null:
                EnterRoomScreen(online: false); // PLAY: the band lobby
                _smokeStep = 1;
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
