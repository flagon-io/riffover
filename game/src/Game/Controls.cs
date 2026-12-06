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
/// players on two devices never share a fret (see <see cref="LocalPlayers"/>).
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
    public bool LastInputWasGuitar { get; private set; }

    /// <summary>Whether a fret press alone counts as a hit (keyboard tap mode).</summary>
    public bool TapMode => DrumMode || (!LastInputWasGuitar && _settings.KeyboardTapMode);

    public bool IsBinding => _bindStep >= 0;

    /// <summary>The fret lane being bound right now, or -1 (strum steps, or not binding).</summary>
    public int BindingLane => _bindStep is >= 0 and < LaneCount ? _bindStep : -1;

    public string BindingPrompt => _bindStep switch
    {
        >= 0 and < LaneCount => $"Press the {LaneNames[_bindStep]} fret on your guitar",
        LaneCount => "Strum DOWN",
        LaneCount + 1 => "Strum UP (or strum down again to skip)",
        _ => "",
    };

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

    public void BeginBinding()
    {
        _bindStep = 0;
        _pendingFrets.Clear();
        _pendingStrum.Clear();
        _bindCooldownUntil = 0;
    }

    public void CancelBinding() => _bindStep = -1;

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
            default:
                return false;
        }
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
}
