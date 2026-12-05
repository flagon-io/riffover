using System;
using Microsoft.Win32;

namespace Riffover.Platform;

/// <summary>
/// Registers riffover:// with Windows for the current user, so a link on the website opens the game:
///   HKCU\Software\Classes\riffover                        (default) "URL:Riffover", "URL Protocol" ""
///   HKCU\Software\Classes\riffover\DefaultIcon            (default) "&lt;exe&gt;",0
///   HKCU\Software\Classes\riffover\shell\open\command     (default) "&lt;exe&gt;" "%1"
/// The installer writes the same keys (tools/installer/riffover.iss). The game checks them at startup
/// too, so a portable copy or a moved install still opens links; it only writes when they're missing
/// or point at another exe. Per-user keys need no admin rights.
/// </summary>
public static class UrlProtocol
{
    public const string KeyPath = @"Software\Classes\" + DeepLink.Scheme;

    /// <summary>The open command for an exe: the exe, then the link as its own argument.</summary>
    public static string CommandFor(string exePath) => $"\"{exePath}\" \"%1\"";

    /// <summary>True when the registered command already starts this exe (compared ignoring case, as Windows paths are).</summary>
    public static bool IsCurrent(string? registeredCommand, string exePath) =>
        registeredCommand != null && registeredCommand.Trim().Equals(CommandFor(exePath), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Make sure riffover:// opens <paramref name="exePath"/>. Returns what happened, for the log:
    /// "already registered", "registered", or why it couldn't.
    /// </summary>
    public static string EnsureRegistered(string exePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return "not on Windows";
        }

        try
        {
            using (var existing = Registry.CurrentUser.OpenSubKey(KeyPath + @"\shell\open\command"))
            using (var marker = Registry.CurrentUser.OpenSubKey(KeyPath))
            {
                if (IsCurrent(existing?.GetValue(null) as string, exePath) && marker?.GetValue("URL Protocol") != null)
                {
                    return "already registered";
                }
            }

            using (var root = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                root.SetValue(null, "URL:Riffover");
                root.SetValue("URL Protocol", "");
            }

            using (var icon = Registry.CurrentUser.CreateSubKey(KeyPath + @"\DefaultIcon"))
            {
                icon.SetValue(null, $"\"{exePath}\",0");
            }

            using (var command = Registry.CurrentUser.CreateSubKey(KeyPath + @"\shell\open\command"))
            {
                command.SetValue(null, CommandFor(exePath));
            }

            return "registered";
        }
        catch (Exception ex)
        {
            return $"couldn't register: {ex.Message}";
        }
    }
}
