using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Stage;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Local two-player. Opt-in and out of the way: with one player every device drives player 1, as
/// always. On part select a second device can join (Green or Start on a guitar or pad, Enter on the
/// keyboard when player 1 is on a guitar); each player then picks a part, and plays it on their own
/// highway with their own judge, crowd meter, streak, Surge and score. The song, the audio, the stage
/// and the crowd are shared. Player 2 stays joined through restarts and PLAY AGAIN until they leave
/// (Red or Esc on their own device, on part select) or the game goes back to the main menu.
/// Player 2's scores are kept on this PC only; replays and leaderboards are player 1's.
/// Settings → TWO PLAYERS turns joining off. Devices and seats: <see cref="LocalPlayers"/>.
/// </summary>
public partial class Main
{
    private readonly LocalPlayers _local = new();
    private readonly LocalPlayers _solo = new() { Allowed = false }; // RECORD and the editor: everything is player 1
    private readonly Judge _judge2 = new();
    private readonly Health _health2 = new();
    private Seat _seat1 = null!, _seat2 = null!;
    private readonly PlayerSlot _p2Slot = new(1, new Part(Instrument.Guitar, Difficulty.Medium));
    private double _seat1OutAt = -1, _seat2OutAt = -1;
    private ResultsInfo? _results2;

    // Player 2 on stage.
    private readonly List<GemView> _gemViews2 = new();
    private readonly List<StageZone> _zones2 = new();
    private readonly List<StageZone> _zoneViews2 = new();
    private List<double> _barLines2 = new();
    private bool _inSolo2, _inEnding2;
    private string _judgeText2 = "", _judgeSub2 = "", _bannerText2 = "";
    private Color _judgeColor2 = Colors.White;
    private int _judgeSerial2, _bannerSerial2;

    // Player 2 on part select: 0 instrument, 1 difficulty, 2 ready.
    private int _p2Step, _p2Instrument, _p2Difficulty;

    // Whammy and tilt per player, from guitars Godot reads itself (right stick X and Y).
    private readonly float[] _padWhammyBy = new float[2], _padTiltBy = new float[2];
    private readonly bool[] _tiltUpBy = new bool[2];

    /// <summary>Two players on stage (RECORD and the chart editor are always one).</summary>
    private bool TwoPlaying => _local.TwoPlayers && _rec == null && _edit == null;

    private LocalPlayers Router => TwoPlaying ? _local : _solo;

    private int PlayerOfDevice(int device) => Router.PlayerFor(device);

    private Part P2Part => _p2Slot.Part;

    private void InitTwoPlayer()
    {
        _seat1 = new Seat(0, _judge, _health);
        _seat2 = new Seat(1, _judge2, _health2);
        _local.Allowed = _settings.TwoPlayers;

        _judge2.NoteHit += n =>
        {
            if (n.Open && P2Part.Instrument != Instrument.Drums)
            {
                _stage.Partner.HitOpen();
            }
            else
            {
                _stage.Partner.Hit(n.Lane);
            }
        };
        _judge2.Judged += OnJudged2;
        _judge2.SurgePhraseCompleted += () =>
        {
            _crowd.Cheer();
            _stage.CrowdBurst(0.4f);
            Banner2(_judge2.SurgeReady ? "SURGE READY!" : "SURGE +25%");
        };
        _judge2.SurgeChanged += on =>
        {
            if (on)
            {
                _crowd.Roar();
                _stage.CrowdBurst(1f);
                Banner2("SURGE!");
            }
        };
        _judge2.StreakMilestone += n =>
        {
            _crowd.Cheer(n >= 100 ? 1f : n >= 50 ? 0.6f : 0.35f);
            _stage.CrowdBurst(n >= 100 ? 1f : 0.6f);
            Banner2($"{n} NOTE STREAK!");
        };
        _judge2.SoloEnded += (hit, total, bonus) =>
        {
            if (hit * 2 >= total)
            {
                _crowd.Cheer(hit == total ? 1f : 0.5f);
                _stage.CrowdBurst(hit == total ? 1f : 0.5f);
            }

            Banner2(hit == total ? $"PERFECT SOLO! +{bonus:N0}" : $"SOLO {hit * 100 / Math.Max(1, total)}%  +{bonus:N0}");
        };
        _judge2.EndingSettled += (paid, points) =>
        {
            if (paid && points > 0)
            {
                _crowd.Roar();
                _stage.CrowdBurst(1f);
                Banner2($"BIG FINISH! +{points:N0}");
            }
        };
        _judge2.StreakBroken += lost =>
        {
            if (lost >= 15)
            {
                _crowd.Groan();
            }
        };
    }

