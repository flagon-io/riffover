using System;
using System.Globalization;

namespace Riffover.Game;

/// <summary>
/// Guitars and drum kits made for other consoles that the computer sees as a plain joystick, with its buttons numbered in
/// the console's order: which they are (USB vendor and product) and the mapping that makes them look like the same
/// instrument for Xbox 360, so frets, strum, whammy and pads work with nothing to bind. The numbers and layouts are from
/// the PlasticBand project's documentation (github.com/TheNathannator/PlasticBand); none of them were tried on the real
/// thing yet. PlayStation 4 and 5 guitars by PDP and Mad Catz aren't here: SDL maps those by itself. Godot-free.
/// </summary>
/// <param name="Name">For the controller pill, and it says "guitar" or "drum kit", which decides what it can play.</param>
/// <param name="Whammy">The whammy rests in the middle of its axis, or at the bottom until it's used, so only the top half counts.</param>
public sealed record InstrumentPad(string Name, string Bindings, bool Whammy = false)
{
    // The PlayStation order: 0 square, 1 cross, 2 circle, 3 triangle, 4 L1, 5 R1, 6 L2, 7 R2, 8 Select, 9 Start, 12 PS.
    private const string Common = "a:b1,b:b2,leftshoulder:b4,back:b8,start:b9,guide:b12," + Hat;
    private const string Hat = "dpup:h0.1,dpright:h0.2,dpdown:h0.4,dpleft:h0.8,";
    private const string RockBand = "y:b3,x:b0," + Common;       // yellow on triangle, blue on square
    private const string GuitarHero = "y:b0,x:b3," + Common;     // the other way round
    private const string Whammied = "rightx:a2,";                // the right stick, sideways
    private const string Tilted = "-righty:b5,";                 // a switch, not an angle

    private static readonly InstrumentPad Ps3GuitarHero = new("PlayStation 3 guitar", GuitarHero + Whammied, true);
    private static readonly InstrumentPad Ps3RockBand = new("PlayStation 3 guitar", RockBand + Whammied + Tilted, true);
    private static readonly InstrumentPad WiiRockBand = new("Wii guitar", RockBand + Whammied + Tilted, true);
    private static readonly InstrumentPad PcGuitarHero = new("Guitar Hero guitar for PC", GuitarHero + Whammied, true);
    private static readonly InstrumentPad Crkd = new("CRKD guitar", RockBand);
    private static readonly InstrumentPad Ps3Drums = new("PlayStation 3 drum kit", RockBand);
    private static readonly InstrumentPad WiiDrums = new("Wii drum kit", RockBand);

    private const string SantrollerFrets = "a:b0,b:b1,y:b2,x:b3,leftshoulder:b4," + Hat;
    private static readonly InstrumentPad SantrollerGuitarHero = new("Santroller guitar", SantrollerFrets + "back:b6,start:b7,guide:b8,");
    private static readonly InstrumentPad SantrollerRockBand = new("Santroller guitar", SantrollerFrets + "back:b10,start:b11,guide:b12,");

    /// <summary>What a joystick is, or null when it isn't one of these.</summary>
    /// <param name="version">Its USB revision: Santroller devices say which instrument they are there.</param>
    public static InstrumentPad? Find(int vendor, int product, int version) => (vendor, product) switch
    {
        (0x12BA, 0x0100) => Ps3GuitarHero,
        (0x12BA, 0x0200) => Ps3RockBand,
        (0x12BA, 0x0120 or 0x0210) => Ps3Drums,
        (0x1430, 0x474C) => PcGuitarHero,
        (0x1BAD, 0x0004 or 0x3010) => WiiRockBand,
        (0x1BAD, 0x0005 or 0x3110) => WiiDrums,
        (0x3651, 0x1500 or 0x5500 or 0x1600 or 0x5600) => Crkd,
        (0x1209, 0x2882 or 0x2885) => (version >> 8) switch { 3 => SantrollerGuitarHero, 4 => SantrollerRockBand, _ => null },
        _ => null,
    };

    /// <summary>The USB revision in an SDL joystick id (32 hex digits, each number low byte first), or 0.</summary>
    public static int VersionOf(string guid) =>
        guid.Length == 32 && int.TryParse(guid.AsSpan(26, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var high)
        && int.TryParse(guid.AsSpan(24, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var low) ? high << 8 | low : 0;

    /// <summary>The line for Godot's Input.AddJoyMapping.</summary>
    public string Mapping(string guid) => $"{guid},{Name},{Bindings}";
}
