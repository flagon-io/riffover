using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Godot;

namespace Riffover.Game;

/// <summary>A button change on an Xbox One/Series guitar, with the monotonic time it happened (seconds).</summary>
public readonly record struct GuitarButtonEvent(int Device, JoyButton Button, bool Pressed, double LocalTime);

/// <summary>
/// Xbox One and Series guitars (PDP Riffmaster, CRKD Les Paul for Xbox, Rock Band 4 Xbox guitars) reach
/// Windows through their wireless dongle as GIP devices. Windows exposes them only through
/// Windows.Gaming.Input as a raw game controller, not through XInput, so Godot doesn't see them at all.
///
/// This polls those controllers on its own thread (about once a millisecond, timestamping each change
/// as it happens so judging stays precise) and hands the changes to the main thread, which turns them
/// into the same joypad button events an Xbox 360 guitar produces. Their buttons carry Xbox labels
/// (A/B/Y/X/LB frets, d-pad strum, as measured on a Riffmaster), so Riffover's default guitar layout,
/// the menus and the binding wizard all work unchanged.
///
/// Windows.Gaming.Input only reports input while the game's window has focus, which is when it matters.
/// </summary>
public interface IXboxOneGuitars : IDisposable
{
    /// <summary>Names of the guitars being read, for the debug line.</summary>
    IReadOnlyList<string> Connected { get; }

    /// <summary>Whether a guitar with this vendor and product id is being read.</summary>
    bool Has(ushort vendorId, ushort productId);

    /// <summary>
    /// Whether the controller read as <paramref name="device"/> calls itself a drum kit (Windows' name for it
    /// says "drum"). Untested: no Xbox One or Series drum kit has been tried. Its buttons then play drum
    /// lanes through Settings.Drums; if its name doesn't say, BIND DRUMS still maps it.
    /// </summary>
    bool IsDrums(int device);

    void Start();

    bool TryDequeue(out GuitarButtonEvent e);
}

public static class XboxOneGuitarsFactory
{
    /// <summary>
    /// A name for the menu: the model when we know it, otherwise Windows' name, which for these
    /// guitars is usually just "Xbox One Game Controller".
    /// </summary>
    public static string FriendlyNameFor(string displayName, ushort vendorId, ushort productId) => (vendorId, productId) switch
    {
        (0x0E6F, 0x0248) => "PDP Riffmaster",
        (0x0E6F, _) => "PDP guitar",
        _ when string.IsNullOrWhiteSpace(displayName) || displayName.Contains("Game Controller", StringComparison.OrdinalIgnoreCase) => "Xbox guitar",
        _ => displayName.Trim(),
    };

    public static IXboxOneGuitars Create()
    {
#if WINDOWS
        if (Riffover.Platform.Capabilities.XboxOneGuitars)
        {
            return new WgiXboxOneGuitars();
        }
#endif
        return new NullXboxOneGuitars();
    }
}

public sealed class NullXboxOneGuitars : IXboxOneGuitars
{
    public IReadOnlyList<string> Connected => Array.Empty<string>();
    public bool Has(ushort vendorId, ushort productId) => false;
    public bool IsDrums(int device) => false;
    public void Start() { }
    public bool TryDequeue(out GuitarButtonEvent e)
    {
        e = default;
        return false;
    }

    public void Dispose() { }
}

#if WINDOWS
public sealed class WgiXboxOneGuitars : IXboxOneGuitars
{
    /// <summary>Godot numbers its own joypads from 0; these sit well clear of them.</summary>
    private const int FirstDevice = 64;

