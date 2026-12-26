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
/// The band on stage: up to four seats (<see cref="Lobby"/>), every one played the same way. The
/// single-player game is a lobby with one seat, where every device drives player 1. On part select
/// another device joins (Green or Start on a guitar or pad, Enter on the keyboard when player 1 isn't
/// on it); each seat picks a part and plays it on its own highway with its own judge, crowd meter,
/// streak, Surge, stem ducking and score. The song, the audio, the stage and the crowd are shared.
/// Guests stay through restarts, PLAY AGAIN, CHANGE PART and BACK TO SONGS until they leave (Red or Esc
/// on their own device, on part select) or the game goes back to the main menu. Only the account
/// seat (player 1, signed in) records a replay and uploads; everyone else's scores stay on this PC.
/// Settings → LOCAL PLAYERS turns joining off.
/// <para>
/// A seat played on another PC (<see cref="SeatOwnerKind.Remote"/>) is never fed input here: its judge
/// only holds its notes for drawing, and its numbers and note marks come from <see cref="_feed"/>.
/// Nothing in the game fills a remote seat yet; a network layer will (<see cref="ISeatFeed"/>).
/// </para>
/// </summary>
public partial class Main
{
    /// <summary>One seat's judge and everything the stage and HUD show for it.</summary>
    private sealed class SeatPlay
    {
        public SeatPlay(LobbySeat lobby) => Seat = new Seat(lobby);

        public Seat Seat { get; }

        public int Index => Seat.Index;

        public Judge Judge => Seat.Judge;

        public Game.Vocals.VocalJudge Vocal => Seat.Vocal;

        /// <summary>The vocal line this seat sings: 0 the lead, 1-3 a harmony (Chart.VocalLines). Kept between songs.</summary>
        public int VocalLine;

        /// <summary>Nothing to play: both judges emptied, so no score from the last song shows.</summary>
        public void Clear()
        {
            Judge.Load(System.Array.Empty<Note>(), 0);
            Vocal.Load(new VocalPart(), Vocal.Difficulty);
        }

        public Health Health => Seat.Health;

        public Part Part
        {
            get => Seat.Part;
            set => Seat.Part = value;
        }

        public LobbySeat Lobby => Seat.Lobby;

        public bool Remote => Lobby.Owner.IsRemote;

        public string Label => $"PLAYER {Index + 1}";

        /// <summary>When each fret or pad was last pressed, and the last strum with its direction, for SHOW MY INPUTS.</summary>
        public readonly double[] PressAt = { -9, -9, -9, -9, -9 };
        public double StrumAt = -9;
        public int StrumDir = 1;

        /// <summary>Their highway on the stage (player 1's is the stage's own).</summary>
        public StageScene Highway = null!;

        /// <summary>Another PC's note marks as this PC last drew them, so a hit that just arrived flares once.</summary>
        public NoteMark[] RemoteSeen = System.Array.Empty<NoteMark>();

        public readonly List<GemView> Gems = new();
        public readonly List<StageZone> Zones = new(); // the part's marked stretches
        public readonly List<StageZone> ZoneViews = new();
        public bool InSolo, InEnding, Freestyling;

        public string JudgeText = "", JudgeSub = "", BannerText = "";
        public Color JudgeColor = Colors.White;
        public int JudgeSerial, BannerSerial;

        /// <summary>The last streak milestone (50, 100, ...) and a count of them, for the STREAK box's pop.</summary>
        public int StreakMilestone, StreakSerial;
        public ResultsInfo? Results;

        // Part select: 0 instrument, 1 difficulty, 2 ready; the focused instrument (in _partChoices) and difficulty row.
        public int Step, Instrument, Difficulty;

        /// <summary>Whether this guest has picked a part since joining (until then part select starts on what their device suits).</summary>
        public bool Picked;

        // Whammy and tilt from guitars Godot reads itself (right stick X and Y).
        public float PadWhammy, PadTilt;
        public bool TiltUp;

        /// <summary>A difficulty picked in the pause menu, applied on resume.</summary>
        public Difficulty? PendingDifficulty;

        /// <summary>Where they joined the song under way (Main.DropIn.cs), or negative when they started it.</summary>
        public double JoinedAt = -1;
    }

    private Lobby _lobby = null!;
    private readonly Lobby _solo = new() { JoiningAllowed = false }; // RECORD and the editor: everything is player 1
    private readonly SeatPlay[] _plays = new SeatPlay[Lobby.MaxSeats];
    private readonly RunRules _run = new();

    /// <summary>Remote seats' state. Offline nothing publishes to it, and the game only reads it for remote seats.</summary>
    private ISeatFeed _feed = new InMemorySeatFeed();
    private long _feedSeq;

    /// <summary>The device that sent the last menu input: whose DIFFICULTY a pause-menu ◀ ▶ changes.</summary>
    private int _menuDevice = InputDevices.Keyboard;

    /// <summary>Player 1: the editor, RECORD and calibration are always theirs.</summary>
    private SeatPlay P1 => _plays[0];

    /// <summary>The seat signed in on this PC: its run records a replay and uploads.</summary>
    private SeatPlay AccountPlay => _plays[_lobby.AccountSeat];

    /// <summary>Several seats on stage (RECORD and the chart editor are always one).</summary>
    private bool Multi => (_lobby.Multiplayer || _lobby.Watching) && _rec == null && _edit == null; // a watching PC shows the room's players, never its own

    private Lobby Router => Multi ? _lobby : _solo;

    private int SeatOfDevice(int device) => Router.SeatOf(device);

    /// <summary>The seats on stage, left to right.</summary>
    private List<SeatPlay> OnStage => Multi ? _lobby.Occupied.Select(s => _plays[s.Index]).ToList() : new List<SeatPlay> { P1 };

    private IEnumerable<SeatPlay> LocalOnStage => OnStage.Where(p => !p.Remote);

    /// <summary>What the HUD shows for a seat: its own judge here, or the latest it heard from the PC that plays it.</summary>
    private ISeatState StateOf(SeatPlay p) =>
        !p.Remote ? p.Seat : _feed.TryLatest(p.Index, out var heard) ? heard : SeatSnapshot.Empty(p.Index, p.Part);

    private static readonly string[] Counted = { "One", "Two", "Three", "Four" };

