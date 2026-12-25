using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game;

public enum PlayInputKind
{
    FretDown,
    FretUp,
    Strum,
}

/// <summary>
/// A gameplay input with the monotonic time it arrived (seconds) and the device it came from
/// (<see cref="InputDevices"/>). For strums, Lane is the direction: -1 up, +1 down, 0 unknown (Enter/Space).
/// </summary>
/// <param name="Pads">From a drum kit's pads: every hit taps, whatever the part (pads play five lanes too).</param>
public readonly record struct PlayInput(PlayInputKind Kind, int Lane, double LocalTime, bool FromGuitar, int Device = InputDevices.Keyboard, bool Pads = false);

/// <summary>What a part is played with (<see cref="InstrumentInfo.Input"/>).</summary>
public enum PartInput
{
    /// <summary>Five frets and a strum: guitar, bass, rhythm and keys.</summary>
    Frets,

    /// <summary>Four pads and a kick: drums.</summary>
    Pads,

    /// <summary>A microphone: vocals (not playable yet).</summary>
    Voice,
}

/// <summary>The kinds of part a device (or a seat's devices) can play.</summary>
[Flags]
public enum PartInputs
{
    None = 0,
    Frets = 1 << PartInput.Frets,
    Pads = 1 << PartInput.Pads,
    Voice = 1 << PartInput.Voice,
    All = Frets | Pads | Voice,
}

public static class PartInputsExtensions
{
    public static PartInputs Flag(this PartInput input) => (PartInputs)(1 << (int)input);

    public static bool CanDrive(this PartInputs inputs, PartInput input) => (inputs & input.Flag()) != 0;
}

/// <summary>
/// Device ids for local play. The keyboard is one device; every joypad Godot sees keeps its own
/// id (0 and up); Xbox One/Series guitars read through Windows.Gaming.Input are numbered from
/// <see cref="FirstXboxOne"/>, clear of Godot's. Microphones, when they come, are numbered from
/// <see cref="FirstMicrophone"/> and drive <see cref="PartInputs.Voice"/> only.
/// </summary>
public static class InputDevices
{
    public const int Keyboard = -1;
    public const int FirstXboxOne = 64;

    /// <summary>USB-MIDI drum kits: one device per MIDI input, by its index (see <see cref="DrumPads"/>).</summary>
    public const int FirstMidi = 128;

    public const int FirstMicrophone = 256;

    public static bool IsMidi(int device) => device is >= FirstMidi and < FirstMicrophone;

    /// <summary>
    /// What a device can play. The keyboard has keys for frets and for pads, never a voice; an Xbox One
    /// guitar has frets; a MIDI drum kit has pads; a microphone has a voice. A joypad (or an Xbox One
    /// controller) is told apart by its <paramref name="name"/> (a drum kit or a guitar says so); anything
    /// else (a gamepad, a controller that doesn't say) may play frets or pads, and the player picks.
    /// </summary>
    public static PartInputs Drives(int device, string name = "")
    {
        if (device == Keyboard)
        {
            return PartInputs.Frets | PartInputs.Pads;
        }

        if (device >= FirstMicrophone)
        {
            return PartInputs.Voice;
        }

        if (IsMidi(device) || DrumPads.LooksLikeDrums(name))
        {
            return PartInputs.Pads;
        }

        if (device >= FirstXboxOne)
        {
            return PartInputs.Frets;
        }

        return name.Contains("guitar", StringComparison.OrdinalIgnoreCase) ? PartInputs.Frets : PartInputs.Frets | PartInputs.Pads;
    }
}

public enum SeatOwnerKind
{
    /// <summary>Nobody: the seat can be joined.</summary>
    Open,

    /// <summary>A player on this PC, on one device.</summary>
    Local,

    /// <summary>A player on another PC: their state comes from an <see cref="ISeatFeed"/>, never from devices here.</summary>
    Remote,
}

