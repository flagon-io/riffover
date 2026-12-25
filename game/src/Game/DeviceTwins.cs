using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Game;

/// <summary>
/// One guitar that shows up as two devices. It happens when both Godot and Windows.Gaming.Input read it
/// (<see cref="XboxOneGuitars"/>), or when a USB adapter shows up twice. Every press then arrives twice: a strum counts
/// twice, and Green in the band lobby seats the same person as two players.
/// <para>
/// No list of models could cover that, so twins are told by what they do: two devices that press the same button within
/// <see cref="Window"/> and let go of it together are one guitar. From then on only the lower-numbered one (Godot's,
/// which carries the whammy and tilt) is listened to. Two people can do that by accident too, so a pair is only learned
/// while it can do no harm (<c>canLearn</c>: in menus, or with one player here), and it's undone as soon as the ignored
/// device presses <see cref="UndoAfter"/> buttons in a row on its own. Free of Godot, so it's unit tested.
/// </para>
/// </summary>
public sealed class DeviceTwins
{
    /// <summary>How far apart the same press may arrive from the two devices, in seconds. People are rarely this close.</summary>
    public const double Window = 0.03;

    public const int UndoAfter = 2;

    /// <summary>Each device's last press and last release of each button.</summary>
    private readonly Dictionary<(int Device, int Button, bool Pressed), double> _last = new();

    /// <summary>Pairs whose press of a button matched: twins if the release does too.</summary>
    private readonly Dictionary<(int Low, int High, int Button), double> _candidates = new();

    private readonly Dictionary<int, int> _twinOf = new();

    /// <summary>Presses of an ignored device its twin hasn't made yet, and how many in a row it never did.</summary>
    private readonly Dictionary<int, List<(int Button, double At)>> _unmatched = new();
    private readonly Dictionary<int, int> _alone = new();

    /// <summary>A pair was found: the device to ignore, and the one to listen to (which takes over its seat).</summary>
    public event Action<int, int>? Found;

    /// <summary>A pair turned out to be two controllers after all.</summary>
    public event Action<int, int>? Undone;

    /// <summary>The device this one repeats, or itself.</summary>
    public int Of(int device) => _twinOf.GetValueOrDefault(device, device);

    public bool Ignored(int device) => _twinOf.ContainsKey(device);

    /// <summary>A button went down or up. True when it only repeats another device's and should be dropped.</summary>
    public bool Repeats(int device, int button, bool pressed, double now, bool canLearn)
    {
        _last[(device, button, pressed)] = now;
        foreach (var twin in _twinOf.Where(t => t.Value == device).Select(t => t.Key))
        {
            if (pressed && _unmatched.TryGetValue(twin, out var waiting) && waiting.RemoveAll(w => w.Button == button && now - w.At <= Window) > 0)
            {
                _alone[twin] = 0;
            }
        }

        if (_twinOf.TryGetValue(device, out var main))
        {
            return !pressed || StillTwin(device, main, button, now);
        }

        if (!canLearn)
        {
            _candidates.Clear();
            return false;
        }

        var other = _last.Where(l => l.Key.Device != device && !Ignored(l.Key.Device) && l.Key.Button == button && l.Key.Pressed == pressed && now - l.Value is >= 0 and <= Window)
            .OrderByDescending(l => l.Value).Select(l => (int?)l.Key.Device).FirstOrDefault();
        if (other is not { } o)
        {
            return false;
        }

        var pair = (Math.Min(device, o), Math.Max(device, o), button);
        if (pressed)
        {
            _candidates[pair] = now;
            return true;
        }

        if (_candidates.Remove(pair))
        {
            var (low, high, _) = pair;
            _twinOf[high] = low;
            _unmatched[high] = new();
            _alone[high] = 0;
            Found?.Invoke(high, low);
        }

        return true;
    }

    /// <summary>An ignored device pressed something: still a repeat, unless it keeps pressing what its twin doesn't.</summary>
    private bool StillTwin(int device, int main, int button, double now)
    {
        var waiting = _unmatched[device];
        _alone[device] += waiting.RemoveAll(w => now - w.At > Window);
        if (_alone[device] >= UndoAfter)
        {
            _twinOf.Remove(device);
            _unmatched.Remove(device);
            _alone.Remove(device);
            Undone?.Invoke(device, main);
            return false;
        }

        if (_last.TryGetValue((main, button, true), out var at) && now - at <= Window)
        {
            _alone[device] = 0;
        }
        else
        {
            waiting.Add((button, now)); // the twin's own press may still be on its way
        }

        return true;
    }

    /// <summary>Forget every device that isn't connected any more: its number may be another controller's next time.</summary>
    public void Keep(IReadOnlyCollection<int> connected)
    {
        foreach (var (device, main) in _twinOf.Where(t => !connected.Contains(t.Key) || !connected.Contains(t.Value)).ToList())
        {
            _twinOf.Remove(device);
            _unmatched.Remove(device);
            _alone.Remove(device);
        }
    }
}