    private static readonly Dictionary<Windows.Gaming.Input.GameControllerButtonLabel, JoyButton> Map = new()
    {
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxA] = JoyButton.A,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxB] = JoyButton.B,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxX] = JoyButton.X,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxY] = JoyButton.Y,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxLeftBumper] = JoyButton.LeftShoulder,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxRightBumper] = JoyButton.RightShoulder,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxUp] = JoyButton.DpadUp,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxDown] = JoyButton.DpadDown,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxLeft] = JoyButton.DpadLeft,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxRight] = JoyButton.DpadRight,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxMenu] = JoyButton.Start,
        [Windows.Gaming.Input.GameControllerButtonLabel.XboxView] = JoyButton.Back,
    };

    private sealed class Pad
    {
        public required Windows.Gaming.Input.RawGameController Raw;
        public required int Device;
        public required JoyButton?[] Buttons;
        public required bool[] Held;
        public required bool[] Reading;
        public required Windows.Gaming.Input.GameControllerSwitchPosition[] Switches;
        public required double[] Axes;
    }

    private readonly ConcurrentQueue<GuitarButtonEvent> _events = new();
    private readonly object _gate = new();
    private readonly List<Pad> _pads = new();
    private volatile string[] _connected = Array.Empty<string>();
    private volatile (ushort Vid, ushort Pid)[] _ids = Array.Empty<(ushort, ushort)>();
    private Thread? _thread;
    private volatile bool _stop;

    public IReadOnlyList<string> Connected => _connected;

    public bool Has(ushort vendorId, ushort productId) => Array.IndexOf(_ids, (vendorId, productId)) >= 0;

    private volatile bool[] _drums = Array.Empty<bool>();

    public bool IsDrums(int device) => device - FirstDevice is var i && i >= 0 && i < _drums.Length && _drums[i];

    public void Start()
    {
        try
        {
            Windows.Gaming.Input.RawGameController.RawGameControllerAdded += (_, _) => Refresh();
            Windows.Gaming.Input.RawGameController.RawGameControllerRemoved += (_, _) => Refresh();
            Refresh();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[guitars] Windows.Gaming.Input unavailable: {ex.Message}");
            return;
        }

        _thread = new Thread(Poll) { IsBackground = true, Name = "Xbox One guitars", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public bool TryDequeue(out GuitarButtonEvent e) => _events.TryDequeue(out e);

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(200);
    }

    /// <summary>
    /// Take the raw controllers that look like Xbox One-family devices and that nothing else reads:
    /// an XInput pad is also a WGI Gamepad (Godot already sees it), so it's skipped.
    /// </summary>
    private void Refresh()
    {
        var pads = new List<Pad>();
        var names = new List<string>();
        var ids = new List<(ushort, ushort)>();
        var drums = new List<bool>();
        // By index, never foreach: in a game started from Steam its overlay answers with a list of its own, which can't be
        // enumerated ("Specified cast is not valid"), and no guitar was read at all.
        var controllers = Windows.Gaming.Input.RawGameController.RawGameControllers;
        for (var c = 0; c < controllers.Count; c++)
        {
            var raw = controllers[c];
            if (Windows.Gaming.Input.Gamepad.FromGameController(raw) != null)
            {
                continue;
            }

            var buttons = new JoyButton?[raw.ButtonCount];
            var mapped = 0;
            for (var i = 0; i < buttons.Length; i++)
            {
                if (Map.TryGetValue(raw.GetButtonLabel(i), out var b))
                {
                    buttons[i] = b;
                    mapped++;
                }
            }

            // A guitar needs at least the five frets and a strum direction.
            if (mapped < 6)
            {
                continue;
            }

            pads.Add(new Pad
            {
                Raw = raw,
                Device = FirstDevice + pads.Count,
                Buttons = buttons,
                Held = new bool[buttons.Length],
                Reading = new bool[buttons.Length],
                Switches = new Windows.Gaming.Input.GameControllerSwitchPosition[raw.SwitchCount],
                Axes = new double[raw.AxisCount],
            });
            // Every button and its label, so a button that does nothing can be traced (labels vary by model).
            var labels = new List<string>();
            for (var i = 0; i < buttons.Length; i++)
            {
                labels.Add($"{i}:{raw.GetButtonLabel(i)}{(buttons[i] is { } jb ? "=" + jb : "")}");
            }

            GD.Print($"[guitars] {raw.DisplayName} {raw.HardwareVendorId:X4}:{raw.HardwareProductId:X4} buttons {string.Join(" ", labels)}");
            var drum = DrumPads.LooksLikeDrums(raw.DisplayName);
            drums.Add(drum);
            names.Add(drum ? raw.DisplayName.Trim() : XboxOneGuitarsFactory.FriendlyNameFor(raw.DisplayName, raw.HardwareVendorId, raw.HardwareProductId));
            ids.Add((raw.HardwareVendorId, raw.HardwareProductId));
        }

        lock (_gate)
        {
            // Release anything held on a controller that went away, so no fret sticks down.
            foreach (var old in _pads)
            {
                for (var i = 0; i < old.Held.Length; i++)
                {
                    if (old.Held[i] && old.Buttons[i] is { } b)
                    {
                        _events.Enqueue(new GuitarButtonEvent(old.Device, b, false, Now));
                    }
                }
            }

            _pads.Clear();
            _pads.AddRange(pads);
        }

        _connected = names.ToArray();
        _ids = ids.ToArray();
        _drums = drums.ToArray();

        if (names.Count > 0)
        {
            GD.Print($"[guitars] reading through Windows.Gaming.Input: {string.Join(", ", names)}");
        }
    }

    private void Poll()
    {
        while (!_stop)
        {
            lock (_gate)
            {
                foreach (var pad in _pads)
                {
                    try
                    {
                        pad.Raw.GetCurrentReading(pad.Reading, pad.Switches, pad.Axes);
                    }
                    catch (Exception)
                    {
                        continue; // unplugged mid-read; Refresh drops it
                    }

                    var t = Now;
                    for (var i = 0; i < pad.Reading.Length; i++)
                    {
                        if (pad.Reading[i] == pad.Held[i])
                        {
                            continue;
                        }

                        pad.Held[i] = pad.Reading[i];
                        if (pad.Buttons[i] is { } b)
                        {
                            _events.Enqueue(new GuitarButtonEvent(pad.Device, b, pad.Reading[i], t));
                        }
                        else if (pad.Reading[i])
                        {
                            GD.Print($"[guitars] unmapped button {i} ({pad.Raw.GetButtonLabel(i)}) pressed");
                        }
                    }
                }
            }

            Thread.Sleep(1);
        }
    }

    private static double Now => Time.GetTicksUsec() / 1_000_000.0;
}
#endif