    /// <summary>Each frame: back on the main menu, player 2 goes home.</summary>
    private void TickPlayers()
    {
        if (_phase == Phase.Menu && _local.TwoPlayers)
        {
            GD.Print("[players] back on the main menu: one player again");
            ResetSecondPlayer();
        }
    }

    private void ResetSecondPlayer()
    {
        _local.Reset();
        _players.Remove(_p2Slot);
        _judge2.Load(Array.Empty<Note>(), 0);
        _results2 = null;
    }

    // --- Joining (part select) -----------------------------------------------

    private bool CanJoinHere(int device) => _phase == Phase.Part && _rec == null && _edit == null && _partSong != null && _local.CanJoin(device);

    private static string DeviceName(int device) => device == InputDevices.Keyboard ? "keyboard" : "guitar";

    private void JoinSecondPlayer(int device)
    {
        if (!_local.Join(device))
        {
            return;
        }

        if (!_players.Contains(_p2Slot))
        {
            _players.Add(_p2Slot);
        }

        GD.Print($"[players] player 2 joined on device {device}; player 1 is on {_local.P1Device}");
        _crowd.MenuConfirm();
        _crowd.Cheer(0.4f);
        _p2Step = 0;
        _p2Instrument = Math.Max(0, _partChoices.FindIndex(i => i.Instrument == P2Part.Instrument));
        _p2Difficulty = P2RowOf(P2Part.Difficulty);
        Toast("Player 2 joined", device == InputDevices.Keyboard ? "Esc on the keyboard leaves." : "Red on that guitar leaves.");
    }

    private void LeaveSecondPlayer()
    {
        GD.Print("[players] player 2 left");
        _crowd.MenuBack();
        ResetSecondPlayer();
        if (_partStep == 2)
        {
            _partStep = 1; // player 1 was waiting for them: pick again or start
        }

        Toast("Player 2 left", "One player again: every controller plays as player 1.");
    }

    /// <summary>"PLAYER 2: PRESS GREEN TO JOIN" on part select, while one player and another device could join.</summary>
    private string JoinHint()
    {
        if (!_local.Allowed || _local.TwoPlayers || _rec != null || _edit != null)
        {
            return "";
        }

        var pads = Input.GetConnectedJoypads().Count + _guitars.Connected.Count;
        var p1Keys = _local.LastP1Device == InputDevices.Keyboard;
        if (p1Keys)
        {
            return pads > 0 ? "PLAYER 2: PRESS GREEN TO JOIN" : "";
        }

        return pads > 1 ? "PLAYER 2: PRESS GREEN OR ENTER TO JOIN" : "PLAYER 2: PRESS ENTER TO JOIN";
    }

    /// <summary>Menu keys: joining, player 2's keyboard on part select, and whose keyboard it is.</summary>
    private bool HandlePlayersKey(InputEventKey key)
    {
        if (_phase != Phase.Part)
        {
            _local.Used(InputDevices.Keyboard);
            return false;
        }

        if (!key.Echo && key.PhysicalKeycode is Key.Enter or Key.KpEnter && !key.AltPressed && CanJoinHere(InputDevices.Keyboard))
        {
            JoinSecondPlayer(InputDevices.Keyboard);
            return true;
        }

        if (_local.TwoPlayers && _local.PlayerFor(InputDevices.Keyboard) == 1)
        {
            switch (key.PhysicalKeycode)
            {
                case Key.Up or Key.Left:
                    P2Nav(-1);
                    return true;
                case Key.Down or Key.Right:
                    P2Nav(1);
                    return true;
                case Key.Enter or Key.KpEnter or Key.Space when !key.Echo:
                    P2Confirm();
                    return true;
                case Key.Escape or Key.Backspace when !key.Echo:
                    P2Back();
                    return true;
                default:
                    return key.PhysicalKeycode is not (Key.F11 or Key.F3 or Key.Bracketleft or Key.Bracketright);
            }
        }

        if (_local.TwoPlayers && _local.PlayerFor(InputDevices.Keyboard) < 0)
        {
            return true; // not anyone's
        }

        _local.Used(InputDevices.Keyboard);
        return false;
    }

