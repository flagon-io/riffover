using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Settings in sections, as games group them: the first page lists GAMEPLAY, TIMING &amp; SYNC, SOUND,
/// CONTROLLERS, MICROPHONE, SONGS &amp; MUSIC and PRIVACY (each opens its own short page), then GRAPHICS and ACCOUNT, which
/// already open pages of their own. Every row is built as before (<see cref="SettingsMenu"/> and the
/// entries added to it); this only chooses which show. Back from a section returns to its row.
/// </summary>
public partial class Main
{
    private readonly record struct SettingsSection(string Id, string Label, string Hint, string[] Rows);

    private static readonly SettingsSection[] SettingsSections =
    {
        new("play", "GAMEPLAY", "The timing window, no fail, Auto Surge, keyboard play and local players.",
            new[] { "timing", "nofail", "autosurge", "keyboard", "localplayers" }),
        new("sync", "TIMING & SYNC", "Calibrate, and the audio and video offsets it sets. Start delay for your music app.",
            new[] { "calibrate", "offset", "video", "resetoffsets", "latency" }),
        new("sound", "SOUND", "How loud the crowd is, and miss sounds.",
            new[] { "crowd", "misses" }),
        new("controllers", "CONTROLLERS", "Bind a guitar or a drum kit, and look for USB-MIDI drum kits.",
            new[] { "bind", "drumkits", "binddrums" }),
        new("mic", "MICROPHONE", "What vocals are sung with: a microphone (untested so far) or the virtual singer. Pick the microphone, see it hear you, and calibrate its delay.",
            new[] { "voiceinput", "micdevice", "micdelay", "miccal" }),
        new("songs", "SONGS & MUSIC", "Your songs folders, the music app to follow, whose audio plays, EXPLORE's sources, and sharing your songs with friends.",
            new[] { "songs", "player", "songaudio", "sources", "share", "sharecode", "shareremove" }),
        new("privacy", "PRIVACY", "Crash reports, whether friends see when you're online, and who can join your rooms.",
            new[] { "crashreports", "presence", "roomprivacy" }),
    };

    /// <summary>Rows shown on the first page as they are (they open pages of their own).</summary>
    private static readonly string[] SettingsTopRows = { "graphics", "account" };

    /// <summary>The section open on the main settings page, or null for the list of sections.</summary>
    private string? _settingsSection;

    private static string SectionOf(string id) =>
        SettingsTopRows.Contains(id) || id == "back" ? "" : SettingsSections.FirstOrDefault(s => s.Rows.Contains(id)).Id ?? "play";

    private List<MenuEntry> Sectioned(List<MenuEntry> all)
    {
        all.InsertRange(Math.Max(0, all.Count - 1), VoiceEntries());
        all.Insert(Math.Max(0, all.Count - 1), CrashReportsEntry());
        all.Insert(Math.Max(0, all.Count - 1), PresenceEntry());
        all.Insert(Math.Max(0, all.Count - 1), RoomPrivacyEntry());
        var back = all.FirstOrDefault(e => e.Id == "back") ?? new MenuEntry("back", new MenuItem("BACK"), () => Back());
        if (_settingsSection is { } open)
        {
            var rows = all.Where(e => e.Id != "back" && SectionOf(e.Id) == open).ToList();
            rows.Add(back);
            return rows;
        }

        var list = new List<MenuEntry>();
        foreach (var s in SettingsSections)
        {
            var section = s;
            var inside = all.Where(e => SectionOf(e.Id) == section.Id).ToList();
            if (inside.Count == 0)
            {
                continue;
            }

            // A badge inside (UNTESTED drum kits, a missing songs folder) shows on the section too.
            var badge = inside.Select(e => e.Item.Badge).FirstOrDefault(b => b.Length > 0 && !Platform.Capabilities.IsSoonBadge(b) && b != MenuItem.ComingSoon) ?? "";
            list.Add(new MenuEntry("section:" + s.Id, new MenuItem(s.Label, "", s.Hint, Badge: badge), () => OpenSettingsSection(section.Id)));
        }

        list.AddRange(all.Where(e => SettingsTopRows.Contains(e.Id)));
        list.Add(back);
        return list;
    }

    private void OpenSettingsSection(string id)
    {
        _crowd.MenuConfirm();
        _settingsSection = id;
        _menuSel.Remove(Phase.Settings); // the section's first row
    }

    private void CloseSettingsSection()
    {
        _crowd.MenuBack();
        _menuSel[Phase.Settings] = "section:" + _settingsSection;
        _settingsSection = null;
    }
}
