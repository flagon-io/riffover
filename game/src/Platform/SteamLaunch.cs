using System;
using System.Globalization;

namespace Riffover.Platform;

/// <summary>How this copy was started, as far as Steam goes.</summary>
public enum SteamStart
{
    /// <summary>Not by Steam, or by another program that Steam started.</summary>
    Standalone,

    /// <summary>From a Steam library somebody added the game to by hand (ADD A NON-STEAM GAME).</summary>
    Shortcut,

    /// <summary>As Riffover's own app, which Steam installs and updates.</summary>
    App,
}

/// <summary>
/// Reads what Steam tells a program it starts, from the environment: SteamGameId is a 64-bit id whose low 24 bits are the
/// app and the next 8 its kind (0 an app, 2 a shortcut, whose own id is in the upper half), and SteamAppId is the app.
/// Programs started by that program inherit both, so an app's id only counts when it's Riffover's own: started from
/// another game or tool on Steam, this is still a standalone copy, which updates itself.
/// Engine-free, so it's unit tested.
/// </summary>
public readonly record struct SteamLaunch(SteamStart Start, uint AppId)
{
    /// <summary>Riffover's own App ID. 0 until it has one: no copy counts as <see cref="SteamStart.App"/> before that.</summary>
    public const uint RiffoverAppId = 0;

    private const int ShortcutKind = 2;

    public static SteamLaunch Read(Func<string, string?> env, uint own = RiffoverAppId)
    {
        var app = uint.TryParse(env("SteamAppId"), NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : 0;
        if (ulong.TryParse(env("SteamGameId"), NumberStyles.None, CultureInfo.InvariantCulture, out var game) && game != 0)
        {
            var kind = (int)(game >> 24 & 0xFF);
            if (kind == ShortcutKind)
            {
                return new SteamLaunch(SteamStart.Shortcut, 0);
            }

            app = kind == 0 ? (uint)(game & 0xFFFFFF) : 0;
        }

        return own != 0 && app == own ? new SteamLaunch(SteamStart.App, app) : default;
    }
}
