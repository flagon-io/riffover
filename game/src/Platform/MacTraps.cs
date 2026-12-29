using System;
using System.Runtime.InteropServices;
using Godot;

namespace Riffover.Platform;

/// <summary>
/// macOS: lets a trap in the engine end the game. The engine stops itself with a breakpoint instruction when something is
/// badly wrong (on Apple silicon; Intel has another for it), and .NET takes every breakpoint on its threads for its
/// debugger, whoever's code it's in. The game then hung instead of closing, with crash reports on or off. .NET
/// reads PAL_MachExceptionMode as it starts: 2 leaves breakpoints alone, so they go to Sentry when it runs, and to macOS.
/// The dev build puts that in the app's Info.plist (LSEnvironment), which covers every thread when the app is opened from
/// Finder, the Dock or a link. Started by its path (a terminal, Steam) macOS doesn't read that, so this takes
/// breakpoints away from .NET on the calling thread as well.
/// The price: a C# debugger's breakpoints don't stop there, so the editor keeps them.
/// </summary>
internal static class MacTraps
{
    private const uint BreakpointMask = 1 << 6; // EXC_MASK_BREAKPOINT
    private const int ExceptionDefault = 1;

    /// <summary>Call on the main thread, where the engine runs.</summary>
    public static void EndTheGame()
    {
        if (!System.OperatingSystem.IsMacOS() || !OS.HasFeature("template"))
        {
            return;
        }

        try
        {
            if (thread_set_exception_ports(mach_thread_self(), BreakpointMask, 0, ExceptionDefault, 0) is not 0 and var error)
            {
                GD.PrintErr($"[crash] breakpoints stay with .NET: error {error}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[crash] breakpoints stay with .NET: {ex.Message}");
        }
    }

    [DllImport("libSystem.dylib")]
    private static extern uint mach_thread_self();

    /// <summary>With no port (0), the thread's exceptions go on to whoever watches the whole process.</summary>
    [DllImport("libSystem.dylib")]
    private static extern int thread_set_exception_ports(uint thread, uint mask, uint port, int behavior, int flavor);
}
