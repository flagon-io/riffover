using System;
using System.Collections.Generic;

namespace Riffover.Game;

/// <summary>
/// Drum kits: which drum lane a MIDI note or a joypad button plays. Drum lanes are 0 the kick, then the
/// pads 1 red, 2 yellow, 3 blue, 4 green (the drum highway's order, StageScene.Drums.cs). Godot-free and
/// unit tested; Controls feeds it.
///
/// USB-MIDI kits send General MIDI percussion notes (note-on, velocity above 0, on channel 10 usually, but
/// any channel is read). <see cref="GmLane"/> is the default map from those notes to lanes; a kit whose
/// pads send other notes is mapped once with the hit-each-pad flow (<see cref="PadWizard"/>), saved per
/// kit name in Settings.DrumKits. Joypad drum kits (Rock Band and Guitar Hero kits for Xbox 360 and the
/// like) are told apart by name (<see cref="LooksLikeDrums"/>) and use Settings.Drums (a default layout,
/// or the binding wizard's).
/// </summary>
public static class DrumPads
{
    public const int Kick = 0, Red = 1, Yellow = 2, Blue = 3, Green = 4;

    public static readonly string[] LaneNames = { "KICK", "RED", "YELLOW", "BLUE", "GREEN" };

    /// <summary>
    /// The General MIDI percussion notes, by lane. The kick: 35 and 36. Red: the snare (38, 40) and its
    /// side stick (37). Yellow: the hi-hat (42 closed, 44 pedal, 46 open) and the high toms (48, 50).
    /// Blue: the ride (51, 59) and its bell (53), and the mid toms (45, 47). Green: the crashes (49, 57),
    /// the china (52) and splash (55), and the floor toms (41, 43).
    /// </summary>
    private static readonly Dictionary<int, int> Gm = new()
    {
        [35] = Kick, [36] = Kick,
        [37] = Red, [38] = Red, [40] = Red,
        [42] = Yellow, [44] = Yellow, [46] = Yellow, [48] = Yellow, [50] = Yellow,
        [51] = Blue, [53] = Blue, [59] = Blue, [45] = Blue, [47] = Blue,
        [49] = Green, [57] = Green, [52] = Green, [55] = Green, [41] = Green, [43] = Green,
    };

    /// <summary>Every General MIDI note Riffover reads, and its lane.</summary>
    public static IReadOnlyDictionary<int, int> GmMap => Gm;

    /// <summary>The lane a General MIDI percussion note plays, or -1 for one Riffover ignores.</summary>
    public static int GmLane(int note) => Gm.TryGetValue(note, out var lane) ? lane : -1;

    /// <summary>
    /// The lane a note plays on a kit: the kit's own mapping (from the hit-each-pad flow) first, then
    /// General MIDI. A mapped lane of -1 ignores that note.
    /// </summary>
    public static int LaneOf(int note, IReadOnlyDictionary<int, int>? kit) =>
        kit != null && kit.TryGetValue(note, out var lane) ? Math.Clamp(lane, -1, Green) : GmLane(note);

    /// <summary>Whether a controller's name says it's a drum kit (a joypad, or an Xbox One controller).</summary>
    public static bool LooksLikeDrums(string name) =>
        !string.IsNullOrEmpty(name) && name.Contains("drum", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The usual joypad drum layout, by lane, as Godot button indices (Xbox labels): the kick on the left
    /// bumper (where Rock Band and Guitar Hero kits for Xbox 360 put the pedal), red on B, yellow on Y,
    /// blue on X and green on A.
    /// </summary>
    public static readonly int[] JoypadLayout = { 9, 1, 3, 2, 0 };

    /// <summary>
    /// Pads chatter: one hit can send two note-ons a few milliseconds apart (a mesh head and its trigger,
    /// or a rim and a head). A lane takes one hit per <see cref="Window"/> on each device.
    /// </summary>
    public sealed class Debounce
    {
        public const double Window = 0.025;

        private readonly Dictionary<(int Device, int Lane), double> _last = new();

        /// <summary>Whether a hit on <paramref name="lane"/> at <paramref name="t"/> (seconds) counts.</summary>
        public bool Accept(int device, int lane, double t)
        {
            if (_last.TryGetValue((device, lane), out var last) && t - last < Window && t >= last)
            {
                return false;
            }

            _last[(device, lane)] = t;
            return true;
        }

        public void Clear() => _last.Clear();
    }

    /// <summary>
    /// The hit-each-pad flow for a MIDI kit: it asks for each drum in turn and maps the note that pad
    /// sends to its lane. A step can be skipped (that drum keeps the General MIDI default). Hitting a pad
    /// that's already been mapped in this run is ignored, so a double trigger doesn't fill two steps.
    /// </summary>
    public sealed class PadWizard
    {
        public static readonly (string Name, int Lane)[] Steps =
        {
            ("KICK PEDAL", Kick),
            ("SNARE", Red),
            ("HI-HAT", Yellow),
            ("HIGH TOM", Yellow),
            ("RIDE", Blue),
            ("MID TOM", Blue),
            ("CRASH", Green),
            ("FLOOR TOM", Green),
        };

        private readonly Dictionary<int, int> _map = new();

        public int Step { get; private set; }

        public bool Done => Step >= Steps.Length;

        /// <summary>The lane being mapped now (for its colour), or -1 when done.</summary>
        public int Lane => Done ? -1 : Steps[Step].Lane;

        public string Prompt => Done ? "" : $"Hit the {Steps[Step].Name}";

        /// <summary>The notes mapped so far, note to lane.</summary>
        public IReadOnlyDictionary<int, int> Map => _map;

        /// <summary>A note-on from the kit. True when it filled the step.</summary>
        public bool Hit(int note)
        {
            if (Done || _map.ContainsKey(note))
            {
                return false;
            }

            _map[note] = Steps[Step].Lane;
            Step++;
            return true;
        }

        /// <summary>Skips this drum (a kit without it, or one that already plays right).</summary>
        public void Skip()
        {
            if (!Done)
            {
                Step++;
            }
        }
    }
}
