using System;
using System.Collections.Generic;
using Godot;

namespace Riffover.Game;

/// <summary>
/// Turns raw keyboard/joypad events into fret and strum inputs, timestamped on arrival so
/// judging isn't quantized to the frame rate. Also runs the guitar binding wizard.
///
/// Keyboard: A S D F G = frets, Enter / Space / Up / Down = strum.
/// Drums (<see cref="DrumMode"/>): Space = kick (lane 0), D F J K = the four pads (lanes 1-4).
/// Each input carries its device (<see cref="InputDevices"/>), and frets are held per device, so two
/// players on two devices never share a fret (see <see cref="Lobby"/>).
/// Drum kits: a USB-MIDI kit's note-ons (each MIDI input is device <see cref="InputDevices.FirstMidi"/> + its
/// index) and a joypad kit's buttons (<see cref="IsDrums"/>, Settings.Drums) arrive as drum lanes, kick 0 and
/// pads 1-4 (<see cref="DrumPads"/>), every hit a press and release at the same instant, marked as pads.
/// </summary>
public sealed class Controls
{
    public const int LaneCount = 5;
    private const float AxisThreshold = 0.6f;

    private static readonly Key[] FretKeys = { Key.A, Key.S, Key.D, Key.F, Key.G };
    private static readonly Key[] StrumKeys = { Key.Enter, Key.KpEnter, Key.Up, Key.Down, Key.Space };
    private static readonly Key[] DrumKeys = { Key.Space, Key.D, Key.F, Key.J, Key.K };

    /// <summary>The player is on drums: keys are kick and pads, every press is a hit.</summary>
    public bool DrumMode { get; set; }

    private readonly Settings _settings;
    private readonly bool[] _keyHeld = new bool[LaneCount];
    private readonly Dictionary<int, bool[]> _padHeld = new(); // by device
    private readonly Dictionary<(int Device, int Key), bool> _axisActive = new();
    private readonly Queue<PlayInput> _queue = new();
    private readonly DrumPads.Debounce _debounce = new();

    /// <summary>Whether a device is a drum kit (MIDI kits always; a joypad or Xbox One controller that says so). Main sets it.</summary>
    public Func<int, bool> IsDrums { get; set; } = InputDevices.IsMidi;

    /// <summary>The names of the open MIDI inputs, by index (OS.GetConnectedMidiInputs); Main sets it when it opens them.</summary>
    public IReadOnlyList<string> MidiInputs { get; set; } = Array.Empty<string>();

    /// <summary>The name of a MIDI device, for its saved pad mapping.</summary>
    public string MidiName(int device) =>
        device - InputDevices.FirstMidi is var i && i >= 0 && i < MidiInputs.Count ? MidiInputs[i] : $"MIDI input {device - InputDevices.FirstMidi + 1}";

    /// <summary>The time of the last hit from a drum kit (MIDI or joypad), for the controller pill.</summary>
    public double LastDrumHitAt { get; private set; } = -100;

    // Drum binding: a MIDI kit's hit-each-pad flow, or a joypad kit's five pads.
    private bool _drumBind;
    private int _drumBindDevice = int.MinValue;
    private DrumPads.PadWizard? _padWizard;

    // Binding wizard state: steps 0-4 are frets, 5-6 are strum down/up.
    private int _bindStep = -1;
    private readonly List<JoyBinding> _pendingFrets = new();
    private readonly List<JoyBinding> _pendingStrum = new();
    private double _bindCooldownUntil;

    public Controls(Settings settings)
    {
        _settings = settings;
    }

    /// <summary>True when the most recent gameplay input came from a joypad.</summary>
    public bool LastInputWasGuitar { get; set; } // set from outside only by the screenshots

    /// <summary>Whether a fret press alone counts as a hit (keyboard tap mode).</summary>
    public bool TapMode => DrumMode || (!LastInputWasGuitar && _settings.KeyboardTapMode);

    public bool IsBinding => _bindStep >= 0;

    /// <summary>Binding drums (BIND DRUMS) rather than a guitar.</summary>
    public bool IsBindingDrums => IsBinding && _drumBind;