/// <summary>Who has a seat: nobody, a device on this PC, or a player elsewhere (their peer or account id, and name).</summary>
public readonly record struct SeatOwner(SeatOwnerKind Kind, int Device, string PeerId, string Name)
{
    public static readonly SeatOwner Open = new(SeatOwnerKind.Open, 0, "", "");

    public static SeatOwner Local(int device) => new(SeatOwnerKind.Local, device, "", "");

    public static SeatOwner Remote(string peerId, string name) => new(SeatOwnerKind.Remote, 0, peerId, name);

    public bool IsOpen => Kind == SeatOwnerKind.Open;

    public bool IsLocal => Kind == SeatOwnerKind.Local;

    public bool IsRemote => Kind == SeatOwnerKind.Remote;
}

/// <summary>One seat in the lobby: who has it, the part they picked, and whether they're ready to start.</summary>
public sealed class LobbySeat
{
    public LobbySeat(int index, Part part)
    {
        Index = index;
        Part = part;
    }

    public int Index { get; }

    public SeatOwner Owner { get; internal set; } = SeatOwner.Open;

    public Part Part { get; set; }

    public bool Ready { get; set; }

    public bool Occupied => !Owner.IsOpen;

    public string Label => $"Player {Index + 1}";
}

/// <summary>
/// The band: up to <see cref="MaxSeats"/> seats, each open, played on this PC with one device, or
/// played on another PC. The single-player game is a lobby with one seat. Player 1's seat is always
/// taken, by this PC, and is the account seat: the one signed in, whose score uploads with a replay.
/// <para>
/// With one local seat nothing changes from the classic game: every device on this PC (the keyboard,
/// any guitar or pad) drives it, and the device used last is remembered as theirs. Another device
/// joins on PLAY's band page or part select (Green or Start, Enter on the keyboard) and takes the lowest open seat; from
/// then on each device drives only its own seat, and a device without one drives nobody. A local
/// guest leaves with Red or Esc on their own device. Guests stay from song to song until they leave.
/// With <see cref="JoiningAllowed"/> off (Settings → LOCAL PLAYERS) nobody can join.
/// </para>
/// Remote seats are filled and freed by a network layer (<see cref="SeatRemote"/>, <see cref="Release"/>)
/// and never take input here. In a room this PC can also <see cref="Watch"/>: none of its players play, every seat is
/// free for players elsewhere, and <see cref="Play"/> brings player 1 back. Free of Godot, so it's unit tested.
/// </summary>
public sealed class Lobby
{
    public const int MaxSeats = 4;

    private readonly LobbySeat[] _seats;

    public Lobby(Part? firstPart = null)
    {
        var part = firstPart ?? new Part(Instrument.Guitar, Difficulty.Medium);
        _seats = Enumerable.Range(0, MaxSeats).Select(i => new LobbySeat(i, part)).ToArray();
        _seats[0].Owner = SeatOwner.Local(InputDevices.Keyboard);
    }

    /// <summary>Settings → LOCAL PLAYERS: whether another device on this PC may join.</summary>
    public bool JoiningAllowed { get; set; } = true;

    public IReadOnlyList<LobbySeat> Seats => _seats;

    /// <summary>The taken seats, in seat order (their highways go left to right in this order).</summary>
    public IEnumerable<LobbySeat> Occupied => _seats.Where(s => s.Occupied);

    public int Count => _seats.Count(s => s.Occupied);

    public int LocalCount => _seats.Count(s => s.Owner.IsLocal);

    public bool HasRemote => _seats.Any(s => s.Owner.IsRemote);

    /// <summary>More than one seat taken, here or elsewhere.</summary>
    public bool Multiplayer => Count > 1;

    /// <summary>One player on this PC: every local device drives their seat.</summary>
    public bool SharedDevices => LocalCount == 1;

    /// <summary>
    /// This PC watches a room's song instead of playing (its places went to players elsewhere): no seat is local, no
    /// device drives one, and nobody here can join until <see cref="Play"/>.
    /// </summary>
    public bool Watching { get; private set; }

    /// <summary>This PC stops playing and watches: every seat opens, player 1's included, for players on other PCs.</summary>
    public void Watch()
    {
        foreach (var s in _seats)
        {
            s.Owner = SeatOwner.Open;
            s.Ready = false;
        }

        AccountSeat = 0;
        Watching = true;
    }