    /// <summary>Raw joypad buttons in menus: Start joins on part select, and player 2's d-pad steps their choice.</summary>
    private bool HandlePlayersPadEvent(InputEvent e)
    {
        if (_phase != Phase.Part || e is not InputEventJoypadButton { Pressed: true } b)
        {
            return false;
        }

        if (b.ButtonIndex == JoyButton.Start && CanJoinHere(b.Device))
        {
            JoinSecondPlayer(b.Device);
            return true;
        }

        if (_local.TwoPlayers && _local.PlayerFor(b.Device) == 1)
        {
            if (b.ButtonIndex is JoyButton.DpadLeft or JoyButton.DpadRight && !FretOrStrumButton(b.ButtonIndex))
            {
                P2Nav(b.ButtonIndex == JoyButton.DpadLeft ? -1 : 1);
                return true;
            }

            return b.ButtonIndex is JoyButton.Start or JoyButton.Back;
        }

        return false;
    }

    private bool FretOrStrumButton(JoyButton button) =>
        _settings.Guitar.Frets.Concat(_settings.Guitar.Strum).Any(x => x.Kind == BindingKind.Button && x.Index == (int)button);

    /// <summary>A guitar's input in menus: joining, player 2's guitar on part select, and whose guitar it is. True when used here.</summary>
    private bool HandlePlayersPad(PlayInput input)
    {
        if (_phase != Phase.Part)
        {
            _local.Used(input.Device);
            return false;
        }

        if (input is { Kind: PlayInputKind.FretDown, Lane: 0 } && CanJoinHere(input.Device))
        {
            JoinSecondPlayer(input.Device);
            return true;
        }

        var player = _local.PlayerFor(input.Device);
        if (player == 1)
        {
            switch (input.Kind)
            {
                case PlayInputKind.Strum:
                    P2Nav(input.Lane < 0 ? -1 : 1);
                    break;
                case PlayInputKind.FretDown when input.Lane == 0:
                    P2Confirm();
                    break;
                case PlayInputKind.FretDown when input.Lane == 1:
                    P2Back();
                    break;
                case PlayInputKind.FretDown when input.Lane is 2 or 3:
                    P2Nav(input.Lane == 2 ? -1 : 1);
                    break;
            }

            return true;
        }

        if (player < 0)
        {
            return true;
        }

        _local.Used(input.Device);
        return false;
    }

    /// <summary>The strum bar held in menus repeats: on part select, for whichever player holds it.</summary>
    private void StrumRepeatNav(int dir)
    {
        if (_phase == Phase.Part && _local.TwoPlayers)
        {
            switch (_local.PlayerFor(_controls.StrumDevice))
            {
                case 1:
                    P2Nav(dir);
                    return;
                case < 0:
                    return;
            }
        }

        Nav(dir);
    }

    // --- Player 2's part ----------------------------------------------------

    private List<Difficulty> P2Difficulties()
    {
        var instrument = _partChoices[Math.Clamp(_p2Instrument, 0, _partChoices.Count - 1)].Instrument;
        var have = _partSong?.Difficulties(instrument) ?? new List<Difficulty>();
        return have.Count > 0 ? have : new List<Difficulty> { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert };
    }

    private int P2RowOf(Difficulty wanted)
    {
        var have = P2Difficulties();
        var best = 0;
        for (var i = 0; i < have.Count; i++)
        {
            if (Math.Abs((int)have[i] - (int)wanted) < Math.Abs((int)have[best] - (int)wanted))
            {
                best = i;
            }
        }

        return best;
    }

    /// <summary>Part select opened (with player 2 already in): they pick again, from their last part.</summary>
    private void EnterPartSelectTwo()
    {
        _p2Step = 0;
        _p2Instrument = Math.Max(0, _partChoices.FindIndex(i => i.Instrument == P2Part.Instrument));
        _p2Difficulty = P2RowOf(P2Part.Difficulty);
    }

