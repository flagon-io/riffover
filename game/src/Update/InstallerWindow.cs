using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Update;

/// <summary>
/// Waits for the installer the game started to show its window. Windows scans a new installer twice, when it starts and
/// again when it unpacks itself, and nothing is on screen until then: a game that quit right away left an empty desktop
/// for as long as that took.
/// </summary>
public static class InstallerWindow
{
    /// <summary>Longer than any scan should take; after it the game quits anyway, since the installer needs it gone.</summary>
    private static readonly TimeSpan AtMost = TimeSpan.FromSeconds(90);

    /// <summary>Returns once the window is up (or time is up); throws when the installer ended without one.</summary>
    public static async Task WaitAsync(Process? installer, string file, CancellationToken stop)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var since = Stopwatch.StartNew();
        while (since.Elapsed < AtMost)
        {
            if (IsUp(name))
            {
                await Task.Delay(300, stop); // painted, not just there
                return;
            }

            if (installer is { HasExited: true })
            {
                throw new InvalidOperationException($"the installer closed before it began (code {installer.ExitCode})");
            }

            await Task.Delay(150, stop);
        }
    }

    /// <summary>The setup program unpacks a second one, named after itself with .tmp on the end, which has the window.</summary>
    private static bool IsUp(string name)
    {
        var up = false;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    up |= p.ProcessName.StartsWith(name, StringComparison.OrdinalIgnoreCase) && p.MainWindowHandle != IntPtr.Zero;
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                {
                    // It ended while we looked.
                }
            }
        }

        return up;
    }
}
