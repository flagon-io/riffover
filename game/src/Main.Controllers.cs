using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Game;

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

    /// <summary>Guitars that show up as two devices, so each plays as one.</summary>
    private readonly DeviceTwins _twins = new();
    private HashSet<int> _padIds = new();

    private void InitTwins()
    {
        _twins.Found += (device, main) =>
        {
            GD.Print($"[devices] {device} repeats {main}: one controller seen twice, so {device} is ignored");
            _lobby.Move(device, main);
        };
        _twins.Undone += (device, main) => GD.Print($"[devices] {device} and {main} are two controllers after all");
    }

    /// <summary>
    /// A press or move from a device that only repeats another one. In a song with several players here a pair is never
    /// made (two people strum together all the time), only kept.
    /// </summary>
    private bool RepeatsAnotherDevice(InputEvent e, double now) => e switch
    {
        InputEventJoypadButton b => _twins.Repeats(b.Device, (int)b.ButtonIndex, b.Pressed, now, canLearn: IsMenuPhase || _lobby.SharedDevices),
        InputEventJoypadMotion m => _twins.Ignored(m.Device),
        _ => false,
    };

    /// <summary>
    /// When controllers come or go: forget pairs that are gone, and log each joypad Godot sees with its USB ids, so a
    /// player's log tells which guitar is which device (the Xbox One guitars log their own).
    /// </summary>
    private void TrackPadIds()
    {
        var joypads = Input.GetConnectedJoypads();
        var ids = joypads.Concat(Enumerable.Range(InputDevices.FirstXboxOne, _guitars.Connected.Count)).ToHashSet();
        if (ids.SetEquals(_padIds))
        {
            return;
        }

        foreach (var id in joypads.Where(id => !_padIds.Contains(id)))
        {
            var info = Input.GetJoyInfo(id);
            string Hex(string key) => info.TryGetValue(key, out var v) ? $"{v.AsInt32():X4}" : "?";
            GD.Print($"[devices] {id}: {Input.GetJoyName(id)} {Hex("vendor_id")}:{Hex("product_id")}{(info.TryGetValue("xinput_index", out var x) ? $" XInput {x}" : "")}");
            MapInstrument(id, info);
        }

        foreach (var gone in _padKinds.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            _padKinds.Remove(gone);
        }

        _padIds = ids;
        if (!SmokeOn) // its controllers aren't plugged in
        {
            _twins.Keep(ids);
        }
    }

    /// <summary>The joypads that are guitars and drum kits for other consoles (<see cref="InstrumentPad"/>).</summary>
    private readonly Dictionary<int, InstrumentPad> _padKinds = new();

    private void MapInstrument(int id, Godot.Collections.Dictionary info)
    {
        int Number(string key) => info.TryGetValue(key, out var v) ? v.AsInt32() : 0;
        _padKinds.Remove(id);
        var guid = Input.GetJoyGuid(id);
        if (InstrumentPad.Find(Number("vendor_id"), Number("product_id"), InstrumentPad.VersionOf(guid)) is not { } kind)
        {
            return;
        }

        _padKinds[id] = kind;
        if (!Input.IsJoyKnown(id))
        {
            Input.AddJoyMapping(kind.Mapping(guid), updateExisting: true);
            GD.Print($"[devices] {id} is a {kind.Name}: mapped like one for Xbox 360");
        }
    }

    /// <summary>A joypad's name: what it is, for the ones known by their USB ids, whose own names can mislead (some drum kits call themselves "Guitar Hero").</summary>
    private string PadName(int id) => _padKinds.TryGetValue(id, out var kind) ? kind.Name : Input.GetJoyName(id);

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
        TrackPadIds();
        var guitars = _guitars.Connected.ToList();
        var names = new List<string>(guitars);
        names.AddRange(_midiInputs.Where(n => !names.Contains(n, StringComparer.OrdinalIgnoreCase)));
        foreach (var id in Input.GetConnectedJoypads())
        {
            var name = PadName(id);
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
