using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Game;

/// <summary>Settings → SOUND → MENU VOLUME, as a share of full volume.</summary>
public static class MenuVolume
{
    public static readonly IReadOnlyList<int> Levels = new[] { 10, 25, 50, 75, 100 };

    /// <summary>Half volume is how loud half sounds, not half the signal: about 10 dB for each halving.</summary>
    public static float Db(int percent) => percent <= 0 ? -80 : (float)(10 * Math.Log2(percent / 100.0));

    public static int Step(int percent, int dir)
    {
        var at = Levels.Select((v, i) => (Off: Math.Abs(v - percent), i)).Min().i;
        return Levels[Math.Clamp(at + Math.Sign(dir), 0, Levels.Count - 1)];
    }
}