    private void P2Nav(int delta)
    {
        if (_p2Step == 0)
        {
            var next = Math.Clamp(_p2Instrument + Math.Sign(delta), 0, _partChoices.Count - 1);
            if (next != _p2Instrument)
            {
                _p2Instrument = next;
                _crowd.MenuMove();
            }
        }
        else if (_p2Step == 1)
        {
            var next = Math.Clamp(_p2Difficulty + Math.Sign(delta), 0, P2Difficulties().Count - 1);
            if (next != _p2Difficulty)
            {
                _p2Difficulty = next;
                _crowd.MenuMove();
            }
        }
    }

    private void P2Confirm()
    {
        if (_partSong == null)
        {
            return;
        }

        var info = _partChoices[Math.Clamp(_p2Instrument, 0, _partChoices.Count - 1)];
        switch (_p2Step)
        {
            case 0:
                var state = Instruments.StateOf(_partSong, info.Instrument);
                if (state != PartState.Ready)
                {
                    _crowd.MenuBack();
                    var (title, why) = Instruments.Explain(state, info);
                    Toast($"Player 2: {info.Name.ToLowerInvariant()} {title.ToLowerInvariant()}", why);
                    return;
                }

                _crowd.MenuConfirm();
                _p2Step = 1;
                _p2Difficulty = P2RowOf(info.Instrument == P2Part.Instrument ? P2Part.Difficulty : Difficulty.Medium);
                break;
            case 1:
                _crowd.MenuConfirm();
                var difficulties = P2Difficulties();
                _p2Slot.Part = new Part(info.Instrument, difficulties[Math.Clamp(_p2Difficulty, 0, difficulties.Count - 1)]);
                _p2Step = 2;
                TryStartBoth();
                break;
        }
    }

    private void P2Back()
    {
        switch (_p2Step)
        {
            case 2:
                _crowd.MenuBack();
                _p2Step = 1;
                break;
            case 1:
                _crowd.MenuBack();
                _p2Step = 0;
                break;
            default:
                LeaveSecondPlayer();
                break;
        }
    }

    /// <summary>Both players have picked: on with the song.</summary>
    private void TryStartBoth()
    {
        if (_partStep != 2 || _p2Step != 2 || _partSong == null)
        {
            return;
        }

        GD.Print($"[players] both ready: player 1 {MyPart}, player 2 {P2Part}");
        var song = _partSong;
        _partSong = null;
        StartSong(song);
    }

    private void BuildPartTwo(HudModel m)
    {
        m.JoinHint = JoinHint();
        m.P2Joined = _local.TwoPlayers && _rec == null && _edit == null;
        m.P1Ready = _partStep == 2;
        if (!m.P2Joined)
        {
            return;
        }

        var song = _partSong;
        m.P2Step = _p2Step;
        m.P2Index = _p2Instrument;
        m.P2Difficulty = _p2Difficulty;
        m.P2Device = _local.P2Device == InputDevices.Keyboard ? "KEYBOARD" : "GUITAR";
        var instrument = _partChoices[Math.Clamp(_p2Instrument, 0, _partChoices.Count - 1)].Instrument;
        var counts = song?.NotesFor(instrument) ?? new int[Chart.DifficultyCount];
        m.P2Rows = P2Difficulties().Select(d => new PartRow(Chart.DisplayName(d).ToUpperInvariant(), (int)d < counts.Length ? counts[(int)d] : 0, "", (int)d)).ToList();
    }

    // --- On stage -----------------------------------------------------------

