using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Riffover.Bridge;

/// <summary>
/// Turns the app ids Windows reports for media sessions (SourceAppUserModelId) into a name to
/// show, and keys for per-app settings.
///
/// Names come from Windows itself (<see cref="NameLookup"/>, set by the Windows bridge: the
/// packaged app's display name, or the exe's product name), so Riffover doesn't keep a list of
/// apps or brands. Without a lookup (tests, other platforms) the id is cleaned up instead.
///
/// The ids come in a few shapes: a desktop exe ("player.exe"), a full exe path, or a packaged app
/// id ("Publisher.AppName_hash!App"). Some browsers use opaque ids.
/// </summary>
public static class PlayerApps
{
    // Browsers, by process or package name: their players often don't report a usable timeline,
    // so the game warns about them. Internal only; never shown.
    private static readonly string[] BrowserIds =
    {
        "msedge", "chrome", "firefox", "308046b0af4a39cb", "opera", "brave", "vivaldi",
    };

    private static readonly ConcurrentDictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The OS's display name for an app id, or null when it doesn't know. Set once at startup by
    /// the platform bridge; may be slow, so results are cached per id.
    /// </summary>
    public static Func<string, string?>? NameLookup { get; set; }

    /// <summary>The app's name as Windows shows it, else a cleaned-up id ("player.exe" → "Player").</summary>
    public static string DisplayName(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return "";
        }

        return Names.GetOrAdd(appId.Trim(), id =>
        {
            string? fromOs = null;
            try
            {
                fromOs = NameLookup?.Invoke(id);
            }
            catch (Exception)
            {
                // The lookup is a nicety; fall back to the id.
            }

            return string.IsNullOrWhiteSpace(fromOs) ? Cleaned(id) : fromOs.Trim();
        });
    }

    /// <summary>
    /// Stable lowercase key for per-app settings, from the id alone (never the OS's name, which
    /// can change with the language or an update): "player.exe" → "player".
    /// </summary>
    public static string Key(string? appId) =>
        string.IsNullOrWhiteSpace(appId) ? "" : (Candidates(appId).FirstOrDefault(c => c.Length > 0) ?? appId.Trim()).ToLowerInvariant();

    /// <summary>Browser players often report no timeline, or one that doesn't move.</summary>
    public static bool IsBrowser(string? appId) =>
        !string.IsNullOrWhiteSpace(appId) && Candidates(appId).Any(c => BrowserIds.Any(b => c.Contains(b, StringComparison.OrdinalIgnoreCase)));

    /// <summary>For tests: forget cached names (after changing <see cref="NameLookup"/>).</summary>
    public static void ClearCache() => Names.Clear();

    private static string Cleaned(string id)
    {
        var best = Candidates(id).FirstOrDefault(c => c.Length > 0) ?? id;
        return best.Length > 0 ? char.ToUpper(best[0], CultureInfo.InvariantCulture) + best[1..] : id;
    }

    /// <summary>Process names (no ".exe") likely to belong to this app, for audio capture.</summary>
    public static IEnumerable<string> ProcessNames(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            yield break;
        }

        var id = appId.Trim();
        var file = SafeFileName(id);
        if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            yield return file[..^4];
        }

        // Packaged apps: "Publisher.Name_hash!AppEntry". The entry name is sometimes the exe.
        var bang = id.IndexOf('!');
        if (bang > 0 && bang < id.Length - 1)
        {
            yield return id[(bang + 1)..];
        }

        var display = DisplayName(id);
        if (display.Length > 0)
        {
            yield return display.Replace(" ", "");
        }
    }

    /// <summary>The meaningful parts of an id, most specific first.</summary>
    private static IEnumerable<string> Candidates(string appId)
    {
        var id = appId.Trim();
        var file = SafeFileName(id);
        if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            yield return file[..^4];
            yield break;
        }

        var bang = id.IndexOf('!');
        var package = bang > 0 ? id[..bang] : id;
        var underscore = package.IndexOf('_');
        if (underscore > 0)
        {
            package = package[..underscore];
        }

        // "Publisher.AppName" → "AppName".
        var dot = package.LastIndexOf('.');
        var name = dot >= 0 && dot < package.Length - 1 ? package[(dot + 1)..] : package;
        yield return name;
        if (bang > 0 && bang < id.Length - 1)
        {
            var entry = id[(bang + 1)..];
            if (!entry.Equals("App", StringComparison.OrdinalIgnoreCase))
            {
                yield return entry;
            }
        }

        yield return package;
    }

    /// <summary>The last part of a path. App ids are Windows paths, so \ splits them on every OS (Path.GetFileName only does on Windows).</summary>
    private static string SafeFileName(string id)
    {
        try
        {
            var slash = id.LastIndexOfAny(new[] { '\\', '/' });
            return Path.GetFileName(slash >= 0 ? id[(slash + 1)..] : id);
        }
        catch (ArgumentException)
        {
            return id;
        }
    }
}