    /// <summary>
    /// Back from watching: player 1 takes seat 0 on this device. Remote seats open again, since this PC's own players
    /// always sit first; the network layer seats the players elsewhere after them.
    /// </summary>
    public void Play(int device)
    {
        if (!Watching)
        {
            return;
        }

        foreach (var s in _seats)
        {
            s.Owner = SeatOwner.Open;
            s.Ready = false;
        }

        _seats[0].Owner = SeatOwner.Local(device);
        AccountSeat = 0;
        Watching = false;
    }

    /// <summary>The seat signed in on this PC: its score uploads, with a replay. Always a local seat (player 1 unless moved).</summary>
    public int AccountSeat { get; private set; }

    public bool IsAccountSeat(int seat) => seat == AccountSeat;

    /// <summary>Makes another local seat the signed-in one.</summary>
    public bool SetAccountSeat(int seat)
    {
        if (seat < 0 || seat >= MaxSeats || !_seats[seat].Owner.IsLocal)
        {
            return false;
        }

        AccountSeat = seat;
        return true;
    }

    /// <summary>The device the account seat's player used last while alone: theirs once someone joins.</summary>
    public int AccountDevice => _seats[AccountSeat].Owner.IsLocal ? _seats[AccountSeat].Owner.Device : InputDevices.Keyboard;