    /// <summary>Called from LoadJudge: player 2's part into their judge, highway zones and crowd meter.</summary>
    private void LoadSecondPlayer(Chart chart, double playableFrom)
    {
        _seat1.Part = MyPart;
        _seat1.Out = _seat2.Out = false;
        _seat1OutAt = _seat2OutAt = -1;
        _padWhammyBy[1] = _padTiltBy[1] = 0;
        _judge2.Load(Array.Empty<Note>(), 0);
        _zones2.Clear();
        _inSolo2 = _inEnding2 = false;
        if (!TwoPlaying)
        {
            return;
        }

        var have = chart.Difficulties(P2Part.Instrument);
        if (have.Count > 0 && !have.Contains(P2Part.Difficulty))
        {
            var nearest = have.OrderBy(d => Math.Abs((int)d - (int)P2Part.Difficulty)).ThenBy(d => d).First();
            _p2Slot.Part = P2Part with { Difficulty = nearest };
        }

        _seat2.Part = P2Part;
        var (instrument, difficulty) = (P2Part.Instrument, P2Part.Difficulty);
        var drums = instrument == Instrument.Drums;
        _judge2.SetLeniency(_settings.Leniency, difficulty, drums);
        _judge2.Load(chart.NotesFor(instrument, difficulty), playableFrom, chart.BeatLengthAt, hopos: !drums,
            chart.HopoThreshold, chart.SurgeFor(instrument, difficulty) ?? SurgePlanner.Plan(chart, instrument));
        _judge2.UseLanes(chart.LanesFor(instrument, difficulty), trillsAsTaps: !drums);
        _judge2.UseSolos(chart.SolosFor(instrument, difficulty));
        if (drums)
        {
            _judge2.UseFills(chart.FillsFor(instrument, difficulty));
        }

        var ending = chart.BigRockEndingsFor(instrument)?.FirstOrDefault();
        _judge2.UseBigRockEnding(ending);
        _barLines2 = chart.BarLines();
        _health2.Reset(difficulty);

        foreach (var lane in chart.LanesFor(instrument, difficulty) ?? new List<LaneMarker>())
        {
            var lanes = _judge2.Notes.Where(n => lane.Contains(n.T) && !(drums && n.Lane == StageScene.DrumKickLane) && !(n.Open && !drums))
                .Select(n => n.Lane).Distinct();
            _zones2.AddRange(lanes.Select(l => new StageZone(lane.T, lane.Len, ZoneKind.Lane, l)));
        }

        _zones2.AddRange((chart.SolosFor(instrument, difficulty) ?? new List<Phrase>()).Select(p => new StageZone(p.T, p.Len, ZoneKind.Solo)));
        if (drums)
        {
            _zones2.AddRange((chart.FillsFor(instrument, difficulty) ?? new List<Phrase>()).Select(p => new StageZone(p.T, p.Len, ZoneKind.Fill)));
        }

        if (ending != null)
        {
            _zones2.Add(new StageZone(ending.T, ending.Len, ZoneKind.Ending));
        }

        GD.Print($"[players] player 2 plays {P2Part}: {_judge2.Notes.Count} notes");
    }

    /// <summary>The frets a player holds right now, across their devices.</summary>
    private bool[] HeldNow(int player) => _controls.HeldSnapshot(d => Router.PlayerFor(d) == player);

    /// <summary>Player 2's judge, each frame while the song plays.</summary>
    private void TickSecondPlayer(double songTime, double delta, bool playing)
    {
        if (TwoPlaying && playing && !_seat2.Out)
        {
            _judge2.Update(songTime, delta, HeldNow(1));
        }
    }

    /// <summary>The keyboard's keys are kick and pads when the player it belongs to is on drums.</summary>
    private bool KeyboardOnDrums => PlayerOfDevice(InputDevices.Keyboard) == 1 ? P2Part.Instrument == Instrument.Drums : OnDrums;

    /// <summary>A player's crowd meter emptied with fail on: alone, the song fails; with two, they drop out until both have.</summary>
    private void SeatEmptied(int index)
    {
        if (!TwoPlaying)
        {
            _failPending = true;
            return;
        }

        var seat = index == 0 ? _seat1 : _seat2;
        if (seat.Out)
        {
            return;
        }

        seat.Out = true;
        var at = SongTimeAt(Now);
        GD.Print($"[players] player {index + 1} failed at {at:0.0}s");
        _crowd.Groan();
        if (index == 0)
        {
            _seat1OutAt = at;
            FinishReplay("failed", at); // player 1's run ends here; player 2 plays on
            Banner("PLAYER 1 FAILED");
        }
        else
        {
            _seat2OutAt = at;
            Banner2("PLAYER 2 FAILED");
        }

        _failPending = _seat1.Out && _seat2.Out;
    }