    /// <summary>The lane being bound right now (a fret, or a drum lane when <see cref="IsBindingDrums"/>), or -1.</summary>
    public int BindingLane => _drumBind
        ? _padWizard?.Lane ?? (_bindStep is >= 0 and < LaneCount ? _bindStep : -1)
        : _bindStep is >= 0 and < LaneCount ? _bindStep : -1;

    public string BindingPrompt => _drumBind
        ? _padWizard != null ? _padWizard.Prompt
        : _bindStep == 0 ? "Hit the KICK PEDAL on your drums"
        : _bindStep is > 0 and < LaneCount ? $"Hit the {DrumPads.LaneNames[_bindStep]} pad"
        : ""
        : _bindStep switch
        {
            >= 0 and < LaneCount => $"Press the {LaneNames[_bindStep]} fret on your guitar",
            LaneCount => "Strum DOWN",
            LaneCount + 1 => "Strum UP (or strum down again to skip)",
            _ => "",
        };

    /// <summary>The line under the prompt.</summary>
    public string BindingHint => !_drumBind ? "Esc cancels."
        : _padWizard != null ? $"{MidiName(_drumBindDevice)}. Enter skips a drum your kit doesn't have. Esc cancels."
        : "A USB-MIDI kit or a drum controller. Esc cancels.";

    public static readonly string[] LaneNames = { "GREEN", "RED", "YELLOW", "BLUE", "ORANGE" };

    /// <summary>The device of the most recent gameplay input.</summary>
    public int LastDevice { get; private set; } = InputDevices.Keyboard;