    /// <summary>Which seat a device on this PC drives, or -1 for a device without one while several play here.</summary>
    public int SeatOf(int device)
    {
        if (SharedDevices)
        {
            return AccountSeat;
        }

        for (var i = 0; i < _seats.Length; i++)
        {
            if (_seats[i].Owner.IsLocal && _seats[i].Owner.Device == device)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>A device was used (in menus): with one player here, it becomes theirs.</summary>
    public void Used(int device)
    {
        if (SharedDevices)
        {
            _seats[AccountSeat].Owner = SeatOwner.Local(device);
        }
    }

    /// <summary>A player's device turned out to be another one too (<see cref="DeviceTwins"/>): their seat goes to that one, unless it has its own.</summary>
    public bool Move(int from, int to)
    {
        if (Owns(to) || Array.Find(_seats, s => s.Owner.IsLocal && s.Owner.Device == from) is not { } seat)
        {
            return false;
        }

        seat.Owner = SeatOwner.Local(to);
        return true;
    }

    private int FirstOpen => Array.FindIndex(_seats, s => s.Owner.IsOpen);

    private bool Owns(int device) => _seats.Any(s => s.Owner.IsLocal && s.Owner.Device == device);

    /// <summary>Whether a Green/Start/Enter press on this device would take a seat.</summary>
    public bool CanJoin(int device) => JoiningAllowed && !Watching && FirstOpen >= 0 && !Owns(device);

    /// <summary>The device takes the lowest open seat: its index, or -1.</summary>
    public int Join(int device)
    {
        if (!CanJoin(device))
        {
            return -1;
        }

        var seat = _seats[FirstOpen];
        seat.Owner = SeatOwner.Local(device);
        seat.Ready = false;
        return seat.Index;
    }

    /// <summary>A local guest leaves, from their own device (the account seat never does): their seat index, or -1.</summary>
    public int Leave(int device)
    {
        var seat = SharedDevices ? -1 : SeatOf(device);
        if (seat < 0 || seat == AccountSeat)
        {
            return -1;
        }

        Release(seat);
        return seat;
    }

    /// <summary>A player elsewhere takes an open seat (called by the network layer).</summary>
    public bool SeatRemote(int seat, string peerId, string name)
    {
        if (seat < 0 || seat >= MaxSeats || !_seats[seat].Owner.IsOpen)
        {
            return false;
        }

        _seats[seat].Owner = SeatOwner.Remote(peerId, name);
        _seats[seat].Ready = false;
        return true;
    }

    /// <summary>Frees a seat (a guest left, or a remote player went). The account seat stays.</summary>
    public void Release(int seat)
    {
        if (seat < 0 || seat >= MaxSeats || (seat == AccountSeat && !Watching))
        {
            return;
        }

        _seats[seat].Owner = SeatOwner.Open;
        _seats[seat].Ready = false;
    }

    /// <summary>Back to one player (the main menu): every other seat opens, and every device drives the account seat again.</summary>
    public void Reset()
    {
        if (Watching)
        {
            Play(InputDevices.Keyboard);
        }

        for (var i = 0; i < _seats.Length; i++)
        {
            Release(i);
            _seats[i].Ready = false;
        }
    }

    /// <summary>Every taken seat is ready to start.</summary>
    public bool AllReady => Occupied.All(s => s.Ready);

    /// <summary>
    /// Records an input's fret change in <paramref name="heldByDevice"/> and returns the seat it's for
    /// (-1: nobody's), with the frets that seat holds across their devices right after it.
    /// </summary>
    public int Route(PlayInput input, Dictionary<int, bool[]> heldByDevice, out bool[] held)
    {
        if (input.Kind is PlayInputKind.FretDown or PlayInputKind.FretUp && input.Lane is >= 0 and < Seat.LaneCount)
        {
            if (!heldByDevice.TryGetValue(input.Device, out var frets))
            {
                heldByDevice[input.Device] = frets = new bool[Seat.LaneCount];
            }

            frets[input.Lane] = input.Kind == PlayInputKind.FretDown;
        }

        var seat = SeatOf(input.Device);
        held = seat < 0 ? new bool[Seat.LaneCount] : HeldFor(seat, heldByDevice);
        return seat;
    }

    /// <summary>The frets a seat holds: any of their devices holding each lane.</summary>
    public bool[] HeldFor(int seat, IReadOnlyDictionary<int, bool[]> heldByDevice)
    {
        var held = new bool[Seat.LaneCount];
        foreach (var (device, frets) in heldByDevice)
        {
            if (SeatOf(device) != seat)
            {
                continue;
            }

            for (var i = 0; i < held.Length && i < frets.Length; i++)
            {
                held[i] |= frets[i];
            }
        }

        return held;
    }

    /// <summary>
    /// What a seat can play: alone on this PC, whatever any device here drives (the keyboard is always
    /// here); with several, what their own device drives. A remote seat's PC decides for itself.
    /// </summary>
    /// <param name="connected">The devices on this PC besides the keyboard.</param>
    /// <param name="drives">What a device drives (<see cref="InputDevices.Drives"/>, with the joypad's name).</param>
    public PartInputs DrivesFor(int seat, IEnumerable<int> connected, Func<int, PartInputs> drives)
    {
        var owner = _seats[seat].Owner;
        if (owner.IsRemote)
        {
            return PartInputs.All;
        }

        if (!owner.IsLocal)
        {
            return PartInputs.None;
        }

        if (!SharedDevices)
        {
            return drives(owner.Device);
        }

        var all = drives(InputDevices.Keyboard);
        foreach (var device in connected)
        {
            all |= drives(device);
        }

        return all;
    }

    /// <summary>
    /// Whether a seat may pick an instrument: any part the game plays, on any device. Frets and pads stand in
    /// for each other (a guitar's frets tap drums, a kit's pads play five lanes, the keyboard does both), so
    /// nobody is ever locked out of one; only a voice part needs a voice (<see cref="VoiceAvailable"/>, or a microphone device).
    /// </summary>
    public bool CanPlay(int seat, Instrument instrument, IEnumerable<int> connected, Func<int, PartInputs> drives)
    {
        var info = Instruments.Info(instrument);
        return info.Playable && (info.Input != PartInput.Voice || VoiceAvailable || DrivesFor(seat, connected, drives).CanDrive(PartInput.Voice));
    }

    /// <summary>
    /// This PC has a voice any seat can sing with: a microphone input, or the virtual singer (Settings →
    /// MICROPHONE). It isn't anyone's device, so it doesn't decide where a seat starts (<see cref="Suits"/>).
    /// </summary>
    public bool VoiceAvailable { get; set; }

    /// <summary>
    /// Whether an instrument suits the seat's devices, for what part select offers first: a drum kit starts on
    /// drums, a guitar on a five-lane part. Never a lock (<see cref="CanPlay"/>).
    /// </summary>
    public bool Suits(int seat, Instrument instrument, IEnumerable<int> connected, Func<int, PartInputs> drives) =>
        DrivesFor(seat, connected, drives).CanDrive(Instruments.Info(instrument).Input);
}