    private void InitPlayers()
    {
        _lobby = new Lobby(_settings.LastPart) { JoiningAllowed = _settings.LocalPlayers };
        for (var i = 0; i < _plays.Length; i++)
        {
            var p = _plays[i] = new SeatPlay(_lobby.Seats[i]) { Highway = _stage };
            WireSeat(p);
        }
    }

    /// <summary>A seat's judge calls out to its highway, the crowd and its banners.</summary>
    private void WireSeat(SeatPlay p)
    {
        var judge = p.Judge;
        judge.NoteHit += n =>
        {
            if (n.Open && !p.Seat.OnDrums)
            {
                p.Highway.HitOpen();
            }
            else
            {
                p.Highway.Hit(n.Lane);
            }
        };
        judge.Judged += j => OnJudged(p, j);
        judge.SurgePhraseCompleted += () =>
        {
            _crowd.Cheer();
            _stage.CrowdBurst(0.4f);
            Banner(p, judge.SurgeReady ? "SURGE READY!" : "SURGE +25%");
        };
        judge.SurgeChanged += on =>
        {
            if (on)
            {
                _crowd.Roar();
                _stage.CrowdBurst(1f);
                Banner(p, "SURGE!");
            }
        };
        judge.StreakMilestone += n =>
        {
            _crowd.Cheer(n >= 100 ? 1f : n >= 50 ? 0.6f : 0.35f);
            _stage.CrowdBurst(n >= 100 ? 1f : 0.6f);
            p.StreakMilestone = n; // the seat's STREAK box pops (no banner: the side panel already shows it)
            p.StreakSerial++;
        };
        judge.SoloEnded += (hit, total, bonus) =>
        {
            if (hit * 2 >= total)
            {
                _crowd.Cheer(hit == total ? 1f : 0.5f);
                _stage.CrowdBurst(hit == total ? 1f : 0.5f);
            }

            Banner(p, hit == total ? $"PERFECT SOLO! +{bonus:N0}" : $"SOLO {hit * 100 / Math.Max(1, total)}%  +{bonus:N0}");
        };
        judge.EndingSettled += (paid, points) =>
        {
            if (paid && points > 0)
            {
                _crowd.Roar();
                _stage.CrowdBurst(1f);
                Banner(p, $"BIG FINISH! +{points:N0}");
            }
        };
        judge.StreakBroken += lost =>
        {
            if (lost >= 15)
            {
                _crowd.Groan();
            }
        };
        WireVocals(p); // Main.Vocals.cs
        WireFreestyle(p); // Main.Freestyle.cs
    }

    /// <summary>Each frame: back on the main menu, guests go home; with remote seats, this PC's seats are shared.</summary>
    private void TickPlayers()
    {
        if (_phase != Phase.Playing)
        {
            StopVoice(); // paused, results, menus: the microphone stops listening (Main.Vocals.cs)
        }

        if (_lobby.HasRemote && _phase is Phase.Part or Phase.Intro or Phase.Playing or Phase.Paused or Phase.Results)
        {
            _feedSeq++;
            foreach (var p in _plays.Where(p => p.Lobby.Owner.IsLocal))
            {
                _feed.Publish(p.Seat.Snapshot(_feedSeq) with { Held = HeldBits(p) }); // never waits: the feed sends in the background
            }

            if (_phase == Phase.Results && Now - _resultsAt < 2)
            {
                foreach (var p in _resultSeats.Where(p => p.Remote))
                {
                    ShowGuestResults(p, abandoned: false);
                }
            }
        }
    }

    private void ResetGuests()
    {
        _lobby.Reset();
        foreach (var p in _plays.Skip(1))
        {
            p.Clear();
            p.Results = null;
        }
    }

    // --- Joining (part select) -----------------------------------------------

    private bool CanJoinHere(int device) => (_phase == Phase.Part && _partSong != null || BandLobbyOpen) && _rec == null && _edit == null && RoomHasPlace && _lobby.CanJoin(device);

    /// <summary>The devices on this PC besides the keyboard: joypads Godot sees, and Xbox One guitars.</summary>
    private IEnumerable<int> ConnectedDevices() =>
        Input.GetConnectedJoypads().Concat(Enumerable.Range(InputDevices.FirstXboxOne, _guitars.Connected.Count))
            .Concat(Enumerable.Range(InputDevices.FirstMidi, _midiInputs.Length))
            .Where(d => !_twins.Ignored(d));

    /// <summary>What a device can play (a joypad's name tells a drum kit or a guitar apart; a MIDI kit has pads).</summary>
    private PartInputs DeviceDrives(int device) => device switch
    {
        >= 0 and < InputDevices.FirstXboxOne => InputDevices.Drives(device, PadName(device)),
        >= InputDevices.FirstXboxOne and < InputDevices.FirstMidi when _guitars.IsDrums(device) => PartInputs.Pads,
        _ => InputDevices.Drives(device),
    };

    /// <summary>A drum kit: only pads (MIDI kits, and controllers that say they're drums).</summary>
    private bool IsDrumDevice(int device) => device != InputDevices.Keyboard && DeviceDrives(device) == PartInputs.Pads;

    private bool SeatCanPlay(SeatPlay p, Instrument instrument)
    {
        _lobby.VoiceAvailable = VoiceAvailable;
        return _lobby.CanPlay(p.Index, instrument, ConnectedDevices(), DeviceDrives) && (instrument != Instrument.Vocals || SingerPicked(p) == null);
    }

    /// <summary>Whether a part suits the seat's device, for where part select starts it (never a lock).</summary>
    private bool SeatSuits(SeatPlay p, Instrument instrument) => _lobby.Suits(p.Index, instrument, ConnectedDevices(), DeviceDrives);

    private void JoinSeat(int device)
    {
        var seat = _lobby.Join(device);
        if (seat < 0)
        {
            return;
        }

        var p = _plays[seat];
        GD.Print($"[players] player {seat + 1} joined on device {device}; player 1 is on {_lobby.AccountDevice}");
        _crowd.MenuConfirm();
        _crowd.Cheer(0.4f);
        p.Picked = false;
        if (_phase == Phase.Part)
        {
            EnterPartSelectFor(p);
        }

        Toast($"Player {seat + 1} joined", device == InputDevices.Keyboard ? "Esc on the keyboard leaves." : "Red on their controller leaves.");
    }

