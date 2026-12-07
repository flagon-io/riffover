using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Riffover.Platform;

/// <summary>
/// Takes what could say who a player is out of a crash report's text before it leaves the PC: the home folder in any
/// path (C:\Users\name\…, /home/name/…, /Users/name/… become ~\… or ~/…), so a path to a songs folder or a save file
/// keeps its useful part without the account name, and any extra words the game knows are personal (the signed-in
/// username). Crash reports never carry the account, files or songs themselves (<see cref="CrashReports"/>); this is for
/// the text of messages and stack traces, which can quote a path. No Godot here: unit tested.
/// </summary>
public sealed class CrashScrub
{
    // A drive's Users folder, /home or /Users, then one name: up to the next separator (a Windows name can have spaces),
    // or, at the end of a path, up to the next space.
    private static readonly Regex HomePath = new(
        @"(?<![\w])(?:[A-Za-z]:[\\/]+Users|/home|/Users)[\\/]+(?:[^\\/""'<>|:*?,;()\r\n]{1,64}?(?<sep>[\\/])|[^\\/\s""'<>|:*?,;()]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly object _gate = new();
    private string[] _words = Array.Empty<string>();

    /// <summary>Words to blank out wherever they appear (a username), shortest ignored. Replaces the previous set.</summary>
    public void SetPersonal(IEnumerable<string> words)
    {
        var keep = new List<string>();
        foreach (var w in words)
        {
            if (w is { Length: >= 3 } && !keep.Contains(w, StringComparer.OrdinalIgnoreCase))
            {
                keep.Add(w);
            }
        }

        keep.Sort((a, b) => b.Length.CompareTo(a.Length)); // the longer of two overlapping words first
        lock (_gate)
        {
            _words = keep.ToArray();
        }
    }

    /// <summary>The text with home folders and personal words taken out; null stays null.</summary>
    public string? Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var s = HomePath.Replace(text, m => m.Groups["sep"].Success ? "~" + m.Groups["sep"].Value : "~");
        string[] words;
        lock (_gate)
        {
            words = _words;
        }

        foreach (var w in words)
        {
            s = Regex.Replace(s, $@"(?<![\w]){Regex.Escape(w)}(?![\w])", "[redacted]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        return s;
    }
}
