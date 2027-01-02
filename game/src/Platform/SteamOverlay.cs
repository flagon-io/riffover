using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Riffover.Platform;

/// <summary>
/// Steam's overlay in a game it was added to by hand: with no App ID there are no callbacks (<see cref="SteamApi"/>), but
/// the overlay's own library is in the game already, and says whether it has the keyboard. Valve doesn't document that,
/// so it's only used when it's there.
/// </summary>
public sealed unsafe class SteamOverlay
{
    private readonly delegate* unmanaged[Cdecl]<byte> _hasKeyboard;

    private SteamOverlay(nint hasKeyboard) => _hasKeyboard = (delegate* unmanaged[Cdecl]<byte>)hasKeyboard;

    /// <summary>The overlay is open and takes what's typed.</summary>
    public bool Open => _hasKeyboard() != 0;

    /// <summary>The overlay Steam put into this program before it ran, or null. Never throws.</summary>
    public static SteamOverlay? Find()
    {
        try
        {
            using var me = Process.GetCurrentProcess();
            var module = me.Modules.Cast<ProcessModule>().FirstOrDefault(m => m.ModuleName.StartsWith("gameoverlayrenderer", StringComparison.OrdinalIgnoreCase));
            return module?.FileName is { } file && NativeLibrary.TryLoad(file, out var lib) // loaded already: the same one
                && NativeLibrary.TryGetExport(lib, "SteamOverlayIsUsingKeyboard", out var f) ? new SteamOverlay(f) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
