using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Game;

/// <summary>
/// What the menus play when no one song is picked out: the player's own songs, shuffled, each once before any comes round
/// again. Songs that turn out to have nothing to play are left out for good, and after a run of those it gives up.
/// </summary>
public sealed class MenuMusic
{
    /// <summary>How long each song plays, from where its preview starts.</summary>
    public const double Seconds = 90;

    private const int GiveUpAfter = 6;

    /// <summary>Settings → SOUND → MENU VOLUME, as a share of full volume.</summary>
    public static readonly IReadOnlyList<int> Volumes = new[] { 10, 25, 50, 75, 100 };

    private readonly Random _random;
    private readonly HashSet<string> _silent = new();
    private readonly List<string> _next = new();
    private int _misses;

    public MenuMusic(Random? random = null) => _random = random ?? new Random();

    /// <summary>The song on now, or null.</summary>
    public string? Now { get; private set; }

    /// <summary>The song to play now, out of the ones there are: the same one until it's over or gone.</summary>
    public string? Pick(IReadOnlyCollection<string> songs)
    {
        if (Now != null && songs.Contains(Now))
        {
            return Now;
        }

        Now = null;
        if (_misses >= GiveUpAfter)
        {
            return null;
        }

        _next.RemoveAll(s => !songs.Contains(s));
        if (_next.Count == 0)
        {
            _next.AddRange(songs.Where(s => !_silent.Contains(s)).OrderBy(_ => _random.Next()));
        }

        if (_next.Count > 0)
        {
            Now = _next[0];
            _next.RemoveAt(0);
        }

        return Now;
    }

    /// <summary>The song on now ended, or had nothing to play.</summary>
    public void Ended(bool played)
    {
        _misses = played ? 0 : _misses + 1;
        if (!played && Now != null)
        {
            _silent.Add(Now);
        }

        Now = null;
    }

    /// <summary>Half volume is how loud half sounds, not half the signal: about 10 dB for each halving.</summary>
    public static float Db(int percent) => percent <= 0 ? -80 : (float)(10 * Math.Log2(percent / 100.0));

    public static int StepVolume(int percent, int dir)
    {
        var at = Volumes.Select((v, i) => (Off: Math.Abs(v - percent), i)).Min().i;
        return Volumes[Math.Clamp(at + Math.Sign(dir), 0, Volumes.Count - 1)];
    }
}
