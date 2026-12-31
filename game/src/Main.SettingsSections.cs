using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Settings in sections, laid out as the other rhythm games do it (YARG puts calibration first and groups fullscreen with
/// VSync and the frame cap; Rock Band gives calibration a page of its own; Clone Hero keeps songs apart), most used first:
/// CALIBRATION, GAMEPLAY, NOTES &amp; HIGHWAY, CONTROLLERS, MICROPHONE, DISPLAY, GRAPHICS, SOUND, SONGS &amp; MUSIC, ACCOUNT, PRIVACY and HELP. GRAPHICS and
/// ACCOUNT open pages of their own; the rest each open a short page. Every row is built as before
/// (<see cref="SettingsMenu"/> and the entries added to it); this only chooses where each shows and in which order. A row
/// that no section lists shows under GAMEPLAY and is logged, so a new one can't go missing. Back from a section returns to its row.
/// </summary>
public partial class Main
{
    /// <param name="Rows">Its rows in order; none for one that's a page of its own (the row with this id is shown as it is).</param>
    private readonly record struct SettingsSection(string Id, string Label, string Hint, string[] Rows);

    private static readonly SettingsSection[] SettingsSections =
    {
        new("sync", "CALIBRATION", "Notes feel early or late? CALIBRATE lines them up with your TV or monitor, your speakers and your controller. It takes about a minute.",
            new[] { "calibrate", "offset", "video", "resetoffsets" }),
        new("play", "GAMEPLAY", "No fail, how close a hit has to be, Auto Surge, and playing together on this PC.",
            new[] { "nofail", "timing", "feel", "autosurge", "localplayers" }),
        new(FeelSection, "HIT FEEL", "", // opened by GAMEPLAY's row, not on the list
            new[] { "feelpreset", "feelhit", "feelstrum", "feelrelease", "feelbounce", "feelcopy", "feelpaste" }),
        new(LookSection, "NOTES & HIGHWAY", "How fast notes come, left-handed, and colors and shapes that are easier to tell apart. Each player has their own.",
            new[] { "lookplayer", "notespeed", "lefty", "board", "notecolors", "noteshapes", "showinputs" }),
        new(ShowSection, "YOUR SHOW", "Where you play: every kind of venue you reach on tour opens up here.",
            new[] { "venue", "screens" }),
        new("controllers", "CONTROLLERS", "Test your guitar or drums, set up their buttons, choose how the keyboard plays, and set up a microphone.",
            new[] { "testpad", "bind", "binddrums", "drumkits", "keyboard", "micpage" }),
        new(MicSection, "MICROPHONE", "What vocals are sung with: a microphone (untested so far) or the virtual singer. Pick the microphone, see it hear you, and calibrate its delay.",
            new[] { "voiceinput", "micdevice", "miccal", "micdelay" }),
        new("display", "DISPLAY", "How good the stage looks, fullscreen, borderless or a window, which monitor or TV, VSync and the frame rate, and less flashing or motion.",
            new[] { "graphics", "window", "monitor", "resolution", "vsync", "fps", "lessflash", "lessmotion" }),
        new("sound", "SOUND", "Music in the menus, song previews, how loud the crowd is, and miss sounds.",
            new[] { "menumusic", "previews", "menuvolume", "crowd", "misses" }),
        new("songs", "SONGS & MUSIC", "Your songs folders, EXPLORE's sources, sharing your songs with friends, and the music app to play along with.",
            new[] { "songs", "sources", "share", "sharecode", "shareremove", "player", "songaudio", "latency" }),
        new("account", "", "", Array.Empty<string>()),
        new("privacy", "PRIVACY", "Whether friends see when you're online, who can join your rooms, crash reports and usage counts.",
            new[] { "presence", "roomprivacy", "crashreports", "usagecounts" }),
        new("help", "HELP", "Learn to play, see what changed, tell us when something's wrong, or go through the first-time setup again.",
            new[] { "tutorial", "notes", "report", "setup" }),
    };

    /// <summary>The section open on the main settings page, or null for the list of sections.</summary>
    private string? _settingsSection;

    private static readonly HashSet<string> UnplacedRows = new();

    private static string SectionOf(string id)
    {
        foreach (var s in SettingsSections)
        {
            if (s.Rows.Contains(id))
            {
                return s.Id;
            }
        }

        if (UnplacedRows.Add(id))
        {
            Godot.GD.PushWarning($"Settings row \"{id}\" isn't in a section");
        }

        return "play";
    }

    private List<MenuEntry> Sectioned(List<MenuEntry> all)
    {
        all.AddRange(VoiceEntries());
        all.AddRange(DisplayEntries());
        all.AddRange(ComfortEntries());
        all.AddRange(LookSettings());
        all.AddRange(FeelEntries());
        all.AddRange(MenuSoundEntries()); // Main.Preview.cs
        all.AddRange(ShowEntries()); // Main.Show.cs
        all.AddRange(new[] { CrashReportsEntry(), UsageCountsEntry(), PresenceEntry(), RoomPrivacyEntry(), TutorialEntry(), PatchNotesEntry(), MicPageEntry(), ReportEntry(), SetupEntry(), TestControllerEntry() });
        var back = new MenuEntry("back", new MenuItem("BACK"), () => Back());
        var pages = SettingsSections.Where(s => s.Rows.Length == 0).Select(s => s.Id).ToHashSet();
        all.RemoveAll(e => e.Id == "back");
        if (_settingsSection is { } open)
        {
            var order = SettingsSections.First(s => s.Id == open).Rows;
            var rows = all.Where(e => !pages.Contains(e.Id) && SectionOf(e.Id) == open)
                .OrderBy(e => Array.IndexOf(order, e.Id) is >= 0 and var i ? i : int.MaxValue).ToList();
            rows.Add(back);
            return rows;
        }

        var list = new List<MenuEntry>();
        foreach (var s in SettingsSections)
        {
            if (s.Rows.Length == 0)
            {
                list.AddRange(all.Where(e => e.Id == s.Id));
                continue;
            }

            if (InsideOf(s.Id) != null)
            {
                continue;
            }

            var id = s.Id;
            var inside = all.Where(e => !pages.Contains(e.Id) && SectionOf(e.Id) == id).ToList();
            if (inside.Count == 0)
            {
                continue;
            }

            // A badge inside that asks for something shows on the section too. UNTESTED and COMING SOON are about one row, not the page.
            var badge = inside.Select(e => e.Item.Badge).FirstOrDefault(b => b.Length > 0 && b != Platform.Untested.Badge
                && !Platform.Capabilities.IsSoonBadge(b) && b != MenuItem.ComingSoon) ?? "";
            list.Add(new MenuEntry("section:" + id, new MenuItem(s.Label, SectionValue(id), s.Hint, Badge: badge), () => OpenSettingsSection(id)));
        }

        list.Add(back);
        return list;
    }

    private const string MicSection = "mic";

    /// <summary>The section whose row opens this one, or null for one on the list itself: the list fits the screen without scrolling.</summary>
    private static string? InsideOf(string? section) => section switch { FeelSection => "play", MicSection => "controllers", _ => null };

    private MenuEntry MicPageEntry() => new("micpage", new MenuItem("MICROPHONE", _settings.VoiceInput == "mic" ? "" : "VIRTUAL SINGER",
        SettingsSections.First(s => s.Id == MicSection).Hint), () => OpenSettingsSection(MicSection));

    /// <summary>What a section's row says at a glance, where one setting sums it up.</summary>
    private string SectionValue(string id) => id switch
    {
        "display" => WindowModes.First(w => w.Mode == _graphics.WindowMode).Label,
        "sync" => _settings.Calibrated ? "" : "NOT DONE YET",
        _ => "",
    };

    private void OpenSettingsSection(string id)
    {
        _crowd.MenuConfirm();
        _settingsSection = id;
        _menuSel.Remove(Phase.Settings); // the section's first row
    }

    private void CloseSettingsSection()
    {
        _crowd.MenuBack();
        var outer = InsideOf(_settingsSection);
        _menuSel[Phase.Settings] = outer == null ? "section:" + _settingsSection : _settingsSection == MicSection ? "micpage" : FeelSection;
        _settingsSection = outer;
    }
}