    private void OnJudged2(Judgement j)
    {
        if (!TwoPlaying)
        {
            return;
        }

        var ms = (int)Math.Round(j.OffsetSec * 1000);
        DuckOnJudgement(j.Kind, P2Part);
        if (_phase == Phase.Playing)
        {
            switch (j.Kind)
            {
                case JudgementKind.Perfect or JudgementKind.Good:
                    _health2.Hit(_judge2.SurgeActive);
                    break;
                case JudgementKind.Miss:
                    _health2.Miss();
                    break;
                case JudgementKind.Overstrum:
                    _health2.Overstrum();
                    break;
            }

            if (_health2.Empty && !NoFail)
            {
                SeatEmptied(1);
            }
        }

        switch (j.Kind)
        {
            case JudgementKind.Perfect:
                ShowJudgement2("PERFECT", j.Hopo ? "HAMMER-ON" : "", Brand.AmberHot);
                break;
            case JudgementKind.Good:
                ShowJudgement2("GOOD", $"{Math.Abs(ms)} MS {(ms > 0 ? "LATE" : "EARLY")}", Colors.White);
                break;
            case JudgementKind.Miss or JudgementKind.Overstrum:
                ShowJudgement2(j.Kind == JudgementKind.Miss ? "MISS" : "OVERSTRUM", "", new Color("ff4d5e"));
                if (_settings.MissSounds)
                {
                    _crowd.Miss();
                }

                break;
        }

        if (j.Kind is JudgementKind.Perfect or JudgementKind.Good && _judge2.Streak is 10 or 20 or 30)
        {
            Banner2($"{_judge2.Multiplier}× MULTIPLIER");
        }
    }

    private void ShowJudgement2(string text, string sub, Color color)
    {
        _judgeText2 = text;
        _judgeSub2 = sub;
        _judgeColor2 = color;
        _judgeSerial2++;
    }

    private void Banner2(string text)
    {
        _bannerText2 = text;
        _bannerSerial2++;
    }

    /// <summary>Surge for a player: Select on their guitar, Shift on the keyboard, or tilting up.</summary>
    private void TryActivateSurgeFor(int player)
    {
        if (player == 1)
        {
            if (_phase == Phase.Playing && TwoPlaying && !_seat2.Out && _judge2.ActivateSurge())
            {
                GD.Print($"[surge] player 2 on at {SongTimeAt(Now):0.00}s");
            }

            return;
        }

        if (player == 0)
        {
            TryActivateSurge();
        }
    }

    /// <summary>The Xbox One guitar's whammy and tilt (read without a device) go to the player on such a guitar.</summary>
    private int ExtrasPlayer => TwoPlaying && _local.P2Device >= InputDevices.FirstXboxOne && _local.P1Device < InputDevices.FirstXboxOne ? 1 : 0;

    /// <summary>Stage and HUD for player 2's highway, each frame of a song.</summary>
    private void DriveSecondHighway(double t, bool live)
    {
        _stage.TwoUp = live && TwoPlaying;
        if (!_stage.TwoUp)
        {
            return;
        }

        var partner = _stage.Partner;
        var drums = P2Part.Instrument == Instrument.Drums;
        partner.Drums = drums;
        _gemViews2.Clear();
        foreach (var n in _judge2.Notes)
        {
            if (n.Skipped || n.End < t - 1.0 || n.T > t + 4.0 || (n.Hit && !n.SustainActive))
            {
                continue;
            }

            var sustaining = n.Hit && n.SustainActive;
            _gemViews2.Add(new GemView(n.T, n.Lane, n.Note.Len, n.Missed || _seat2.Out, sustaining, n.Hopo,
                Surge: n.SurgePhrase >= 0 && !n.SurgeLost, Wobble: sustaining && _judge2.Whammy, Open: n.Open && !drums, Tap: n.Tap,
                Cymbal: drums && n.Note.Cymbal, Accent: drums && n.Note.Accent, Ghost: drums && n.Note.Ghost,
                Activation: n.Activation && _judge2.SurgeReady && !n.Resolved));
        }

        _zoneViews2.Clear();
        foreach (var z in _zones2)
        {
            if (z.T + z.Len >= t - 1.0 && z.T <= t + 4.0 && (z.Kind != ZoneKind.Fill || _judge2.SurgeReady))
            {
                _zoneViews2.Add(z);
            }
        }

        partner.SetZones(_zoneViews2);
        var inSolo = _judge2.ActiveSolo != null;
        if (inSolo && !_inSolo2 && _phase == Phase.Playing)
        {
            Banner2("SOLO!");
        }

        _inSolo2 = inSolo;
        var inEnding = _judge2.InEnding(t);
        if (inEnding && !_inEnding2 && _phase == Phase.Playing)
        {
            Banner2("BIG ROCK ENDING!");
        }

        _inEnding2 = inEnding;
        var beatLen = _chart?.BeatLengthAt(t) ?? 0.5;
        var origin = _chart is { Beats.Count: > 0 } ? _chart.Beats[0] : 0;
        partner.SetSong(t, beatLen, origin, _gemViews2, HeldNow(1), _judge2.SurgeMeter, _judge2.SurgeActive, _barLines2);
        partner.SetCrowd(_health2.Value, NoFail);
    }

