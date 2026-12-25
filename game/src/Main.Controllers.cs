using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Riffover;

/// <summary>
/// Which controllers the game can see, for the menu's controller pill and the connect/disconnect
/// toasts: Xbox One/Series guitars found through Windows.Gaming.Input, plus every joypad Godot
/// sees (Xbox 360 guitars, gamepads, anything bound in the wizard). The pill also lights up when a
/// controller sends input, so "connected" and "working" are both visible from the game.
/// </summary>
public partial class Main
{
    private const double ControllerPollSec = 0.5;
    private const double ControllerActiveSec = 0.35;

    private double _controllersPolledAt = -100;
    private double _padInputAt = -100;
    private List<string> _controllerNames = new();
    private bool _controllerGuitar, _controllerDrums;
    private bool _controllersKnown;

    /// <summary>Called for every input: a pressed button or a pushed axis on any controller counts.</summary>
    private void StampControllerInput(InputEvent e)
    {
        if (e is InputEventJoypadButton { Pressed: true } or InputEventJoypadMotion { AxisValue: > 0.5f or < -0.5f }
            or InputEventMidi { Message: MidiMessage.NoteOn, Velocity: > 0 })
        {
            _padInputAt = Now;
        }
    }

    private void PollControllers(double now)
    {
        if (now - _controllersPolledAt < ControllerPollSec)
        {
            return;
        }

        _controllersPolledAt = now;
        var guitars = _guitars.Connected.ToList();
        var names = new List<string>(guitars);
        names.AddRange(_midiInputs.Where(n => !names.Contains(n, StringComparer.OrdinalIgnoreCase)));
        foreach (var id in Input.GetConnectedJoypads())
        {
            var name = Input.GetJoyName(id);
            name = string.IsNullOrWhiteSpace(name) ? "Controller" : name.Trim();
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                names.Add(name);
            }
        }

        var isGuitar = guitars.Count > 0 || names.Any(LooksLikeGuitar);
        _controllerDrums = !isGuitar && (_midiInputs.Length > 0 || names.Any(Game.DrumPads.LooksLikeDrums));
        if (_controllersKnown)
        {
            foreach (var added in names.Except(_controllerNames))
            {
                if (_midiInputs.Contains(added))
                {
                    continue; // OpenMidi says so
                }

                Toast(LooksLikeGuitar(added) || guitars.Contains(added) ? "Guitar connected"
                    : Game.DrumPads.LooksLikeDrums(added) ? "Drum kit connected" : "Controller connected",
                    Game.DrumPads.LooksLikeDrums(added) && !LooksLikeGuitar(added) && !guitars.Contains(added) ? Platform.Untested.Connected(added) : added);
            }

            foreach (var gone in _controllerNames.Except(names).Where(n => !_midiInputs.Contains(n)))
            {
                Toast("Controller disconnected", names.Count > 0 ? $"{gone}. Still connected: {names[0]}." : $"{gone}. The keyboard still works.");
            }
        }

        _controllerNames = names;
        _controllerGuitar = isGuitar;
        _controllersKnown = true;
    }

    private static bool LooksLikeGuitar(string name) =>
        name.Contains("guitar", StringComparison.OrdinalIgnoreCase)
        || name.Contains("riffmaster", StringComparison.OrdinalIgnoreCase)
        || name.Contains("stratocaster", StringComparison.OrdinalIgnoreCase)
        || name.Contains("les paul", StringComparison.OrdinalIgnoreCase);

    private void BuildControllerStatus(UI.HudModel m, double now)
    {
        var count = _controllerNames.Count;
        m.ControllerConnected = count > 0;
        m.ControllerActive = count > 0 && now - _padInputAt < ControllerActiveSec;
        if (count == 0)
        {
            m.ControllerLine = "NO CONTROLLER  ·  KEYBOARD READY";
            return;
        }

        var kind = _controllerGuitar ? "GUITAR" : _controllerDrums ? "DRUMS" : "CONTROLLER";
        var more = count > 1 ? $" +{count - 1}" : "";
        m.ControllerLine = $"{kind}  ·  {_controllerNames[0].ToUpperInvariant()}{more}";
    }

    /// <summary>
    /// On a gamepad, d-pad left/right change values and switch tabs in menus, like ◀ ▶ on the
    /// keyboard (the guitar mapping usually covers up/down as strum, and yellow/blue for left/right),
    /// and Start leaves the pause menu. Skipped when the binding wizard put a fret or strum there.
    /// </summary>
    private bool HandleMenuPad(InputEvent e)
    {
        // Select deletes the song selected on STUDIO's YOUR CHARTS (or the song whose versions are open), after asking.
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back } && _phase == Phase.Studio && StudioDeleteSelected())
        {
            return true;
        }

        if (e is not InputEventJoypadButton { Pressed: true } pad || FretOrStrumButton(pad.ButtonIndex))
        {
            return false;
        }

        // Start paused the song, so Start goes back to it (or out of a dialog over the pause menu).
        if (pad.ButtonIndex == JoyButton.Start && _phase == Phase.Paused)
        {
            Back();
            return true;
        }

        // Up and down are the strum bar unless the wizard bound the strum elsewhere: a gamepad's d-pad still has to move
        // through menus then. Not on a drum kit (its cymbals press them), nor for another player's controller where that
        // one doesn't steer the menu.
        if (pad.ButtonIndex is JoyButton.DpadUp or JoyButton.DpadDown)
        {
            var guest = _lobby.Multiplayer && (_phase == Phase.Part || BandLobbyOpen) && _lobby.SeatOf(pad.Device) != 0;
            if (IsDrumDevice(pad.Device) || guest)
            {
                return false;
            }

            Nav(pad.ButtonIndex == JoyButton.DpadUp ? -1 : 1);
            return true;
        }

        if (pad.ButtonIndex is not (JoyButton.DpadLeft or JoyButton.DpadRight))
        {
            return false;
        }

        Adjust(pad.ButtonIndex == JoyButton.DpadLeft ? -1 : 1);
        return true;
    }
}