    private void LeaveSeat(SeatPlay p)
    {
        if (_lobby.Leave(p.Lobby.Owner.Device) < 0)
        {
            return;
        }

        GD.Print($"[players] player {p.Index + 1} left");
        _crowd.MenuBack();
        p.Clear();
        p.Results = null;
        if (!_lobby.Multiplayer)
        {
            if (P1.Step == 2)
            {
                P1.Step = 1; // player 1 was waiting for them: pick again or start
                P1.Lobby.Ready = false;
            }

            Toast($"Player {p.Index + 1} left", "One player again: every controller plays as player 1.");
            return;
        }

        Toast($"Player {p.Index + 1} left", "");
        TryStartAll();
    }

    /// <summary>"PLAYER 2: PRESS GREEN TO JOIN" on part select, while a seat is open and a device without one could take it.</summary>
    private string JoinHint()
    {
        if (!_lobby.JoiningAllowed || _rec != null || _edit != null || _lobby.Count >= Lobby.MaxSeats)
        {
            return "";
        }

        var pads = ConnectedDevices().Any(_lobby.CanJoin);
        var keys = _lobby.CanJoin(InputDevices.Keyboard);
        var next = _lobby.Seats.First(s => s.Owner.IsOpen).Index + 1;
        return (pads, keys) switch
        {
            (true, true) => $"PLAYER {next}: PRESS GREEN OR ENTER TO JOIN",
            (true, false) => $"PLAYER {next}: PRESS GREEN TO JOIN",
            (false, true) => $"PLAYER {next}: PRESS ENTER TO JOIN",
            _ => "",
        };
    }

    /// <summary>Menu keys: joining, a guest's keyboard on part select, and whose keyboard it is.</summary>
    private bool HandlePlayersKey(InputEventKey key)
    {
        _menuDevice = InputDevices.Keyboard;
        if (!key.Echo && key.PhysicalKeycode is Key.Enter or Key.KpEnter && !key.AltPressed && TakeNewPlayer(InputDevices.Keyboard))
        {
            return true; // Main.DropIn.cs
        }

        if (BandLobbyOpen)
        {
            // The band's (or room's) page: Enter on a keyboard without a place joins, and a guest's keyboard only leaves.
            if (!key.Echo && key.PhysicalKeycode is Key.Enter or Key.KpEnter && !key.AltPressed && CanJoinHere(InputDevices.Keyboard))
            {
                JoinSeat(InputDevices.Keyboard);
                return true;
            }

            if (_lobby.Multiplayer && _lobby.SeatOf(InputDevices.Keyboard) is var guest and > 0)
            {
                return BandGuestKey(key, guest); // Main.Band.cs
            }
        }

        if (_phase != Phase.Part || ModsOpen)
        {
            _lobby.Used(InputDevices.Keyboard);
            return false;
        }

        if (!key.Echo && key.PhysicalKeycode is Key.Enter or Key.KpEnter && !key.AltPressed && CanJoinHere(InputDevices.Keyboard))
        {
            JoinSeat(InputDevices.Keyboard);
            return true;
        }

        var seat = _lobby.Multiplayer ? _lobby.SeatOf(InputDevices.Keyboard) : 0;
        if (seat > 0)
        {
            var p = _plays[seat];
            switch (key.PhysicalKeycode)
            {
                case Key.Left:
                    PartSide(p, -1);
                    return true;
                case Key.Up:
                    PartNav(p, -1);
                    return true;
                case Key.Down or Key.Right:
                    PartNav(p, 1);
                    return true;
                case Key.Enter or Key.KpEnter or Key.Space when !key.Echo:
                    PartConfirm(p);
                    return true;
                case Key.Escape or Key.Backspace when !key.Echo:
                    PartBack(p);
                    return true;
                default:
                    return key.PhysicalKeycode is not (Key.F11 or Key.F3 or Key.Bracketleft or Key.Bracketright);
            }
        }

        if (seat < 0)
        {
            return true; // not anyone's
        }

        _lobby.Used(InputDevices.Keyboard);
        return false;
    }