    /// <summary>How well the band's doing for the crowd and the band on stage: both players with two.</summary>
    private float CrowdPerfOf(Judge judge, Health health) => Math.Clamp(0.55f * (float)health.Value + 0.25f * Math.Min(1f, judge.Streak / 50f)
        + 0.1f * (judge.BaseMultiplier - 1) / 3f + (judge.SurgeActive ? 0.15f : 0f), 0f, 1f);

    private void BuildPlayTwo(HudModel m)
    {
        m.TwoPlayers = TwoPlaying && _phase is Phase.Intro or Phase.Playing or Phase.Paused;
        m.P1Label = $"PLAYER 1  ·  {PartLabel(MyPart)}";
        m.P2Label = $"PLAYER 2  ·  {PartLabel(P2Part)}";
        var p = m.P2;
        p.Score = _judge2.Score;
        p.Streak = _judge2.Streak;
        p.Multiplier = _judge2.Multiplier;
        p.SurgeActive = _judge2.SurgeActive;
        p.AccuracyPct = (int)Math.Round(_judge2.Accuracy * 100);
        p.Out = _seat2.Out;
        m.P1Out = TwoPlaying && _seat1.Out;
        p.JudgeText = _judgeText2;
        p.JudgeSub = _judgeSub2;
        p.JudgeColor = _judgeColor2;
        p.JudgeSerial = _judgeSerial2;
        p.BannerText = _bannerText2;
        p.BannerSerial = _bannerSerial2;
        p.HighwayKnown = m.TwoPlayers && _stage.Partner.HighwayOnScreen(out p.StrikeLeft, out p.StrikeRight, out p.HighwayFar);
        p.RailsKnown = m.TwoPlayers && _stage.Partner.RailCapsOnScreen(out p.RailCapLeft, out p.RailCapRight);
        m.Results2 = _phase == Phase.Results ? _results2 : null;
    }

    private static string PartLabel(Part part) => $"{Instruments.Info(part.Instrument).Name} {Chart.DisplayName(part.Difficulty)}".ToUpperInvariant();

    /// <summary>Player 2's results: their score is saved on this PC (never uploaded: replays are player 1's).</summary>
    private void ShowSecondResults(bool abandoned)
    {
        _results2 = null;
        if (!TwoPlaying)
        {
            return;
        }

        var out2 = _seat2.Out;
        var pct = (int)Math.Round(_judge2.Accuracy * 100);
        var previousBest = _scores.Get(_songKey, P2Part.Instrument, P2Part.Difficulty);
        var record = !abandoned && !out2 && _judge2.Playable > 0
            ? _scores.Record(_songKey, P2Part, _judge2.Score, pct, _judge2.MaxStreak, _playingVersion)
            : default;
        var stars = _judge2.Hits == 0 || out2 || abandoned ? 0 : pct >= 95 ? 5 : pct >= 85 ? 4 : pct >= 70 ? 3 : pct >= 50 ? 2 : 1;
        var bestLine = out2 ? $"Failed at {FormatTime(_seat2OutAt)}"
            : record.SongBest ? previousBest == null ? "First score on this part!" : $"New best! (was {previousBest.Score:N0})"
            : previousBest != null ? $"Best: {previousBest.Score:N0} · {previousBest.AccuracyPct}%" : "";
        var banner = out2 ? "Failed" : pct >= 95 ? "Legendary!" : pct >= 85 ? "Encore!" : pct >= 70 ? "Nice set" : pct >= 40 ? "Keep rocking" : "Keep practicing";
        _results2 = new ResultsInfo(_songSnap.Title, _songSnap.Artist, banner, stars, _judge2.Score, pct, _judge2.Hits, _judge2.Playable,
            _judge2.MaxStreak, _judge2.Perfects, bestLine, record.SongBest || record.VersionBest, abandoned || out2, "");
        GD.Print($"[flow] results player 2 ({P2Part}): {_judge2.Score} pts, {pct}%, {_judge2.Hits}/{_judge2.Playable}{(out2 ? ", failed" : "")}");
    }
}
