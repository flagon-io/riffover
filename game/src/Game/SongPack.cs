using System;
using System.Collections.Generic;
using System.IO;

namespace Riffover.Game;

/// <summary>What to call the pack a song came in, from where it sits in the player's songs folder.</summary>
public static class SongPack
{
    /// <param name="root">The songs folder.</param>
    /// <param name="dir">The folder the song is in, inside (or the same as) the songs folder.</param>
    public static string Name(string root, string dir)
    {
        var inside = Path.GetRelativePath(root, dir);
        var names = new List<string>();
        foreach (var part in inside.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            // "Pack/Pack/Song" is one pack, unzipped into a folder of its own name.
            if (part is not ("" or "." or "..") && (names.Count == 0 || !names[^1].Equals(part, StringComparison.OrdinalIgnoreCase)))
            {
                names.Add(part);
            }
        }

        return names.Count > 0 ? string.Join(" · ", names) : Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
    }
}
