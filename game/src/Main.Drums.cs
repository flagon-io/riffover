using System;
using System.Linq;
using Godot;
using Riffover.Game;

namespace Riffover;

/// <summary>
/// Drum kits. USB-MIDI kits are opened at startup (OS.OpenMidiInputs) and again from Settings → DRUM KITS
/// and on the main menu, so a kit plugged in later is found (not on macOS: see <see cref="MidiReopens"/>); each MIDI input is its own device
/// (<see cref="InputDevices.FirstMidi"/> + its index). Joypad kits are told apart by name. Controls turns
/// their hits into drum lanes (<see cref="DrumPads"/>); here they also drive the menus the Rock Band way:
/// green picks, red backs out, yellow and blue move up and down.
/// </summary>
public partial class Main
{
    private string[] _midiInputs = Array.Empty<string>();

    /// <summary>
    /// On Linux, Godot's MIDI driver calls ALSA through functions only loaded when an ALSA or PulseAudio audio
    /// driver starts: with the Dummy driver (headless, or a PC where no sound works) opening MIDI crashes the game.
    /// </summary>
    private static bool MidiSafe =>
        !OperatingSystem.IsLinux() || AudioServer.GetDriverName() is "ALSA" or "PulseAudio";

    private void InitDrums()
    {
        _controls.IsDrums = IsDrumDevice;
        OpenMidi(announce: false);
    }

    /// <summary>
    /// On macOS Godot's CoreMIDI driver opens once only: after CloseMidiInputs it refuses to open again
    /// ("MIDIDriverCoreMidi cannot be reopened", RIFFOVER-GAME-2) and MIDI stays off. There it's opened at
    /// startup and never closed, and a rescan just reads the list again.
    /// </summary>
    private static bool MidiReopens => !OperatingSystem.IsMacOS();

    private bool _midiOpened;

    /// <summary>(Re)opens every MIDI input. Reopening renumbers them, so it's done only where no guest owns one.</summary>
    private void OpenMidi(bool announce)
    {
        string[] names;
        if (!MidiSafe)
        {
            return;
        }

        try
        {
            if (!_midiOpened)
            {
                OS.OpenMidiInputs();
                _midiOpened = true;
            }
            else if (MidiReopens)
            {
                OS.CloseMidiInputs();
                OS.OpenMidiInputs();
            }

            names = OS.GetConnectedMidiInputs();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[drums] MIDI unavailable: {ex.Message}");
            names = Array.Empty<string>();
        }

        var changed = !names.SequenceEqual(_midiInputs);
        if (changed && names.Length > 0)
        {
            GD.Print($"[drums] MIDI inputs: {string.Join(", ", names)}");
        }

        if (announce && changed)
        {
            foreach (var added in names.Except(_midiInputs))
            {
                Toast("Drum kit connected", Platform.Untested.Connected(added));
            }

            foreach (var gone in _midiInputs.Except(names))
            {
                Toast("Drum kit disconnected", gone);
            }
        }

        _midiInputs = names;
        _controls.MidiInputs = names;
    }

    /// <summary>On the main menu (guests have gone): pick up kits plugged in or pulled out since.</summary>
    private void RescanMidiOnMenu()
    {
        if (_lobby.Seats.Any(s => s.Owner.IsLocal && s.Index > 0 && InputDevices.IsMidi(s.Owner.Device)))
        {
            return;
        }

        OpenMidi(announce: true);
    }

    /// <summary>
    /// A drum kit's hit in a menu, as the guitar input it stands for: green picks (green fret), red backs
    /// out, yellow and blue move up and down (strum). The kick does nothing in menus. Other devices as they are.
    /// </summary>
    private PlayInput? MenuInputOf(PlayInput input)
    {
        if (!input.Pads)
        {
            return input;
        }

        if (input.Kind != PlayInputKind.FretDown)
        {
            return null;
        }

        return input.Lane switch
        {
            DrumPads.Green => input with { Lane = 0 },
            DrumPads.Red => input with { Lane = 1 },
            DrumPads.Yellow => input with { Kind = PlayInputKind.Strum, Lane = -1 },
            DrumPads.Blue => input with { Kind = PlayInputKind.Strum, Lane = 1 },
            _ => null,
        };
    }

    /// <summary>Settings → DRUM KITS: what's found, and a rescan.</summary>
    private string DrumKitsValue() => _midiInputs.Length switch
    {
        0 => "NONE FOUND",
        1 => "1 MIDI KIT",
        var n => $"{n} MIDI KITS",
    };

    private static string LookAgain => MidiReopens
        ? "press Enter to look again"
        : "restart Riffover to find it (macOS only looks at startup)";

    private string DrumKitsHint() => _midiInputs.Length == 0
        ? $"Plug a USB-MIDI drum kit in and {LookAgain}. Joypad drum kits work without this. {Platform.Untested.DrumKits}"
        : $"{string.Join(", ", _midiInputs)}. To add another, plug it in and {LookAgain}. {Platform.Untested.DrumKits}";

    private void RescanDrumKits()
    {
        OpenMidi(announce: true);
        if (_midiInputs.Length == 0)
        {
            Toast("No MIDI drum kit found", MidiReopens
                ? "Check it's plugged in by USB and switched on, then try again."
                : "Check it's plugged in by USB and switched on, then restart Riffover.");
        }
    }
}
