using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using Riffover.Game;

namespace Riffover;

/// <summary>
/// <c>--smoke-play=SECONDS</c>: CI plays every exported build before publishing it (.github/workflows/dev-build.yml).
/// Unlike the dev flags, this works in exported builds; it changes nothing unless asked for. The game writes a short
/// song of its own (a generated chart and silence, so no licensed audio is needed), opens the band lobby, seats a
/// second player, picks guitar for both, and plays: the bot (<see cref="TickBot"/>) hits every note. After SECONDS of
/// song it checks every player scored with high accuracy, prints <c>[smoke] PASS</c> or <c>[smoke] FAIL …</c>, and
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
            .Append(res).Append("\n  Offset = 0\n}\n[SyncTrack]\n{\n  0 = TS 4\n  0 = B 120000\n}\n[Events]\n{\n}\n[ExpertSingle]\n{\n");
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
        return sb.ToString();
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
                var device = InputDevices.FirstXboxOne + 40; // a stand-in nobody can press
                if (CanJoinHere(device))
                {
                    JoinSeat(device);
                }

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
                SmokeFinish(ok, $"{players.Count} players: {report}");
                break;
        }
    }

    private void SmokeFinish(bool ok, string detail)
    {
        _smokeDone = true;
        GD.Print(ok ? $"[smoke] PASS {detail}" : $"[smoke] FAIL {detail}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