    public bool IsHeld(int lane)
    {
        if (_keyHeld[lane])
        {
            return true;
        }

        foreach (var pad in _padHeld.Values)
        {
            if (pad[lane])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The frets held on every device.</summary>
    public bool[] HeldSnapshot()
    {
        var held = new bool[LaneCount];
        for (var i = 0; i < LaneCount; i++)
        {
            held[i] = IsHeld(i);
        }

        return held;
    }

    /// <summary>The frets held on the devices <paramref name="include"/> picks (one player's).</summary>
    public bool[] HeldSnapshot(Func<int, bool> include)
    {
        var held = new bool[LaneCount];
        foreach (var (device, frets) in HeldByDevice())
        {
            if (!include(device))
            {
                continue;
            }

            for (var i = 0; i < LaneCount; i++)
            {
                held[i] |= frets[i];
            }
        }

        return held;
    }

    private Dictionary<int, bool[]> HeldByDevice()
    {
        var all = new Dictionary<int, bool[]> { [InputDevices.Keyboard] = (bool[])_keyHeld.Clone() };
        foreach (var (device, frets) in _padHeld)
        {
            all[device] = (bool[])frets.Clone();
        }

        return all;
    }

    public bool TryDequeue(out PlayInput input) => _queue.TryDequeue(out input);

    /// <summary>
    /// The frets held just before the oldest queued input, so the judge can replay the queue in
    /// order and see the frets as they were at each strum, not as they are when it catches up.
    /// </summary>
    public Dictionary<int, bool[]> HeldBeforeQueue()
    {
        var held = HeldByDevice();
        var queued = _queue.ToArray();
        for (var q = queued.Length - 1; q >= 0; q--)
        {
            var e = queued[q];
            if (e.Kind is PlayInputKind.FretDown or PlayInputKind.FretUp && e.Lane is >= 0 and < LaneCount)
            {
                if (!held.TryGetValue(e.Device, out var frets))
                {
                    held[e.Device] = frets = new bool[LaneCount];
                }

                frets[e.Lane] = e.Kind == PlayInputKind.FretUp;
            }
        }

        return held;
    }

    public void ClearQueue() => _queue.Clear();

    public void BeginBinding() => BeginBinding(drums: false);

    /// <summary>Starts the binding wizard: a guitar's frets and strum, or a drum kit's pads (<paramref name="drums"/>).</summary>
    public void BeginBinding(bool drums)
    {
        _drumBind = drums;
        BindingCancelled = false;
        _drumBindDevice = int.MinValue;
        _padWizard = null;
        _bindStep = 0;
        _pendingFrets.Clear();
        _pendingStrum.Clear();
        _bindCooldownUntil = 0;
    }

    /// <summary>The last binding was called off with Esc, so nothing changed.</summary>
    public bool BindingCancelled { get; private set; }

    public void CancelBinding()
    {
        _bindStep = -1;
        BindingCancelled = true;
    }

    /// <summary>Feed every InputEvent here. Returns true if the event was consumed.</summary>
    public bool Handle(InputEvent e, double localNow)
    {
        if (IsBinding)
        {
            return HandleBinding(e, localNow);
        }

        switch (e)
        {
            case InputEventKey key when !key.Echo:
                return HandleKey(key, localNow);
            case InputEventJoypadButton button:
                return HandlePad(JoyBinding.Button((int)button.ButtonIndex), button.Pressed, localNow, button.Device);
            case InputEventJoypadMotion motion:
                return HandleAxis(motion, localNow);
            case InputEventMidi midi:
                return HandleMidi(midi, localNow);
            default:
                return false;
        }
    }

    /// <summary>A MIDI note-on (velocity above 0) from a drum kit: the lane its pad plays, as one hit.</summary>
    private bool HandleMidi(InputEventMidi midi, double t)
    {
        if (midi.Message != MidiMessage.NoteOn || midi.Velocity <= 0)
        {
            return midi.Message is MidiMessage.NoteOff or MidiMessage.NoteOn; // note-offs (and velocity 0) mean nothing to a drum
        }

        var device = InputDevices.FirstMidi + Math.Max(0, midi.Device);
        _settings.DrumKits.TryGetValue(MidiName(device), out var kit);
        var lane = DrumPads.LaneOf(midi.Pitch, kit);
        return lane < 0 || DrumHit(device, lane, t);
    }

    /// <summary>One drum hit: pressed and released at once (a pad has nothing to hold), unless it's chatter.</summary>
    private bool DrumHit(int device, int lane, double t)
    {
        if (!_debounce.Accept(device, lane, t))
        {
            return true;
        }

        LastInputWasGuitar = true;
        LastDevice = device;
        LastDrumHitAt = t;
        _queue.Enqueue(new PlayInput(PlayInputKind.FretDown, lane, t, true, device, Pads: true));
        _queue.Enqueue(new PlayInput(PlayInputKind.FretUp, lane, t, true, device, Pads: true));
        return true;
    }

    private bool HandleKey(InputEventKey key, double t)
    {
        var lane = Array.IndexOf(DrumMode ? DrumKeys : FretKeys, key.PhysicalKeycode);
        if (lane >= 0)
        {
            if (_keyHeld[lane] == key.Pressed)
            {
                return true;
            }

            _keyHeld[lane] = key.Pressed;
            LastInputWasGuitar = false;
            LastDevice = InputDevices.Keyboard;
            _queue.Enqueue(new PlayInput(key.Pressed ? PlayInputKind.FretDown : PlayInputKind.FretUp, lane, t, false, InputDevices.Keyboard));
            return true;
        }

        if (!DrumMode && key.Pressed && Array.IndexOf(StrumKeys, key.PhysicalKeycode) >= 0)
        {
            LastInputWasGuitar = false;
            LastDevice = InputDevices.Keyboard;
            var dir = key.PhysicalKeycode switch { Key.Up => -1, Key.Down => 1, _ => 0 };
            _queue.Enqueue(new PlayInput(PlayInputKind.Strum, dir, t, false, InputDevices.Keyboard));
            return true;
        }

        return false;
    }

    private bool HandlePad(JoyBinding input, bool pressed, double t, int device)
    {
        if (IsDrums(device))
        {
            var pads = _settings.Drums.Pads;
            for (var lane = 0; lane < LaneCount && lane < pads.Count; lane++)
            {
                if (Matches(pads[lane], input))
                {
                    return !pressed || DrumHit(device, lane, t);
                }
            }

            return false;
        }

        var bindings = _settings.Guitar;
        if (!_padHeld.TryGetValue(device, out var padHeld))
        {
            _padHeld[device] = padHeld = new bool[LaneCount];
        }

        for (var lane = 0; lane < LaneCount && lane < bindings.Frets.Count; lane++)
        {
            if (!Matches(bindings.Frets[lane], input))
            {
                continue;
            }

            if (padHeld[lane] != pressed)
            {
                padHeld[lane] = pressed;
                LastInputWasGuitar = true;
                LastDevice = device;
                _queue.Enqueue(new PlayInput(pressed ? PlayInputKind.FretDown : PlayInputKind.FretUp, lane, t, true, device));
            }

            return true;
        }

        for (var i = 0; i < bindings.Strum.Count; i++)
        {
            var strum = bindings.Strum[i];
            if (Matches(strum, input))
            {
                var dir = StrumDirection(strum, i);
                if (pressed)
                {
                    LastInputWasGuitar = true;
                    LastDevice = device;
                    _queue.Enqueue(new PlayInput(PlayInputKind.Strum, dir, t, true, device));
                    _strumHeld = dir;
                    StrumDevice = device;
                    _strumRepeatAt = double.NaN; // set on the next StrumRepeat call, in its clock
                }
                else if (_strumHeld == dir)
                {
                    _strumHeld = 0;
                }

                return true;
            }
        }

        return false;
    }

    /// <summary>Menus: holding the strum bar repeats, like holding an arrow key.</summary>
    public const double StrumRepeatDelay = 0.38, StrumRepeatEvery = 0.075;

    private int _strumHeld;

    /// <summary>The device whose strum bar is held (for menu repeat on part select, with two players).</summary>
    public int StrumDevice { get; private set; } = InputDevices.Keyboard;
    private double _strumRepeatAt = double.NaN;
    private double _strumHeldSince = double.NaN;

    /// <summary>How long the strum bar has been held, in <see cref="StrumRepeat"/>'s clock (0 when it isn't).</summary>
    public double StrumHeldFor(double now) => _strumHeld == 0 || double.IsNaN(_strumHeldSince) ? 0 : now - _strumHeldSince;

    /// <summary>
    /// The strum direction to step again now (-1 up, +1 down), or 0: after the bar's been held
    /// <see cref="StrumRepeatDelay"/>, every <see cref="StrumRepeatEvery"/>. Call it each frame in menus.
    /// </summary>
    public int StrumRepeat(double now)
    {
        if (_strumHeld == 0)
        {
            return 0;
        }

        if (double.IsNaN(_strumRepeatAt))
        {
            _strumRepeatAt = now + StrumRepeatDelay;
            _strumHeldSince = now;
            return 0;
        }

        if (now < _strumRepeatAt)
        {
            return 0;
        }

        // A long frame repeats once, not in a burst.
        _strumRepeatAt = Math.Max(_strumRepeatAt + StrumRepeatEvery, now);
        return _strumHeld;
    }

    private bool HandleAxis(InputEventJoypadMotion motion, double t)
    {
        var axis = (int)motion.Axis;
        var consumed = false;

        // Treat each axis direction as a virtual button so axis-based strum bars and frets work.
        foreach (var sign in new[] { 1, -1 })
        {
            var key = (motion.Device, axis * 2 + (sign > 0 ? 0 : 1));
            var active = motion.AxisValue * sign > AxisThreshold;
            _axisActive.TryGetValue(key, out var wasActive);
            if (active == wasActive)
            {
                continue;
            }

            _axisActive[key] = active;
            consumed |= HandlePad(JoyBinding.Axis(axis, sign), active, t, motion.Device);
        }

        return consumed;
    }

    /// <summary>-1 up, +1 down. The d-pad says so; wizard bindings are recorded down first, then up.</summary>
    private static int StrumDirection(JoyBinding b, int index)
    {
        if (b.Kind == BindingKind.Button && b.Index == (int)JoyButton.DpadUp)
        {
            return -1;
        }

        if (b.Kind == BindingKind.Button && b.Index == (int)JoyButton.DpadDown)
        {
            return 1;
        }

        return index == 0 ? 1 : -1;
    }

    private static bool Matches(JoyBinding binding, JoyBinding input) =>
        binding.Kind == input.Kind && binding.Index == input.Index && (binding.Kind == BindingKind.Button || binding.Sign == input.Sign);

    private bool HandleBinding(InputEvent e, double t)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            CancelBinding();
            return true;
        }

        if (_drumBind)
        {
            return HandleDrumBinding(e, t);
        }

        if (t < _bindCooldownUntil)
        {
            return true;
        }

        JoyBinding? captured = e switch
        {
            InputEventJoypadButton { Pressed: true } b => JoyBinding.Button((int)b.ButtonIndex),
            InputEventJoypadMotion m when Math.Abs(m.AxisValue) > 0.8f =>
                JoyBinding.Axis((int)m.Axis, m.AxisValue > 0 ? 1 : -1),
            _ => null,
        };

        if (captured == null)
        {
            return e is InputEventJoypadButton or InputEventJoypadMotion;
        }

        // Debounce so one press doesn't fill two steps (axes in particular chatter).
        _bindCooldownUntil = t + 0.25;

        if (_bindStep < LaneCount)
        {
            _pendingFrets.Add(captured);
        }
        else if (_bindStep == LaneCount)
        {
            _pendingStrum.Add(captured);
        }
        else
        {
            if (!Matches(_pendingStrum[0], captured))
            {
                _pendingStrum.Add(captured);
            }
        }

        _bindStep++;
        if (_bindStep > LaneCount + 1)
        {
            _settings.Guitar.Frets = new List<JoyBinding>(_pendingFrets);
            _settings.Guitar.Strum = new List<JoyBinding>(_pendingStrum);
            _settings.Save();
            GD.Print($"[controls] bound frets: {string.Join(", ", _pendingFrets)}; strum: {string.Join(", ", _pendingStrum)}");
            _bindStep = -1;
        }

        return true;
    }

