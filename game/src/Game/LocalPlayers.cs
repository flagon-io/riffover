using System;
using System.Collections.Generic;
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
public readonly record struct PlayInput(PlayInputKind Kind, int Lane, double LocalTime, bool FromGuitar, int Device = InputDevices.Keyboard);

/// <summary>
/// Device ids for local play. The keyboard is one device; every joypad Godot sees keeps its own
/// id (0 and up); Xbox One/Series guitars read through Windows.Gaming.Input are numbered from
/// <see cref="FirstXboxOne"/>, clear of Godot's.
/// </summary>
public static class InputDevices
{
    public const int Keyboard = -1;
    public const int FirstXboxOne = 64;
}

/// <summary>
/// Who plays with which device. One player is the default and nothing changes for them: every
/// device (the keyboard, any guitar or pad) drives player 1. A second player joins on part select
/// by pressing Green or Start (Enter on the keyboard) on a device other than player 1's; from then on
/// the device player 1 last used is theirs, the joining one is player 2's, and each drives only its
/// own player. Player 2 leaves with Red or Esc on their own device, and is dropped when the game goes
/// back to the main menu. With <see cref="Allowed"/> off (Settings → TWO PLAYERS) no one can join.
/// </summary>
public sealed class LocalPlayers
{
    /// <summary>Settings → TWO PLAYERS: whether a second device may join.</summary>
    public bool Allowed { get; set; } = true;

    /// <summary>The device player 1 used last while alone: theirs once someone joins.</summary>
    public int LastP1Device { get; private set; } = InputDevices.Keyboard;

    /// <summary>Player 1's device while two are playing, else null.</summary>
    public int? P1Device { get; private set; }

    /// <summary>Player 2's device, or null with one player.</summary>
    public int? P2Device { get; private set; }

    public bool TwoPlayers => P2Device != null;

    public int Count => TwoPlayers ? 2 : 1;

    /// <summary>Which player a device drives: 0 or 1, or -1 for a third device while two are playing.</summary>
    public int PlayerFor(int device)
    {
        if (P2Device is not { } p2)
        {
            return 0;
        }

        return device == p2 ? 1 : device == P1Device ? 0 : -1;
    }

    /// <summary>Player 1 used a device (in menus): with one player, it becomes theirs.</summary>
    public void Used(int device)
    {
        if (!TwoPlayers)
        {
            LastP1Device = device;
        }
    }

    /// <summary>Whether a Green/Start/Enter press on this device would make player 2 join.</summary>
    public bool CanJoin(int device) => Allowed && !TwoPlayers && device != LastP1Device;

    public bool Join(int device)
    {
        if (!CanJoin(device))
        {
            return false;
        }

        P1Device = LastP1Device;
        P2Device = device;
        return true;
    }

    /// <summary>Player 2 leaves (only from their own device).</summary>
    public bool Leave(int device)
    {
        if (P2Device != device)
        {
            return false;
        }

        Reset();
        return true;
    }

    /// <summary>Back to one player: every device drives player 1 again.</summary>
    public void Reset()
    {
        P2Device = null;
        P1Device = null;
    }

    /// <summary>
    /// Records an input's fret change in <paramref name="heldByDevice"/> and returns the player it's for
    /// (-1: nobody's), with the frets that player holds across their devices right after it.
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

        var player = PlayerFor(input.Device);
        held = player < 0 ? new bool[Seat.LaneCount] : HeldFor(player, heldByDevice);
        return player;
    }

    /// <summary>The frets a player holds: any of their devices holding each lane.</summary>
    public bool[] HeldFor(int player, IReadOnlyDictionary<int, bool[]> heldByDevice)
    {
        var held = new bool[Seat.LaneCount];
        foreach (var (device, frets) in heldByDevice)
        {
            if (PlayerFor(device) != player)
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
}

/// <summary>Which judge call an input made, so the replay can record the same.</summary>
public enum SeatCall
{
    None,
    Strum,
    TapOpen,
    Tap,
    Frets,
    Held,
}

/// <summary>
/// One player on stage: their part, judge and crowd meter, and how their last input came in
/// (keyboard tap mode only applies to keys). Player 1's judge is Main's own; player 2 gets another.
/// </summary>
public sealed class Seat
{
    public const int LaneCount = 5;

    public Seat(int index, Judge judge, Health health)
    {
        Index = index;
        Judge = judge;
        Health = health;
    }

    public int Index { get; }

    public Judge Judge { get; }

    public Health Health { get; }

    public Part Part { get; set; } = new(Instrument.Guitar, Difficulty.Medium);

    public bool OnDrums => Part.Instrument == Instrument.Drums;

    /// <summary>Their crowd meter emptied with fail on while the other player played on: out for this song.</summary>
    public bool Out { get; set; }

    public bool LastInputWasGuitar { get; private set; }

    /// <summary>Whether a fret press alone counts as a hit: drums, or the keyboard with tap mode on.</summary>
    public bool TapMode(bool keyboardTap) => OnDrums || (!LastInputWasGuitar && keyboardTap);

    /// <summary>Plays one input (at song time <paramref name="t"/>, with these frets held) into the judge.</summary>
    public SeatCall Apply(PlayInput input, double t, bool[] held, bool keyboardTap)
    {
        LastInputWasGuitar = input.FromGuitar;
        var tap = TapMode(keyboardTap);
        switch (input.Kind)
        {
            case PlayInputKind.Strum when !tap:
                Judge.Strum(t, held);
                return SeatCall.Strum;
            case PlayInputKind.Strum when !OnDrums:
                Judge.TapOpen(t); // keyboard tap mode: the strum key plays open notes
                return SeatCall.TapOpen;
            case PlayInputKind.FretDown when tap:
                Judge.Tap(t, input.Lane);
                return SeatCall.Tap;
            case PlayInputKind.FretDown or PlayInputKind.FretUp when !tap:
                Judge.FretsChanged(t, held);
                return SeatCall.Frets;
            case PlayInputKind.FretDown or PlayInputKind.FretUp:
                return SeatCall.Held; // no judge call, but the frets held at the next tap matter
            default:
                return SeatCall.None;
        }
    }
}
