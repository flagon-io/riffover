using System;
using System.Diagnostics;
using System.IO;
using System.Text;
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
///
/// Linux: the same idea with a desktop entry, ~/.local/share/applications/riffover-links.desktop (hidden from app menus)
/// that handles x-scheme-handler/riffover by starting this binary with the link, made the default with xdg-mime. The
/// game writes it at startup when it's missing or points elsewhere, since the Linux download has no installer.
///
/// macOS: not registered yet. It needs CFBundleURLTypes in the app's Info.plist and the game to take the link from the
/// "open URL" Apple event, which Godot doesn't hand to the game as an argument; until then links on the website don't
/// open the game there (docs/getting-started.md says so).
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
        if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
        {
            return EnsureDesktopEntry(exePath);
        }

        if (OperatingSystem.IsMacOS())
        {
            return "registered by the app (CFBundleURLTypes in its Info.plist)";
        }

        if (!OperatingSystem.IsWindows())
        {
            return "not registered on this OS";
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

    // --- Linux ----------------------------------------------------------------------------------------------

    public const string DesktopFileName = "riffover-links.desktop";
    public const string SchemeMime = "x-scheme-handler/" + DeepLink.Scheme;

    /// <summary>
    /// The desktop entry that opens riffover:// links with <paramref name="exePath"/>. The path is quoted and escaped as
    /// the Desktop Entry spec asks (string escapes, then the Exec quoting rules), so spaces, quotes or $ in it are safe.
    /// </summary>
    public static string DesktopEntryFor(string exePath) =>
        "[Desktop Entry]\n"
        + "Type=Application\n"
        + "Name=Riffover\n"
        + "Comment=Opens riffover:// links in Riffover\n"
        + $"Exec={QuoteExec(exePath)} %u\n"
        + "Terminal=false\n"
        + "NoDisplay=true\n"
        + $"MimeType={SchemeMime};\n";

    /// <summary>
    /// One Exec argument: in double quotes, with " ` $ and \ escaped by a backslash and % doubled (the Exec rules), and
    /// then every backslash doubled again (the rules for any string value). So one \ in the path is four in the file.
    /// </summary>
    public static string QuoteExec(string arg)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in arg)
        {
            switch (c)
            {
                case '"' or '`' or '$':
                    sb.Append(@"\\").Append(c);
                    break;
                case '\\':
                    sb.Append(@"\\\\");
                    break;
                case '%':
                    sb.Append("%%");
                    break;
                case '\n' or '\r':
                    break; // never in a real path; never let it break the file's lines
                default:
                    sb.Append(c);
                    break;
            }
        }

        return sb.Append('"').ToString();
    }

    /// <summary>~/.local/share/applications (or $XDG_DATA_HOME/applications).</summary>
    public static string DesktopDir()
    {
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrEmpty(data) || !Path.IsPathRooted(data))
        {
            data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }

        return Path.Combine(data, "applications");
    }

    private static string EnsureDesktopEntry(string exePath)
    {
        try
        {
            var dir = DesktopDir();
            var file = Path.Combine(dir, DesktopFileName);
            var entry = DesktopEntryFor(exePath);
            if (File.Exists(file) && File.ReadAllText(file) == entry)
            {
                return "already registered";
            }

            Directory.CreateDirectory(dir);
            File.WriteAllText(file, entry);
            var made = Run("xdg-mime", "default", DesktopFileName, SchemeMime);
            Run("update-desktop-database", dir); // optional: some desktops read MimeType from its cache
            return made ? "registered" : "desktop entry written (xdg-mime not found, so it may not be the default yet)";
        }
        catch (Exception ex)
        {
            return $"couldn't register: {ex.Message}";
        }
    }

    /// <summary>Runs a desktop tool if it's installed, for at most a few seconds. False when it isn't there or fails.</summary>
    private static bool Run(string tool, params string[] args)
    {
        try
        {
            var info = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args)
            {
                info.ArgumentList.Add(a);
            }

            using var p = Process.Start(info);
            if (p == null)
            {
                return false;
            }

            if (!p.WaitForExit(3000))
            {
                p.Kill();
                return false;
            }

            return p.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