    /// <summary>
    /// BIND DRUMS: the first input says which kind of kit it is. A MIDI kit runs the hit-each-pad flow
    /// (<see cref="DrumPads.PadWizard"/>, saved for that kit's name); a joypad kit binds its kick and four
    /// pads to buttons (Settings.Drums).
    /// </summary>
    private bool HandleDrumBinding(InputEvent e, double t)
    {
        if (e is InputEventMidi { Message: MidiMessage.NoteOn, Velocity: > 0 } midi)
        {
            var device = InputDevices.FirstMidi + Math.Max(0, midi.Device);
            if (_padWizard == null && _drumBindDevice == int.MinValue)
            {
                _padWizard = new DrumPads.PadWizard();
                _drumBindDevice = device;
            }

            if (_padWizard == null || device != _drumBindDevice || !_padWizard.Hit(midi.Pitch))
            {
                return true;
            }

            FinishPadWizard();
            return true;
        }

        if (_padWizard != null)
        {
            if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter })
            {
                _padWizard.Skip();
                FinishPadWizard();
            }

            return e is InputEventKey or InputEventMidi;
        }

        if (t < _bindCooldownUntil)
        {
            return true;
        }

        JoyBinding? captured = e switch
        {
            InputEventJoypadButton { Pressed: true } b => JoyBinding.Button((int)b.ButtonIndex),
            InputEventJoypadMotion m when Math.Abs(m.AxisValue) > 0.8f => JoyBinding.Axis((int)m.Axis, m.AxisValue > 0 ? 1 : -1),
            _ => null,
        };

        if (captured == null || (_drumBindDevice != int.MinValue && e.Device != _drumBindDevice))
        {
            return e is InputEventJoypadButton or InputEventJoypadMotion or InputEventMidi;
        }

        _drumBindDevice = e.Device;
        _bindCooldownUntil = t + 0.2;
        _pendingFrets.Add(captured);
        _bindStep++;
        if (_bindStep >= LaneCount)
        {
            _settings.Drums.Pads = new List<JoyBinding>(_pendingFrets);
            _settings.Save();
            GD.Print($"[controls] bound drum pads: {string.Join(", ", _pendingFrets)}");
            _bindStep = -1;
        }

        return true;
    }

    private void FinishPadWizard()
    {
        if (_padWizard is not { Done: true } wizard)
        {
            return;
        }

        var name = MidiName(_drumBindDevice);
        _settings.DrumKits[name] = new Dictionary<int, int>(wizard.Map);
        _settings.Save();
        GD.Print($"[controls] mapped drum kit '{name}': {string.Join(", ", wizard.Map)}");
        _bindStep = -1;
    }
}
