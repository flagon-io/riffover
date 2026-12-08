using System;

namespace Riffover.Online.Rooms;

/// <summary>
/// A player's avatar in a room: a color and a five-by-five pattern, mirrored like a face, drawn from a seed. A signed-in
/// player's seed is their account, so they look the same in every room; a guest's is made up each time the game starts.
/// Customizing your avatar (signed in) can replace the seed later without changing anything that draws it. No Godot.
/// </summary>
public static class RoomAvatar
{
    public const int Size = 5;
    public const int MinCells = 6;
    public const int MaxCells = 19;

    /// <summary>The seed for a signed-in player: their username.</summary>
    public static string ForAccount(string username) => "u:" + username.Trim().ToLowerInvariant();

    /// <summary>A guest's seed, made up: a new look each time the game starts.</summary>
    public static string NewGuest() => "g:" + Guid.NewGuid().ToString("N")[..12];

    /// <summary>
    /// The avatar for a seed: its hue (0 to 1) and which cells are filled, row by row (<see cref="Size"/> squared), the right
    /// half mirroring the left. Always between 6 and 19 cells, so it's never empty or a solid block. The same seed gives
    /// the same avatar on every PC (an FNV hash, not string.GetHashCode, which changes per process).
    /// </summary>
    public static (float Hue, bool[] Cells) Pattern(string seed)
    {
        var h = Fnv(seed.Length == 0 ? "?" : seed);
        var hue = (float)(h % 360) / 360f;
        var cells = new bool[Size * Size];
        var bits = h >> 9;
        var filled = 0;
        for (var round = 0; round < 16; round++)
        {
            filled = 0;
            for (var row = 0; row < Size; row++)
            {
                for (var col = 0; col < (Size + 1) / 2; col++)
                {
                    var on = (bits & 1) == 1;
                    bits = bits >> 1 | (bits & 1) << 54; // rotate within the 55 bits left
                    cells[row * Size + col] = cells[row * Size + Size - 1 - col] = on;
                    filled += on ? (col == Size / 2 ? 1 : 2) : 0;
                }
            }

            if (filled is >= MinCells and <= MaxCells)
            {
                return (hue, cells);
            }

            bits = Fnv(seed + round) >> 9; // too empty or too full: draw again
        }

        // Every draw missed (rare): fill or clear mirrored pairs, in a fixed order, until it's in range.
        for (var i = 0; i < Size * ((Size + 1) / 2) && filled is < MinCells or > MaxCells; i++)
        {
            var row = (i * 3 + (int)(h % Size)) % Size;
            var col = i / Size;
            var want = filled < MinCells;
            if (cells[row * Size + col] == want)
            {
                continue;
            }

            cells[row * Size + col] = cells[row * Size + Size - 1 - col] = want;
            filled += (want ? 1 : -1) * (col == Size / 2 ? 1 : 2);
        }

        return (hue, cells);
    }

    private static ulong Fnv(string text)
    {
        var h = 14695981039346656037UL;
        foreach (var c in text)
        {
            h = (h ^ c) * 1099511628211UL;
        }

        return h;
    }
}
