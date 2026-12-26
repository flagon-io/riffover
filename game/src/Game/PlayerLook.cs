using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Game;

/// <summary>A set of lane colors, green to orange (hex). The kick and the pads use the same five.</summary>
public sealed record NotePalette(string Id, string Label, string Hint, string[] Lanes);

/// <summary>
/// How one player's highway looks: how fast notes come, which side the first lane is on, and the notes' colors and shapes.
/// It only changes what's drawn. When a note is due and how it's judged stay the same, so scores compare.
/// Kept per seat in settings.json (<see cref="Settings.Looks"/>).
/// </summary>
public sealed class PlayerLook
{
    public const int MinSpeed = 50, MaxSpeed = 250, SpeedStep = 10;

    /// <summary>
    /// The color sets. The two for color-blind players were searched for the largest gap between their two closest lanes as
    /// that player sees them, staying near each fret's own color: about three times the classic set's (PlayerLookTests).
    /// </summary>
    public static readonly IReadOnlyList<NotePalette> Palettes = new[]
    {
        new NotePalette("classic", "CLASSIC", "Green, red, yellow, blue and orange, as on the guitar.", new[] { "3ddc84", "ff4d5e", "ffd43b", "4dabf7", "ff922b" }),
        new NotePalette("redgreen", "RED-GREEN", "Easier to tell apart if red and green look alike to you (protanopia, deuteranopia).", new[] { "13e0f3", "d11564", "fffa66", "141ae0", "fc8203" }),
        new NotePalette("blueyellow", "BLUE-YELLOW", "Easier to tell apart if blue and green, or yellow and pink, look alike to you (tritanopia).", new[] { "33cb40", "bf0001", "ffff66", "2e4ad9", "ff9d66" }),
    };

    /// <summary>How fast notes come down the highway, in percent of the normal speed.</summary>
    public int Speed { get; set; } = 100;

    /// <summary>Left-handed: the highway is mirrored, so the first fret (or the red pad) is on the right.</summary>
    public bool Lefty { get; set; }

    /// <summary>The color set, by <see cref="NotePalette.Id"/>.</summary>
    public string Colors { get; set; } = "classic";

    /// <summary>Each lane's notes and fret carry a shape of their own, so they read without color.</summary>
    public bool Shapes { get; set; }

    /// <summary>The frets held, strums and extra presses show under the highway.</summary>
    public bool Inputs { get; set; }

    /// <summary>The highway's own design, by <see cref="BoardDesign.Id"/>. One that isn't open yet is drawn as the standard one.</summary>
    public string Board { get; set; } = "stage";

    public NotePalette Palette => Palettes.FirstOrDefault(p => p.Id == Colors) ?? Palettes[0];

    public void StepSpeed(int dir) => Speed = Math.Clamp(Speed + Math.Sign(dir) * SpeedStep, MinSpeed, MaxSpeed);

    public void StepColors(int dir)
    {
        var i = Palettes.ToList().IndexOf(Palette);
        Colors = Palettes[(i + Math.Sign(dir) + Palettes.Count) % Palettes.Count].Id;
    }

    /// <summary>One look per seat, whatever the file had: missing ones are the standard look, and speeds are in range.</summary>
    public static List<PlayerLook> Seats(List<PlayerLook?>? saved, int seats)
    {
        var list = new List<PlayerLook>();
        for (var i = 0; i < seats; i++)
        {
            var look = saved != null && i < saved.Count && saved[i] is { } l ? l : new PlayerLook();
            look.Speed = Math.Clamp(look.Speed, MinSpeed, MaxSpeed);
            look.Colors = look.Palette.Id;
            look.Board = BoardDesigns.Of(look.Board).Id;
            list.Add(look);
        }

        return list;
    }
}
