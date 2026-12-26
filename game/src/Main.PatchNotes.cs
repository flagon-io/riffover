using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Riffover.UI;
using Riffover.Update;

namespace Riffover;

/// <summary>
/// Patch notes. After an update the game opens WHAT'S NEW once, on the main menu; F2 there and Settings → HELP → PATCH NOTES
/// open them any time. A build's page has a row per area with its changes beside it, so it reads with a strum and never
/// scrolls. When a newer build is out, the same page shows what's in it with UPDATE on top (Main.Update.cs).
/// The notes come with the game (game/patch_notes.json) and, for a newer build, from its manifest.
/// </summary>
public partial class Main
{
    private const string PatchNotesPath = "res://patch_notes.json";
    private const string AreaRow = "area:";

    private static readonly Lazy<IReadOnlyList<PatchNote>> OwnNotes = new(LoadPatchNotes);

    /// <summary>The build whose notes are open, or null for the list of builds. 0 is a local build's unnumbered entry.</summary>
    private int? _notesOpen;

    /// <summary>Opened from the main menu, so closing the page goes back there and not to Settings → HELP.</summary>
    private bool _notesFromMenu;

    /// <summary>Opened on one build by the game itself (after an update, or when one is out), so BACK closes the page and not just the build.</summary>
    private bool _notesDirect;

    /// <summary>The build that ran last time; everything after it is marked NEW while this game runs.</summary>
    private int _notesSeen;

    private bool _notesDue;

    private static IReadOnlyList<PatchNote> LoadPatchNotes()
    {
        try
        {
            return PatchNotes.Read(FileAccess.GetFileAsString(PatchNotesPath), ThisBuild.Build, ThisBuild.Date);
        }
        catch (JsonException ex)
        {
            GD.PushError($"[update] unreadable {PatchNotesPath}: {ex.Message}");
            return Array.Empty<PatchNote>();
        }
    }

    /// <summary>At startup: did an update bring this build? A first launch has nothing to compare with, so it isn't told.</summary>
    private void StartPatchNotes()
    {
        _notesSeen = _settings.LastBuild;
        if (!ThisBuild.IsDev || _settings.LastBuild == ThisBuild.Build)
        {
            return;
        }

        _notesDue = _settings.SetupDone && _settings.LastBuild < ThisBuild.Build && OwnNotes.Value.Any(n => n.Build == ThisBuild.Build);
        if (!_notesDue)
        {
            _settings.LastBuild = ThisBuild.Build;
            _settings.Save();
        }
    }

    /// <summary>Opens WHAT'S NEW the first time the main menu is up after an update.</summary>
    private void TickPatchNotes()
    {
        if (!_notesDue || _phase != Phase.Menu || Asking != null || ShotRequested)
        {
            return;
        }

        _notesDue = false;
        GD.Print($"[update] updated from build #{_notesSeen}: showing what's new");
        _settings.LastBuild = ThisBuild.Build; // only now: a game closed before the menu shows it next time
        _settings.Save();
        OpenPatchNotes(ThisBuild.Build, fromMenu: true);
    }

    /// <summary>Newest first: what's in a newer build that's out, then this game's own.</summary>
    private IReadOnlyList<PatchNote> AllNotes() =>
        NewerBuild is { } m ? PatchNotes.Coming(m, ThisBuild.Build).Concat(OwnNotes.Value).ToList() : OwnNotes.Value;

    private UpdateManifest? NewerBuild => _updater.State != UpdateState.UpToDate && _updater.Latest is { } m && m.Build > ThisBuild.Build ? m : null;

    private MenuEntry PatchNotesEntry() => new("notes", new MenuItem("PATCH NOTES",
        Hint: "What changed in this build and the ones before it. F2 on the main menu opens this too."), () => OpenPatchNotes(null, fromMenu: false));

