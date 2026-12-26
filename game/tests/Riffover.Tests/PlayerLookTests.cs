using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class PlayerLookTests
{
    // How the world looks with one kind of cone missing (Machado et al. 2009, severity 1), in linear RGB.
    private static readonly Dictionary<string, double[]> Vision = new()
    {
        ["protanopia"] = new[] { .152286, 1.052583, -.204868, .114503, .786281, .099216, -.003882, -.048116, 1.051998 },
        ["deuteranopia"] = new[] { .367322, .860646, -.227968, .280085, .672501, .047413, -.01182, .04294, .968881 },
        ["tritanopia"] = new[] { 1.255528, -.076749, -.178779, -.078411, .930809, .147602, .004733, .691367, .3039 },
        ["full"] = new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 },
    };

    [Theory]
    [InlineData("redgreen", "protanopia")]
    [InlineData("redgreen", "deuteranopia")]
    [InlineData("redgreen", "full")]
    [InlineData("blueyellow", "tritanopia")]
    [InlineData("blueyellow", "full")]
    public void Color_sets_keep_every_pair_of_lanes_apart(string palette, string vision)
    {
        var gap = ClosestPair(palette, vision);
        Assert.True(gap > 0.2, $"{palette} seen with {vision}: {gap:0.000}");
        if (vision != "full")
        {
            Assert.True(gap > 2 * ClosestPair("classic", vision)); // worth choosing
        }
    }

    [Fact]
    public void Speed_steps_and_stops_at_the_ends()
    {
        var look = new PlayerLook();
        look.StepSpeed(1);
        Assert.Equal(110, look.Speed);
        for (var i = 0; i < 40; i++)
        {
            look.StepSpeed(-1);
        }

        Assert.Equal(PlayerLook.MinSpeed, look.Speed);
    }

    [Fact]
    public void Colors_go_round_both_ways()
    {
        var look = new PlayerLook();
        look.StepColors(-1);
        Assert.Equal(PlayerLook.Palettes[^1].Id, look.Colors);
        look.StepColors(1);
        Assert.Equal("classic", look.Colors);
        Assert.All(PlayerLook.Palettes, p => Assert.Equal(5, p.Lanes.Distinct().Count()));
    }

    [Fact]
    public void A_hand_edited_file_still_gives_every_seat_a_look()
    {
        var looks = PlayerLook.Seats(new List<PlayerLook?> { new() { Speed = 9000, Colors = "plaid", Lefty = true }, null }, 4);
        Assert.Equal(4, looks.Count);
        Assert.Equal((PlayerLook.MaxSpeed, "classic", true), (looks[0].Speed, looks[0].Colors, looks[0].Lefty));
        Assert.All(looks.Skip(1), l => Assert.Equal(100, l.Speed));
        Assert.Equal(4, PlayerLook.Seats(null, 4).Count);
    }

    private static double ClosestPair(string palette, string vision)
    {
        var lanes = PlayerLook.Palettes.First(p => p.Id == palette).Lanes.Select(h => Lab(h, Vision[vision])).ToList();
        return (from a in Enumerable.Range(0, 5) from b in Enumerable.Range(0, a) select Distance(lanes[a], lanes[b])).Min();
    }

    private static double Distance((double L, double A, double B) x, (double L, double A, double B) y) =>
        Math.Sqrt(Math.Pow(x.L - y.L, 2) + Math.Pow(x.A - y.A, 2) + Math.Pow(x.B - y.B, 2));

    /// <summary>A hex color as OKLab, seen through a vision matrix.</summary>
    private static (double L, double A, double B) Lab(string hex, double[] m)
    {
        var c = Enumerable.Range(0, 3).Select(i => Convert.ToInt32(hex.Substring(i * 2, 2), 16) / 255.0)
            .Select(v => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4)).ToArray();
        var rgb = Enumerable.Range(0, 3).Select(i => Math.Clamp(m[i * 3] * c[0] + m[i * 3 + 1] * c[1] + m[i * 3 + 2] * c[2], 0, 1)).ToArray();
        var l = Math.Cbrt(.4122214708 * rgb[0] + .5363325363 * rgb[1] + .0514459929 * rgb[2]);
        var q = Math.Cbrt(.2119034982 * rgb[0] + .6806995451 * rgb[1] + .1073969566 * rgb[2]);
        var s = Math.Cbrt(.0883024619 * rgb[0] + .2817188376 * rgb[1] + .6299787005 * rgb[2]);
        return (.2104542553 * l + .793617785 * q - .0040720468 * s, 1.9779984951 * l - 2.428592205 * q + .4505937099 * s,
            .0259040371 * l + .7827717662 * q - .808675766 * s);
    }
}
