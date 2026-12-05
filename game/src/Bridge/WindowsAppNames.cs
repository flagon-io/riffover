#if WINDOWS
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Windows.ApplicationModel;

namespace Riffover.Bridge;

/// <summary>
/// Asks Windows what an app is called, for <see cref="PlayerApps.NameLookup"/>: a packaged app's
/// display name (what the Start menu shows), or a desktop exe's product name from its version
/// resource. Null when Windows doesn't know; the caller falls back to the id.
/// </summary>
public static class WindowsAppNames
{
    public static string? Lookup(string appId)
    {
        var id = appId.Trim();
        if (id.Contains('!'))
        {
            try
            {
                var info = AppInfo.GetFromAppUserModelId(id);
                var name = info?.DisplayInfo?.DisplayName;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name;
                }
            }
            catch (Exception)
            {
                // Not a packaged app Windows can resolve; try the exe below.
            }
        }

        var exe = ExePath(id);
        if (exe == null)
        {
            return null;
        }

        var version = FileVersionInfo.GetVersionInfo(exe);
        var product = !string.IsNullOrWhiteSpace(version.ProductName) ? version.ProductName : version.FileDescription;
        return string.IsNullOrWhiteSpace(product) ? null : product.Trim();
    }

    /// <summary>The exe for an id that is a path, or the running process with that exe name.</summary>
    private static string? ExePath(string id)
    {
        try
        {
            if (Path.IsPathRooted(id) && File.Exists(id))
            {
                return id;
            }

            var name = Path.GetFileName(id);
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            foreach (var p in Process.GetProcessesByName(name[..^4]))
            {
                using (p)
                {
                    try
                    {
                        var path = p.MainModule?.FileName;
                        if (path != null)
                        {
                            return path;
                        }
                    }
                    catch (Exception)
                    {
                        // Access denied for this process; try the next.
                    }
                }
            }
        }
        catch (Exception)
        {
            // Fall back to the id.
        }

        return null;
    }
}
#endif