    /// <summary>Raw joypad buttons in menus: Start joins on part select, and a guest's d-pad steps their choice.</summary>
    private bool HandlePlayersPadEvent(InputEvent e)
    {
        if (e is InputEventJoypadButton { Pressed: true } or InputEventJoypadMotion)
        {
            _menuDevice = e.Device;
        }

        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start } joins && TakeNewPlayer(joins.Device))
        {
            return true; // Main.DropIn.cs
        }

        if (BandLobbyOpen && e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start } start && CanJoinHere(start.Device))
        {
            JoinSeat(start.Device);
            return true;
        }

        if (_phase != Phase.Part || ModsOpen || e is not InputEventJoypadButton { Pressed: true } b)
        {
            return false;
        }

        if (b.ButtonIndex == JoyButton.Start && CanJoinHere(b.Device))
        {
            JoinSeat(b.Device);
            return true;
        }

        if (_lobby.Multiplayer && _lobby.SeatOf(b.Device) is var seat and > 0)
        {
            if (b.ButtonIndex is JoyButton.DpadLeft or JoyButton.DpadRight && !FretOrStrumButton(b.ButtonIndex))
            {
                PartSide(_plays[seat], b.ButtonIndex == JoyButton.DpadLeft ? -1 : 1);
                return true;
            }

            return b.ButtonIndex is JoyButton.Start or JoyButton.Back;
        }

        return false;
    }

    private bool FretOrStrumButton(JoyButton button) =>
        _settings.Guitar.Frets.Concat(_settings.Guitar.Strum).Any(x => x.Kind == BindingKind.Button && x.Index == (int)button);

    /// <summary>A guitar's input in menus: joining, a guest's guitar on part select, and whose guitar it is. True when used here.</summary>
    private bool HandlePlayersPad(PlayInput input)
    {
        _menuDevice = input.Device;
        if (input is { Kind: PlayInputKind.FretDown, Lane: 0 } && TakeNewPlayer(input.Device))
        {
            return true; // Main.DropIn.cs
        }

        if (BandLobbyOpen)
        {
            // The band's (or room's) page: Green on a device without a place joins; a guest's Red leaves, and nothing else of theirs steers the menu.
            if (input is { Kind: PlayInputKind.FretDown, Lane: 0 } && CanJoinHere(input.Device))
            {
                JoinSeat(input.Device);
                return true;
            }

            if (_lobby.Multiplayer && _lobby.SeatOf(input.Device) is var guest and > 0)
            {
                if (input is { Kind: PlayInputKind.FretDown, Lane: 1 })
                {
                    LeaveSeat(_plays[guest]);
                }

                return true;
            }
        }

        if (_phase != Phase.Part)
        {
            _lobby.Used(input.Device);
            return false;
        }

        if (input is { Kind: PlayInputKind.FretDown, Lane: 0 } && CanJoinHere(input.Device))
        {
            JoinSeat(input.Device);
            return true;
        }

        var seat = _lobby.Multiplayer ? _lobby.SeatOf(input.Device) : 0;
        if (seat > 0)
        {
            var p = _plays[seat];
            switch (input.Kind)
            {
                case PlayInputKind.Strum:
                    PartNav(p, input.Lane < 0 ? -1 : 1);
                    break;
                case PlayInputKind.FretDown when input.Lane == 0:
                    PartConfirm(p);
                    break;
                case PlayInputKind.FretDown when input.Lane == 1:
                    PartBack(p);
                    break;
                case PlayInputKind.FretDown when input.Lane is 2 or 3:
                    PartNav(p, input.Lane == 2 ? -1 : 1);
                    break;
            }

            return true;
        }

        if (seat < 0)
        {
            return true;
        }

        _lobby.Used(input.Device);
        return false;
    }

    /// <summary>The strum bar held in menus repeats: on part select, for whichever seat holds it.</summary>
    /// <summary>Holding the strum bar this long on the setlist jumps a group at a time (a letter, a pack, a decade).</summary>
    private const double StrumJumpAfter = 1.0;

    private void StrumRepeatNav(int dir)
    {
        if (SongsShown && !_listsOpen && _controls.StrumHeldFor(Now) >= StrumJumpAfter)
        {
            JumpSetlistGroup(dir);
            return;
        }

        if (_phase == Phase.Part && _lobby.Multiplayer)
        {
            switch (_lobby.SeatOf(_controls.StrumDevice))
            {
                case > 0 and var seat:
                    PartNav(_plays[seat], dir);
                    return;
                case < 0:
                    return;
            }
        }

        Nav(dir);
    }

    // --- On stage -----------------------------------------------------------

    /// <summary>
    /// A seat's part into its judge, highway zones and crowd meter. With <paramref name="carry"/>, the run
    /// goes on from it (a mid-song difficulty change): the score, streak and Surge stay, and the crowd meter too.
    /// </summary>
    private void LoadSeat(SeatPlay p, Chart chart, double playableFrom, Judge.JudgeTally? carry = null)
    {
        // Play a difficulty the part has: the nearest one (the easier on a tie; Expert+ falls back
        // to Expert). The setting keeps the player's choice for songs that have it.
        var have = chart.Difficulties(p.Part.Instrument);
        if (have.Count > 0 && !have.Contains(p.Part.Difficulty))
        {
            var nearest = have.OrderBy(d => Math.Abs((int)d - (int)p.Part.Difficulty)).ThenBy(d => d).First();
            p.Part = p.Part with { Difficulty = nearest };
        }

        var (instrument, difficulty) = (p.Part.Instrument, p.Part.Difficulty);
        p.Health.Loyal = LoyalCrowd; // Main.Tour.cs
        if (instrument == Instrument.Vocals)
        {
            if (carry != null)
            {
                p.Vocal.SetDifficulty(difficulty); // sung phrases stay settled; what's to come is judged at the new one
                p.Health.UseDifficulty(difficulty);
                return;
            }

            LoadVocalSeat(p, chart);
            p.Seat.Begin();
            p.Health.Reset(difficulty);
            p.PendingDifficulty = null;
            GD.Print($"[players] player {p.Index + 1} sings {p.Part}: {p.Vocal.Notes.Count} notes in {p.Vocal.Playable} phrases");
            return;
        }

        var drums = instrument == Instrument.Drums;
        var judge = p.Judge;
        var mods = ModsFor(instrument);
        if (Rewatching)
        {
            playableFrom = _watch!.PlayableFrom / 1e6;
        }

        judge.SetLeniency(_watch?.Leniency ?? _settings.Leniency, difficulty, drums, PlayingLocal && _practice == null ? mods.Speed / 100.0 : 1, mods.Feel, mods.ExtraMs);
        judge.Load(mods.Apply(chart.NotesFor(instrument, difficulty), instrument, _songKey), playableFrom, chart.BeatLengthAt, hopos: !drums,
            chart.HopoThreshold, chart.SurgeFor(instrument, difficulty) ?? SurgePlanner.Plan(chart, instrument));
        if (carry == null)
        {
            judge.StartWithSurge(mods.SurgeStart / 100f); // the tour's HOT START
        }

        var free = LoadFreestyle(p, chart); // Main.Freestyle.cs
        judge.UseLanes(chart.LanesFor(instrument, difficulty), trillsAsTaps: !drums && mods.Strike != NoteStrike.Strums);
        judge.UseSolos(chart.SolosFor(instrument, difficulty));
        if (drums)
        {
            judge.UseFills(chart.FillsFor(instrument, difficulty));
        }

        var ending = chart.BigRockEndingsFor(instrument)?.FirstOrDefault();
        judge.UseBigRockEnding(ending);

        // What the stage marks on the highway: a lane strip on each lane with notes in a lane
        // marker (never the kick), the solos, the ending, and the fills (shown while Surge is ready).
        p.Zones.Clear();
        p.InSolo = p.InEnding = false;
        foreach (var lane in chart.LanesFor(instrument, difficulty) ?? new List<LaneMarker>())
        {
            var lanes = judge.Notes.Where(n => lane.Contains(n.T) && !(drums && n.Lane == StageScene.DrumKickLane) && !(n.Open && !drums))
                .Select(n => n.Lane).Distinct();
            p.Zones.AddRange(lanes.Select(l => new StageZone(lane.T, lane.Len, ZoneKind.Lane, l)));
        }

        p.Zones.AddRange((chart.SolosFor(instrument, difficulty) ?? new List<Phrase>()).Where(ph => !free.Exists(f => f.Contains(ph.T))).Select(ph => new StageZone(ph.T, ph.Len, ZoneKind.Solo)));
        p.Zones.AddRange(free.SelectMany(ph => Enumerable.Range(drums ? 1 : 0, drums ? 4 : 5).Select(l => new StageZone(ph.T, ph.Len, ZoneKind.Freestyle, l))));
        if (drums)
        {
            p.Zones.AddRange((chart.FillsFor(instrument, difficulty) ?? new List<Phrase>()).Select(ph => new StageZone(ph.T, ph.Len, ZoneKind.Fill)));
        }

        if (ending != null)
        {
            p.Zones.Add(new StageZone(ending.T, ending.Len, ZoneKind.Ending));
        }

        if (carry != null)
        {
            judge.Resume(carry);
            p.Health.UseDifficulty(difficulty);
            return;
        }

        p.Seat.Begin();
        p.Health.Reset(difficulty);
        p.PadWhammy = p.PadTilt = 0;
        p.PendingDifficulty = null;
        if (Multi)
        {
            GD.Print($"[players] player {p.Index + 1} plays {p.Part}: {judge.Notes.Count} notes");
        }
    }

    /// <summary>The frets a seat holds right now, across their devices.</summary>
    private bool[] HeldNow(SeatPlay p)
    {
        if (Rewatching)
        {
            return (bool[])_watchHeld.Clone();
        }

        if (!p.Remote)
        {
            return _controls.HeldSnapshot(d => Router.SeatOf(d) == p.Index);
        }

        // Another PC's player: the frets their last snapshot said they held.
        var bits = StateOf(p) is SeatSnapshot s ? s.Held : 0;
        var held = new bool[Seat.LaneCount];
        for (var i = 0; i < held.Length; i++)
        {
            held[i] = (bits & (1 << i)) != 0;
        }

        return held;
    }

    /// <summary>A local seat's held frets as bits, for its snapshot.</summary>
    private int HeldBits(SeatPlay p)
    {
        var held = HeldNow(p);
        var bits = 0;
        for (var i = 0; i < held.Length && i < 6; i++)
        {
            bits |= held[i] ? 1 << i : 0;
        }

        return bits;
    }

    /// <summary>The keyboard's keys are kick and pads when the seat it belongs to is on drums.</summary>
    private bool KeyboardOnDrums => SeatOfDevice(InputDevices.Keyboard) is var seat and >= 0 && _plays[seat].Seat.OnDrums;

    /// <summary>A seat's crowd meter emptied with fail on: alone, the song fails; in a band, they drop out until everyone has.</summary>
    private void SeatEmptied(SeatPlay p)
    {
        if (!Multi)
        {
            _failPending = true;
            return;
        }

        if (p.Seat.Out)
        {
            return;
        }

        var at = SongTimeAt(Now);
        p.Seat.Out = true;
        p.Seat.OutAt = at;
        GD.Print($"[players] player {p.Index + 1} failed at {at:0.0}s");
        _crowd.Groan();
        if (p.Index == _lobby.AccountSeat)
        {
            FinishReplay("failed", at); // their run ends here; the others play on
        }

        Banner(p, $"{p.Label} FAILED");
        _failPending = OnStage.All(s => StateOf(s).Out);
    }

    private void OnJudged(SeatPlay p, Judgement j)
    {
        var ms = (int)Math.Round(j.OffsetSec * 1000 / PlayRate); // judged in song time, heard in real time
        DuckOnJudgement(j.Kind, p.Part);
        if (_phase == Phase.Playing)
        {
            switch (j.Kind)
            {
                case JudgementKind.Perfect or JudgementKind.Good:
                    p.Health.Hit(p.Judge.SurgeActive);
                    break;
                case JudgementKind.Miss:
                    p.Health.Miss();
                    break;
                case JudgementKind.Overstrum:
                    p.Health.Overstrum();
                    break;
            }

            // Ending the song mid-judge would pull the chart out from under the judge: TickPlaying does it.
            // In a band, the one who emptied drops out and the song goes on.
            if (p.Health.Empty && !NoFail && _edit == null)
            {
                SeatEmptied(p);
            }
        }

        switch (j.Kind)
        {
            case JudgementKind.Perfect:
                ShowJudgement(p, "PERFECT", j.Hopo ? "HAMMER-ON" : "", Brand.AmberHot);
                break;
            case JudgementKind.Good:
                ShowJudgement(p, "GOOD", $"{Math.Abs(ms)} MS {(ms > 0 ? "LATE" : "EARLY")}", Colors.White);
                break;
            case JudgementKind.Miss or JudgementKind.Overstrum:
                ShowJudgement(p, j.Kind == JudgementKind.Miss ? "MISS" : "OVERSTRUM", "", new Color("ff4d5e"));
                if (_settings.MissSounds)
                {
                    _crowd.Miss();
                }

                break;
        }
    }

    private static void ShowJudgement(SeatPlay p, string text, string sub, Color color)
    {
        p.JudgeText = text;
        p.JudgeSub = sub;
        p.JudgeColor = color;
        p.JudgeSerial++;
    }

    private static void Banner(SeatPlay p, string text)
    {
        p.BannerText = text;
        p.BannerSerial++;
    }

    /// <summary>Surge for a seat: Select on their guitar, Shift on the keyboard, or tilting up.</summary>
    private void TryActivateSurge(int seat, string by = "")
    {
        if (_phase != Phase.Playing || Rewatching || seat < 0 || _plays[seat] is not { Remote: false } p || !OnStage.Contains(p) || p.Seat.Out)
        {
            return;
        }

        if (p.Index == _lobby.AccountSeat)
        {
            _replayRec?.Surge(SongTimeAt(Now));
        }

        if (p.Seat.ActivateSurge())
        {
            GD.Print($"[surge] {(Multi ? $"player {p.Index + 1} " : "")}on at {SongTimeAt(Now):0.00}s{(by.Length > 0 ? $" ({by})" : "")}");
        }
        else if (by.Length > 0)
        {
            GD.Print($"[surge] {by} at {SongTimeAt(Now):0.00}s, but {(p.Judge.SurgeActive ? "Surge is already on" : "the meter isn't full enough")}");
        }
    }

    /// <summary>--surge=full in builds run from source: every seat's Surge meter stays full (refilled once it runs out), to test the buttons.</summary>
    private static readonly bool SurgeAlwaysFull = !OS.HasFeature("template") && OS.GetCmdlineUserArgs().Contains("--surge=full");

    /// <summary>The Xbox One guitar's whammy and tilt (read without a device) go to the first seat on such a guitar, else player 1's.</summary>
    private int ExtrasSeat => !Multi ? 0
        : OnStage.FirstOrDefault(p => !p.Remote && p.Lobby.Owner.Device is >= InputDevices.FirstXboxOne and < InputDevices.FirstMicrophone)?.Index ?? 0;

    /// <summary>Xbox 360-style guitars put the whammy on the right stick's X and tilt on its Y (kept per seat).</summary>
    private void TrackPadExtras(InputEvent e)
    {
        if (e is not InputEventJoypadMotion m || m.Device >= InputDevices.FirstXboxOne || SeatOfDevice(m.Device) is not (>= 0 and var seat))
        {
            return;
        }

        if (m.Axis == JoyAxis.RightX)
        {
            // Rests at -1; the PlayStation 3's in the middle.
            _plays[seat].PadWhammy = Math.Clamp(_padKinds.TryGetValue(m.Device, out var kind) && kind.Whammy ? m.AxisValue : (m.AxisValue + 1) / 2, 0, 1);
        }
        else if (m.Axis == JoyAxis.RightY)
        {
            _plays[seat].PadTilt = Math.Clamp(-m.AxisValue, 0, 1);
        }
    }

    private double _shareSeen;

    /// <summary>Per frame while playing: whammy to each seat's judge, and tilting up starts their Surge.</summary>
    private void PollGuitarExtras()
    {
        if (PadsIgnored || Rewatching)
        {
            return;
        }

        var extrasSeat = ExtrasSeat;
        var share = _extras.SharePressedAt;
        if (share > _shareSeen)
        {
            _shareSeen = share;
            if (Now - share < 0.25) // a press just now, not one left over from a menu
            {
                TryActivateSurge(extrasSeat, "share"); // Share on a guitar read through GameInput: Surge, as View is
            }
        }

        foreach (var p in LocalOnStage)
        {
            if (SurgeAlwaysFull && !p.Seat.OnVocals && !p.Judge.SurgeActive && p.Judge.SurgeMeter < 1f)
            {
                p.Judge.DebugSetSurge(1f, false); // --surge=full: testing Surge buttons
            }

            var extras = extrasSeat == p.Index;
            var whammy = Math.Max(extras ? _extras.Whammy : 0, p.PadWhammy) > 0.5f;
            if (p.Index == _lobby.AccountSeat && whammy != p.Judge.Whammy)
            {
                _replayRec?.Whammy(SongTimeAt(Now), whammy);
            }

            p.Judge.Whammy = whammy;
            var tilt = Math.Max(extras ? _extras.Tilt : 0, p.PadTilt);
            if (!p.TiltUp && tilt > 0.6f)
            {
                p.TiltUp = true;
                TryActivateSurge(p.Index, "tilt");
            }
            else if (p.TiltUp && tilt < 0.4f)
            {
                p.TiltUp = false;
            }

            if (!p.Seat.OnVocals)
            {
                TickAutoSurge(p.Index, p.Judge); // Main.AutoSurge.cs (a singer's goes on between phrases: TickVocals)
            }
        }
    }

    /// <summary>The highways on stage, each frame of a song: one per seat, left to right.</summary>
    private void DriveHighways(double t)
    {
        // A singer has no highway (the vocal track is theirs): the others share the runway.
        var band = OnStage;
        var seats = band.Where(p => !Sings(p)).ToList();
        _stage.Highways = Multi ? seats.Count : seats.Count == 0 ? 0 : 1;
        // Online with one player here: theirs in the middle, the room's at the sides, faded (StageScene.Focus).
        _stage.Focus = FocusLayout || (InRoom && seats.Count > 1 && !seats[0].Remote && seats.Count(p => !p.Remote) == 1);
        var beatLen = _chart?.BeatLengthAt(t) ?? 0.5;
        var origin = _chart is { Beats.Count: > 0 } ? _chart.Beats[0] : 0;

        // The crowd and band follow the band: the crowd meter most, then the streak, multiplier and Surge (the best of them).
        _stage.CrowdPerf = band.Max(p => CrowdPerfOf(StateOf(p)));
        for (var slot = 0; slot < seats.Count; slot++)
        {
            var p = seats[slot];
            p.Highway = _stage.HighwayAt(slot);
            p.Highway.Dim = LooksRemote(p) ? (OnLan ? LanDim : OnlineDim) : 0;
            p.Highway.Origin = LooksRemote(p) ? (OnLan ? Brand.Green : OnlineInk) : null;
            var state = StateOf(p);
            BuildGems(p, state, t);
            if (p == P1 && _rec != null)
            {
                RecordStageViews(t);
            }

            if (p == P1 && _edit is { Testing: false })
            {
                EditorStageViews(t);
            }

            var surgeReady = !state.SurgeActive && state.SurgeMeter >= 0.5f;
            p.ZoneViews.Clear();
            foreach (var z in p.Zones)
            {
                if (z.T + z.Len >= t - 1.0 && z.T <= t + p.Highway.Ahead && (z.Kind != ZoneKind.Fill || surgeReady))
                {
                    p.ZoneViews.Add(z);
                }
            }

            p.Highway.SetZones(p.ZoneViews);

            // Call out a solo and the big rock ending as they start.
            var inSolo = p.Judge.ActiveSolo != null;
            if (inSolo && !p.InSolo && _phase == Phase.Playing)
            {
                Banner(p, "SOLO!");
            }

            p.InSolo = inSolo;
            var inEnding = p.Judge.InEnding(t);
            if (inEnding && !p.InEnding && _phase == Phase.Playing)
            {
                Banner(p, Multi ? "BIG ROCK ENDING!" : "BIG ROCK ENDING! PLAY ANYTHING");
            }

            p.InEnding = inEnding;
            CallFullCombo(p);
            p.Highway.Drums = p.Seat.OnDrums;
            p.Highway.SetLook(LookOf(p));
            p.Highway.Vanish = Mods.Vanish;
            p.Highway.SetSong(t, beatLen, origin, p.Gems, HeldNow(p), state.SurgeMeter, state.SurgeActive, _barLines);
            p.Highway.SetCrowd(state.Health, NoFail);
        }
    }

    /// <summary>The last note landed and none got away: everyone hears about it. Not in practice, or after a mid-song difficulty switch.</summary>
    private void CallFullCombo(SeatPlay p)
    {
        if (p.Seat.FullComboCalled || p.Remote || _phase != Phase.Playing || _practice != null || _rec != null || _edit != null || !_run.Ranked || !p.Seat.FullCombo)
        {
            return;
        }

        p.Seat.FullComboCalled = true;
        Banner(p, "FULL COMBO!");
        _crowd.Roar();
        _stage.CrowdBurst(1f);
        p.StreakMilestone = p.Seat.Streak;
        p.StreakSerial++;
    }

    /// <summary>The gems a seat's highway shows around song time <paramref name="t"/>: hit ones vanish (sustains keep their tail burning).</summary>
    private void BuildGems(SeatPlay p, ISeatState state, double t)
    {
        var drums = p.Seat.OnDrums;
        var surgeReady = !state.SurgeActive && state.SurgeMeter >= 0.5f;
        var notes = p.Judge.Notes;
        p.Gems.Clear();
        var ahead = p.Highway.Ahead;
        for (var i = 0; i < notes.Count; i++)
        {
            var n = notes[i];
            if (n.Skipped || n.End < t - 1.0 || n.T > t + ahead)
            {
                continue;
            }

            var mark = p.Remote ? RemoteMark(p, state, n, i, t) : NoteMark.Pending;
            var hit = p.Remote ? mark == NoteMark.Hit : n.Hit;
            var missed = p.Remote ? mark == NoteMark.Missed : n.Missed;
            var sustainActive = !p.Remote && n.SustainActive;
            if (hit && !sustainActive)
            {
                continue;
            }

            var sustaining = hit && sustainActive;
            p.Gems.Add(new GemView(n.T, n.Lane, n.Note.Len, missed || state.Out, sustaining, n.Hopo,
                Surge: n.SurgePhrase >= 0 && !n.SurgeLost, Wobble: sustaining && p.Judge.Whammy, Open: n.Open && !drums, Tap: n.Tap,
                Cymbal: drums && n.Note.Cymbal, Accent: drums && n.Note.Accent, Ghost: drums && n.Note.Ghost,
                Activation: n.Activation && surgeReady && !(hit || missed || n.Skipped)));
        }
    }

    /// <summary>
    /// How another PC's note shows here. Its hit or miss arrives a round trip after it crossed the strike line, so until then
    /// a note past the line is taken as hit (it leaves the line on time, as it did for them); a miss shows when that PC says
    /// so, or once nothing has come well past the round trip. A confirmed hit flares the lane, as a local one does.
    /// </summary>
    private NoteMark RemoteMark(SeatPlay p, ISeatState state, NoteState n, int i, double t)
    {
        var mark = state.Mark(i);
        if (p.RemoteSeen.Length != p.Judge.Notes.Count)
        {
            p.RemoteSeen = new NoteMark[p.Judge.Notes.Count];
        }

        if (mark == NoteMark.Hit && p.RemoteSeen[i] != NoteMark.Hit && n.T > t - 0.6)
        {
            if (n.Open && !p.Seat.OnDrums)
            {
                p.Highway.HitOpen();
            }
            else
            {
                p.Highway.Hit(n.Lane);
            }
        }

        p.RemoteSeen[i] = mark;
        if (mark != NoteMark.Pending || _room?.IsQuiet(p.Index) == true)
        {
            return mark;
        }

        var late = t - n.T;
        var trust = Math.Min(0.8, 0.15 + (_room?.Clock.RoundTripMs ?? 100) / 1000 + 1 / Riffover.Online.Rooms.RoomClient.SnapHz);
        return late <= RemoteLineGrace ? NoteMark.Pending : late <= RemoteLineGrace + trust ? NoteMark.Hit : NoteMark.Missed;
    }

    /// <summary>Development builds: <c>--layout=focus</c> shows a local band the way a room does (for band screenshots).</summary>
    private static readonly bool FocusLayout = !OS.HasFeature("template") && OS.GetCmdlineUserArgs().Contains("--layout=focus");

    /// <summary>How far past the strike line a remote note goes before it's taken as hit (about a hit window).</summary>
    private const double RemoteLineGrace = 0.06;

    /// <summary>How well a seat's doing for the crowd and the band on stage.</summary>
    private static float CrowdPerfOf(ISeatState s)
    {
        var baseMultiplier = s.SurgeActive ? s.Multiplier / 2 : s.Multiplier;
        return Math.Clamp(0.55f * s.Health + 0.25f * Math.Min(1f, s.Streak / 50f) + 0.1f * (baseMultiplier - 1) / 3f + (s.SurgeActive ? 0.15f : 0f), 0f, 1f);
    }

    /// <summary>Every seat's live numbers for the HUD, and where its highway is on screen.</summary>
    private void BuildPlaySeats(HudModel m)
    {
        m.Seats.Clear();
        if (!Multi || _phase is not (Phase.Intro or Phase.Playing or Phase.Paused))
        {
            return;
        }

        var lane = 0;
        foreach (var p in OnStage)
        {
            var s = StateOf(p);
            var sings = Sings(p); // their feedback is on the vocal track
            var hud = new SeatHud
            {
                Seat = p.Index,
                Lane = sings ? -1 : lane++,
                Faded = _stage.Focus && (p.Remote || (FocusLayout && p.Index > 0)),
                Where = WhereOf(p).Text,
                WhereInk = WhereOf(p).Ink,
                Label = s.Out ? $"{p.Label}  ·  FAILED" : p.Remote && _room?.IsQuiet(p.Index) == true ? $"{p.Label}  ·  OFFLINE" : $"{p.Label}  ·  {PartLabelOf(p)}",
                Score = s.Score,
                Streak = s.Streak,
                Multiplier = s.Multiplier,
                SurgeActive = s.SurgeActive,
                AccuracyPct = s.AccuracyPct,
                Out = s.Out,
                JudgeText = sings ? "" : p.JudgeText,
                JudgeSub = sings ? "" : p.JudgeSub,
                JudgeColor = p.JudgeColor,
                JudgeSerial = p.JudgeSerial,
                BannerText = sings ? "" : p.BannerText,
                BannerSerial = p.BannerSerial,
                StreakMilestone = p.StreakMilestone,
                StreakSerial = p.StreakSerial,
            };
            hud.HighwayKnown = !sings && p.Highway.HighwayOnScreen(out hud.StrikeLeft, out hud.StrikeRight, out hud.HighwayFar);
            hud.RailsKnown = !sings && p.Highway.RailCapsOnScreen(out hud.RailCapLeft, out hud.RailCapRight);
            m.Seats.Add(hud);
        }
    }

    /// <summary>How faded a highway is when its player is on another PC: online, or on this network (a touch less, as they're in the same place).</summary>
    private const float OnlineDim = 0.3f, LanDim = 0.2f;

    /// <summary>The colour that marks a player online (their score card's tag and their highway's rails); on this network is green.</summary>
    private static readonly Color OnlineInk = new("5cc8ff");

    /// <summary>The room is on this network (or a shot says so).</summary>
    private bool OnLan => RoomOnLan || _shotOrigin == "lan";

    /// <summary>Where a player in a room is, for their score card: this PC, online, or on this network (empty outside a room).</summary>
    private (string Text, Color Ink) WhereOf(SeatPlay p)
    {
        if (!InRoom && _shotOrigin == null)
        {
            return ("", Colors.White);
        }

        if (!LooksRemote(p))
        {
            return ("THIS PC", Brand.Dim);
        }

        // The PC's name (its player's account), not the seat's: a PC with two players is one place.
        var pcName = p.Remote && _room != null && int.TryParse(p.Lobby.Owner.PeerId.Split(':')[0], out var pc) ? _room.NameOf(pc) : "";
        var name = (p.Remote ? (pcName.Length > 0 ? pcName : "another PC") : ShotRemoteNames[Math.Min(p.Index, 3)]).ToUpperInvariant();
        return OnLan ? ($"ON THIS NETWORK  ·  {name}", Brand.Green) : ($"ONLINE  ·  {name}", OnlineInk);
    }

    private static string PartLabel(Part part) => $"{Instruments.Info(part.Instrument).Name} {Chart.DisplayName(part.Difficulty)}".ToUpperInvariant();

    private static int StarsFor(int hits, int pct) => hits == 0 ? 0 : pct >= 95 ? 5 : pct >= 85 ? 4 : pct >= 70 ? 3 : pct >= 50 ? 2 : 1;

    private static string BannerFor(int pct) => pct >= 95 ? "Legendary!" : pct >= 85 ? "Encore!" : pct >= 70 ? "Nice set" : pct >= 40 ? "Keep rocking" : "Keep practicing";

    /// <summary>When the results came up (seconds): the other PCs' last notes reach their cards for a moment after.</summary>
    private double _resultsAt;

    /// <summary>A guest's results (not the account seat's): saved on this PC, never uploaded. A remote seat's come from its feed.</summary>
    private void ShowGuestResults(SeatPlay p, bool abandoned)
    {
        var s = StateOf(p);
        var judge = p.Seat; // a judge's numbers, or a singer's
        var pct = s.AccuracyPct;
        var total = p.Remote ? s.Hits + s.Misses : judge.Playable;
        if (p.Remote)
        {
            var left = !s.Out && _room?.IsQuiet(p.Index) == true; // their PC dropped, or they left the song
            p.Results = new ResultsInfo(_songSnap.Title, _songSnap.Artist, s.Out ? "Failed" : left ? "Left the song" : BannerFor(pct), s.Out || left ? 0 : StarsFor(s.Hits, pct), s.Score, pct, s.Hits, total,
                (s as SeatSnapshot)?.MaxStreak ?? 0, (s as SeatSnapshot)?.Perfects ?? 0, "", false, s.Out || left, "");
            return;
        }

        var outNow = p.Seat.Out;
        var scoreKey = ScoreKeyFor(p, _songKey);
        var previousBest = _scores.Get(scoreKey, p.Part.Instrument, p.Part.Difficulty);
        var record = _run.SavesBest(_lobby, p.Index, finished: !abandoned && !outNow && p.JoinedAt < 0 && judge.Playable > 0)
            ? _scores.Record(scoreKey, p.Part, judge.Score, pct, judge.MaxStreak, _playingVersion, judge.FullCombo, SongGoals.Of(pct, judge.MaxStreak, judge.Playable, judge.FullCombo))
            : default;
        var stars = outNow || abandoned ? 0 : StarsFor(judge.Hits, pct);
        var bestLine = outNow ? $"Failed at {FormatTime(p.Seat.OutAt)}"
            : p.JoinedAt >= 0 ? $"Joined at {FormatTime(p.JoinedAt)}"
            : !_run.Ranked ? ""
            : record.SongBest ? previousBest == null ? "First score on this part!" : $"New best! (was {previousBest.Score:N0})"
            : previousBest != null ? $"Best: {previousBest.Line}" : "";
        var banner = outNow ? "Failed" : judge.FullCombo && !abandoned ? "Full combo!" : BannerFor(pct);
        p.Results = new ResultsInfo(_songSnap.Title, _songSnap.Artist, banner, stars, judge.Score, pct, judge.Hits, judge.Playable,
            judge.MaxStreak, judge.Perfects, bestLine, record.SongBest || record.VersionBest, abandoned || outNow, "");
        GD.Print($"[flow] results player {p.Index + 1} ({p.Part}): {judge.Score} pts, {pct}%, {judge.Hits}/{judge.Playable}{(outNow ? ", failed" : "")}");
    }

    /// <summary>The results cards: every seat that played, with what happened to its score.</summary>
    private void BuildResultSeats(HudModel m)
    {
        m.ResultSeats.Clear();
        if (_phase != Phase.Results || _results == null || !_resultsMulti)
        {
            return;
        }

        foreach (var p in _resultSeats)
        {
            var r = p == AccountPlay && !_lobby.Watching ? _results : p.Results;
            if (r == null)
            {
                continue;
            }

            var saved = !_run.Ranked && !p.Remote ? _run.NotSaved
                : p.Remote ? "SAVED ON THEIR PC"
                : p.JoinedAt >= 0 ? "JOINED LATE · NOT SAVED"
                : p == AccountPlay && !_run.Modified ? AccountLine()
                : RunRules.SavedHereLine;
            m.ResultSeats.Add(new SeatResultHud(p.Index, $"{p.Label}  ·  {PartLabelOf(p)}", r, saved));
        }

        m.ResultsVersus = _resultsVersus;
        if (_resultsVersus)
        {
            // Head to head: highest score first, each card with its place.
            var ranked = HeadToHead.Rank(m.ResultSeats.Select(s => (Score: s.Results.Score, Left: s.Results.Abandoned)).ToList());
            var ordered = ranked.Select(r => m.ResultSeats[r.Index] with { Label = $"{HeadToHead.Place(r.Place)}  ·  {m.ResultSeats[r.Index].Label}" }).ToList();
            m.ResultSeats.Clear();
            m.ResultSeats.AddRange(ordered);
        }
    }

    /// <summary>The account seat's card: whose account the score goes to, and the upload status.</summary>
    private string AccountLine()
    {
        var status = AccountStatus;
        return _account.SignedIn ? string.Join("  ·  ", new[] { _account.DisplayName.ToUpperInvariant(), status }.Where(x => x.Length > 0)) : status;
    }
}
