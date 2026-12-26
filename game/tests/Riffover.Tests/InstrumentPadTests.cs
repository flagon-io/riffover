using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class InstrumentPadTests
{
    [Theory]
    [InlineData(0x12BA, 0x0100, 0, "b1 b2 b0 b3 b4")] // yellow on square, blue on triangle
    [InlineData(0x1430, 0x474C, 0, "b1 b2 b0 b3 b4")]
    [InlineData(0x12BA, 0x0200, 0, "b1 b2 b3 b0 b4")] // yellow on triangle, blue on square
    [InlineData(0x1BAD, 0x3010, 0, "b1 b2 b3 b0 b4")]
    [InlineData(0x3651, 0x1500, 0, "b1 b2 b3 b0 b4")]
    [InlineData(0x1209, 0x2882, 0x0300, "b0 b1 b2 b3 b4")]
    [InlineData(0x1209, 0x2882, 0x0410, "b0 b1 b2 b3 b4")]
    public void Frets_land_where_an_Xbox_360_guitar_has_them(int vendor, int product, int version, string frets)
    {
        var pad = InstrumentPad.Find(vendor, product, version)!;
        var map = pad.Bindings.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(b => b.Split(':')).ToDictionary(b => b[0], b => b[1]);
        Assert.Equal(frets, string.Join(' ', new[] { "a", "b", "y", "x", "leftshoulder" }.Select(b => map[b])));
        Assert.Equal(("h0.1", "h0.4"), (map["dpup"], map["dpdown"])); // the strum bar
        Assert.True(map.ContainsKey("start") && map.ContainsKey("back"));
        Assert.Equal(map.Count, map.Values.Distinct().Count()); // nothing does two things
        Assert.Equal(PartInputs.Frets, InputDevices.Drives(0, pad.Name));
        Assert.Equal(pad.Whammy, map.ContainsKey("rightx"));
    }

    [Theory]
    [InlineData(0x12BA, 0x0210)]
    [InlineData(0x12BA, 0x0120)]
    [InlineData(0x1BAD, 0x3110)]
    public void Kits_play_pads(int vendor, int product) => Assert.Equal(PartInputs.Pads, InputDevices.Drives(0, InstrumentPad.Find(vendor, product, 0)!.Name));

    [Fact]
    public void Anything_else_is_left_alone()
    {
        Assert.Null(InstrumentPad.Find(0x045E, 0x028E, 0));
        Assert.Null(InstrumentPad.Find(0x1209, 0x2882, 0x0100)); // a Santroller gamepad
        Assert.Null(InstrumentPad.Find(0x1BAD, 0x0002, 0)); // for Xbox 360: it works already
    }

    [Fact]
    public void The_revision_is_read_from_the_joystick_id()
    {
        Assert.Equal(0x0300, InstrumentPad.VersionOf("03000000091200008228000000030000"));
        Assert.Equal(0, InstrumentPad.VersionOf("Some old name"));
        Assert.StartsWith("0300,PlayStation 3 guitar,y:b0,", InstrumentPad.Find(0x12BA, 0x0100, 0)!.Mapping("0300"));
    }
}