    private void OpenPatchNotes(int? build, bool fromMenu)
    {
        _crowd.MenuConfirm();
        _notesFromMenu = fromMenu;
        _notesDirect = build != null;
        _phase = Phase.Settings;
        _settingsPage = SettingsPage.PatchNotes;
        ShowNotes(build);
    }

    private void ShowNotes(int? build)
    {
        _notesOpen = build;
        // On the first area, not on UPDATE: a page that opens by itself mustn't start an install on a press meant for the menu.
        _menuSel[Phase.Settings] = build is { } b && NoteOf(b) is { Groups.Count: > 0 } ? AreaRow + 0 : "";
    }

    private PatchNote? NoteOf(int build) => AllNotes().FirstOrDefault(n => n.Build == build);

    private void PatchNotesBack()
    {
        _crowd.MenuBack();
        if (_notesOpen is { } open && !_notesDirect)
        {
            _notesOpen = null;
            _menuSel[Phase.Settings] = "build:" + open;
            return;
        }

        _settingsPage = SettingsPage.Main;
        if (_notesFromMenu)
        {
            _notesFromMenu = false;
            _phase = Phase.Menu;
            return;
        }

        _settingsSection = "help";
        _menuSel[Phase.Settings] = "notes";
    }

    private List<MenuEntry> PatchNotesMenu()
    {
        var list = new List<MenuEntry>();
        if (_notesOpen is not { } build || NoteOf(build) is not { } note)
        {
            foreach (var n in AllNotes())
            {
                var b = n.Build;
                var badge = b > ThisBuild.Build && ThisBuild.IsDev ? "UPDATE" : b > _notesSeen && _notesSeen > 0 ? "NEW" : "";
                list.Add(new("build:" + b, new MenuItem(BuildName(n), n.ShortDate, $"{n.Title}. {n.Summary}", Badge: badge), () =>
                {
                    _crowd.MenuConfirm();
                    ShowNotes(b);
                }));
            }

            list.Add(new("back", new MenuItem("BACK"), PatchNotesBack));
            return list;
        }

        if (build > ThisBuild.Build && NewerBuild?.Build == build && UpdateEntry() is { } update)
        {
            list.Add(update);
        }

        for (var i = 0; i < note.Groups.Count; i++)
        {
            list.Add(new(AreaRow + i, new MenuItem(note.Groups[i].Area.ToUpperInvariant()), () => { }));
        }

        if (_notesDirect)
        {
            list.Add(new("builds", new MenuItem("EARLIER BUILDS", Hint: "What changed in the builds before this one."), () =>
            {
                _crowd.MenuConfirm();
                _notesDirect = false;
                ShowNotes(null);
            }));
        }

        list.Add(new("back", new MenuItem(_notesDirect ? build > ThisBuild.Build ? "NOT NOW" : "DONE" : "BACK"), PatchNotesBack));
        return list;
    }

    private static string BuildName(PatchNote n) => n.Build > 0 ? $"BUILD #{n.Build}" : "NEXT BUILD";

    private void PatchNotesHud(HudModel m)
    {
        m.SettingsNotes = null;
        if (_phase != Phase.Settings || _settingsPage != SettingsPage.PatchNotes || _notesOpen is not { } build || NoteOf(build) is not { } note)
        {
            return;
        }

        m.SettingsPage = _notesDirect ? "WHAT'S NEW" : BuildName(note);
        m.SettingsPageParent = _notesDirect ? BuildName(note) + (note.ShortDate.Length > 0 ? "  ·  " + note.ShortDate : "") : "PATCH NOTES";
        var id = _entries.Count > 0 ? _entries[Math.Clamp(SelectedIndex(_entries), 0, _entries.Count - 1)].Id : "";
        if (id.StartsWith(AreaRow, StringComparison.Ordinal) && int.TryParse(id.AsSpan(AreaRow.Length), out var at) && at < note.Groups.Count)
        {
            m.SettingsNotes = note.Groups[at].Items;
            m.SettingsNotesTitle = note.Title;
        }
    }
}
