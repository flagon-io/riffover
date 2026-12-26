using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Riffover.Game;

namespace Riffover.Online;

/// <summary>
/// The replay of the best run on each part of each song played on this PC, one file each (replays/best), to watch and
/// to race. Apart from the upload queue: these stay here, signed in or not.
/// </summary>
public sealed class BestReplays
{
    private readonly string _dir;

    public BestReplays(string dir)
    {
        _dir = dir;
    }

    private string PathOf(string songKey, Part part)
    {
        var id = SHA256.HashData(Encoding.UTF8.GetBytes($"{songKey}\n{part.Instrument}\n{part.Difficulty}"));
        return Path.Combine(_dir, $"{Convert.ToHexString(id)[..32].ToLowerInvariant()}.json");
    }

    public bool Has(string songKey, Part part) => File.Exists(PathOf(songKey, part));

    public void Save(string songKey, Part part, Replay replay)
    {
        Directory.CreateDirectory(_dir);
        var path = PathOf(songKey, part);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, replay.ToJson());
        File.Move(tmp, path, overwrite: true); // whole or not at all: a crash never leaves half a replay
    }

    /// <summary>The best run's replay, or null when there is none or its file can't be read.</summary>
    public Replay? Load(string songKey, Part part)
    {
        try
        {
            var path = PathOf(songKey, part);
            return File.Exists(path) ? Replay.Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception)
        {
            return null; // edited or damaged: as if it weren't there, and the next best run replaces it
        }
    }
}
