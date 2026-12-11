using Riffover.Game.Vocals;

namespace Riffover.Tests.Vocals;

/// <summary>Harmonies with several singers, one a PC: who starts on which line, and how it's labelled.</summary>
public class SingerLinesTests
{
    private static readonly int[] ThreeLines = { 0, 1, 2 };

    [Fact]
    public void A_singer_keeps_their_line_when_nobody_else_has_it()
    {
        Assert.Equal(2, SingerLines.Free(ThreeLines, 2, new[] { 0 }));
    }

    [Fact]
    public void A_singer_moves_to_the_first_line_nobody_sings()
    {
        Assert.Equal(1, SingerLines.Free(ThreeLines, 0, new[] { 0 }));
        Assert.Equal(2, SingerLines.Free(ThreeLines, 0, new[] { 0, 1 }));
    }

    [Fact]
    public void With_more_singers_than_lines_two_share_one()
    {
        Assert.Equal(1, SingerLines.Free(ThreeLines, 1, new[] { 0, 1, 2 }));
        Assert.Equal(0, SingerLines.Free(new[] { 0 }, 0, new[] { 0 }));
    }

    [Fact]
    public void A_line_the_song_doesnt_have_goes_to_a_free_one()
    {
        Assert.Equal(1, SingerLines.Free(new[] { 0, 1 }, 3, new[] { 0 }));
        Assert.Equal(0, SingerLines.Free(System.Array.Empty<int>(), 2, new[] { 0 }));
    }

    [Fact]
    public void Lines_are_named_only_on_a_song_with_harmonies()
    {
        Assert.Equal("", SingerLines.Label(0, 1));
        Assert.Equal("LEAD", SingerLines.Label(0, 3));
        Assert.Equal("HARMONY 2", SingerLines.Label(2, 3));
        Assert.Equal("◀ HARMONY 1 ▶", SingerLines.Picking(1, false));
        Assert.Equal("◀ LEAD · TAKEN ▶", SingerLines.Picking(0, true));
    }
}
