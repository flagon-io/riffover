using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Riffover.Platform;

/// <summary>Whether Riffover may send Apple events to an app (macOS's Privacy &amp; Security → Automation).</summary>
public enum AutomationConsent
{
    /// <summary>Allowed.</summary>
    Granted,

    /// <summary>Not asked yet: asking shows macOS's "Riffover wants to control …" dialog.</summary>
    NotAsked,

    /// <summary>The player said no (they can turn it on in System Settings).</summary>
    Denied,

    /// <summary>The app isn't running, or the check itself failed.</summary>
    Unknown,
}

/// <summary>
/// Asks macOS whether Riffover may control an app with Apple events (AEDeterminePermissionToAutomateTarget), optionally
/// showing the system's consent dialog. Checking without asking never shows anything, so the game can follow players it's
/// already allowed to from the start and ask for the rest only where the music app is needed (STUDIO, a cue screen).
/// macOS only; blocking while the dialog is up, so call it off the main thread.
/// </summary>
public static class MacAutomation
{
    private const string CoreServices = "/System/Library/Frameworks/CoreServices.framework/CoreServices";
    private const uint TypeApplicationBundleId = 0x62756E64; // 'bund'
    private const uint CoreSuite = 0x636F7265; // 'core'
    private const uint GetData = 0x67657464; // 'getd'
    private const int NoErr = 0, NotPermitted = -1743, WouldRequireConsent = -1744;

    public static AutomationConsent Check(string bundleId, bool askIfNeeded)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return AutomationConsent.Unknown;
        }

        try
        {
            var bytes = Encoding.UTF8.GetBytes(bundleId);
            if (AECreateDesc(TypeApplicationBundleId, bytes, bytes.Length, out var target) != NoErr)
            {
                return AutomationConsent.Unknown;
            }

            try
            {
                return AEDeterminePermissionToAutomateTarget(ref target, CoreSuite, GetData, askIfNeeded ? (byte)1 : (byte)0) switch
                {
                    NoErr => AutomationConsent.Granted,
                    WouldRequireConsent => AutomationConsent.NotAsked,
                    NotPermitted => AutomationConsent.Denied,
                    _ => AutomationConsent.Unknown,
                };
            }
            finally
            {
                AEDisposeDesc(ref target);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return AutomationConsent.Unknown;
        }
    }

    /// <summary>
    /// An AEDesc (a type code and a data handle), only ever filled and read by CoreServices. Opaque and 16 bytes, so it
    /// fits whether the header's 2-byte packing (12 bytes) or natural alignment (16) applies.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct AEDesc
    {
#pragma warning disable CS0169 // filled by CoreServices
        private ulong _a, _b;
#pragma warning restore CS0169
    }

    [DllImport(CoreServices)]
    private static extern short AECreateDesc(uint typeCode, byte[] dataPtr, nint dataSize, out AEDesc result);

    [DllImport(CoreServices)]
    private static extern short AEDisposeDesc(ref AEDesc desc);

    [DllImport(CoreServices)]
    private static extern int AEDeterminePermissionToAutomateTarget(ref AEDesc target, uint theAEEventClass, uint theAEEventID, byte askUserIfNeeded);
}
