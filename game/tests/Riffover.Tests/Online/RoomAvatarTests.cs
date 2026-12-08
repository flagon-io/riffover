using System.Linq;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>Avatars drawn from a seed: the same everywhere, mirrored, never empty or solid.</summary>
public class RoomAvatarTests
{
    [Fact]
    public void The_same_seed_gives_the_same_avatar()
    {
        var a = RoomAvatar.Pattern(RoomAvatar.ForAccount("Syntaqx"));
        var b = RoomAvatar.Pattern(RoomAvatar.ForAccount(" syntaqx "));
        Assert.Equal(a.Hue, b.Hue);
        Assert.Equal(a.Cells, b.Cells);
    }

    [Fact]
    public void Every_avatar_is_mirrored_and_neither_empty_nor_solid()
    {
        // Fixed seeds, so a failure always shows up the same way (guest seeds are random).
        for (var i = 0; i < 20_000; i++)
        {
            var (hue, cells) = RoomAvatar.Pattern(i % 2 == 0 ? $"g:{i:x12}" : RoomAvatar.ForAccount($"player{i}"));
            Assert.InRange(hue, 0f, 1f);
            Assert.InRange(cells.Count(c => c), RoomAvatar.MinCells, RoomAvatar.MaxCells);
            for (var row = 0; row < RoomAvatar.Size; row++)
            {
                for (var col = 0; col < RoomAvatar.Size; col++)
                {
                    Assert.Equal(cells[row * RoomAvatar.Size + col], cells[row * RoomAvatar.Size + RoomAvatar.Size - 1 - col]);
                }
            }
        }
    }

    [Fact]
    public void Guests_look_different_from_each_other()
    {
        var looks = Enumerable.Range(0, 50).Select(_ => RoomAvatar.Pattern(RoomAvatar.NewGuest())).Select(p => string.Concat(p.Cells.Select(c => c ? '1' : '0')) + p.Hue).ToHashSet();
        Assert.True(looks.Count > 45);
    }
}
