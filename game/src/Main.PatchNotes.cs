using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Riffover.Game;
using Riffover.UI;
using Riffover.Update;

namespace Riffover;

/// <summary>
/// Patch notes, in a popover to read (Hud.Notes.cs). After an update the game opens it once, on the main menu; F2 there and
/// Settings → HELP → PATCH NOTES open it any time. Strum, ↑ ↓ or the wheel read on, into the builds before; Green or Enter
/// presses the button, Red or Esc closes. When a newer build is out it shows what's in it, with UPDATE NOW, and then how
/// the update is going: the download, its check, and the installer starting (Main.Update.cs, Update/Updater.cs).
/// The notes come with the game (game/patch_notes.json) and, for a newer build, from its manifest.
/// </summary>
public partial class Main
{
    private const string PatchNotesPath = "res://patch_notes.json";
    private static readonly Lazy<IReadOnlyList<PatchNote>> OwnNotes = new(LoadPatchNotes);

    /// <summary>The build that ran last time.</summary>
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
        if (!_notesDue || _phase != Phase.Menu || Asking != null || _notes != null || ShotRequested)
        {
            return;
        }

        _notesDue = false;
        GD.Print($"[update] updated from build #{_notesSeen}: showing what's new");
        _settings.LastBuild = ThisBuild.Build; // only now: a game closed before the menu shows it next time
        _settings.Save();
        OpenNotes(ThisBuild.Build);
    }

    /// <summary>Newest first: what's in a newer build that's out, then this game's own.</summary>
    private IReadOnlyList<PatchNote> AllNotes() =>
        NewerBuild is { } m ? PatchNotes.Coming(m, ThisBuild.Build).Concat(OwnNotes.Value).ToList() : OwnNotes.Value;

    private UpdateManifest? NewerBuild => _updater.State != UpdateState.UpToDate && _updater.Latest is { } m && m.Build > ThisBuild.Build ? m : null;

    private MenuEntry PatchNotesEntry() => new("notes", new MenuItem("PATCH NOTES",
        Hint: "What changed in this build and the ones before it. F2 on the main menu opens this too."), () => OpenNotes());

    /// <summary>The popover, over the screen it was opened on.</summary>
    private sealed class NotesSheet(IReadOnlyList<PatchNote> list, Phase phase)
    {
        public readonly IReadOnlyList<PatchNote> List = list;
        public readonly Phase Phase = phase;
        public bool OnPrimary;

        /// <summary>UPDATE was pressed here: its progress shows, and what went wrong.</summary>
        public bool Updating;
    }

    private NotesSheet? _notes;
    private bool _notesPointerWired;

    /// <summary>Opens the notes at <paramref name="from"/> (null: the newest there is), with the builds before it under them.</summary>
    private void OpenNotes(int? from = null)
    {
        var list = AllNotes().Where(n => from == null || n.Build <= from).ToList();
        if (list.Count == 0)
        {
            return;
        }

        if (!_notesPointerWired)
        {
            _notesPointerWired = true;
            _hud.NotesPointer += OnNotesPointer;
        }

        // Never on UPDATE: a popover that opens by itself mustn't start an install on a press meant for the menu.
        _notes = new NotesSheet(list, _phase);
        _crowd.MenuConfirm();
    }

    /// <summary>UPDATE: downloads and installs, saying how it goes in the popover, with the new build's notes to read meanwhile.</summary>
    private void StartUpdate()
    {
        if (!Updater.CanInstallInPlace && !ShotRequested)
        {
            _notes = null;
            OS.ShellOpen(Updater.DownloadPage);
            Toast("Get the new build", "riffover.com/download is open in your browser.");
            return;
        }

        if (_notes == null)
        {
            OpenNotes(NewerBuild?.Build);
        }

        if (_notes is { } notes)
        {
            notes.Updating = true;
            _updater.Install(() => GetTree().Quit());
        }
    }

    /// <summary>The newer build these notes are about can be installed from here.</summary>
    private bool NotesOfferUpdate => _notes is { } n && n.List[0].Build > ThisBuild.Build && NewerBuild?.Build == n.List[0].Build;

    /// <summary>A song started underneath (a room's): the popover goes, and so does a download, which would end in the game closing.</summary>
    private void TickNotes()
    {
        if (_notes != null && _notes.Phase != _phase)
        {
            _updater.Cancel();
            _notes = null;
        }
    }

    private NotesView? NotesNow()
    {
        if (_notes is not { } n)
        {
            return null;
        }

        var eyebrow = (NotesOfferUpdate ? "NEW BUILD OUT" : "WHAT'S NEW") + "  ·  " + Hud.NameOf(n.List[0]);
        if (n.Updating)
        {
            switch (_updater.State)
            {
                case UpdateState.Downloading:
                    var mb = _updater.TotalBytes > 0 ? $"{_updater.ReceivedBytes / 1e6:0} of {_updater.TotalBytes / 1e6:0} MB" : "Starting…";
                    return new NotesView(eyebrow, n.List, "", "CANCEL", false, new UpdateProgress($"DOWNLOADING  {_updater.Progress * 100:0}%", mb, _updater.Progress));
                case UpdateState.Verifying:
                    return new NotesView(eyebrow, n.List, "", "CANCEL", false, new UpdateProgress("CHECKING THE DOWNLOAD", "Almost there.", -1));
                case UpdateState.Installing:
                    return new NotesView(eyebrow, n.List, "", "", false, new UpdateProgress("STARTING THE INSTALLER",
                        "Windows checks it first, which can take a minute. Riffover then closes and comes back by itself.", -1));
                case UpdateState.Failed:
                    return new NotesView(eyebrow, n.List, "TRY AGAIN", "NOT NOW", n.OnPrimary, Error: $"The update didn't work: {_updater.Error}.");
            }
        }

        return NotesOfferUpdate
            ? new NotesView(eyebrow, n.List, Updater.CanInstallInPlace || ShotRequested ? "UPDATE NOW" : "DOWNLOAD", "NOT NOW", n.OnPrimary)
            : new NotesView(eyebrow, n.List, "", "DONE", false);
    }

    private void NotesSelect(bool primary)
    {
        if (_notes is { } n && n.OnPrimary != primary && NotesNow() is { Primary.Length: > 0 })
        {
            n.OnPrimary = primary;
            _crowd.MenuMove();
        }
    }

    private void NotesChoose()
    {
        if (NotesNow() is { Primary.Length: > 0, OnPrimary: true })
        {
            _crowd.MenuConfirm();
            StartUpdate();
            return;
        }

        NotesBack();
    }

    /// <summary>Closes the popover; while it downloads, stops that first. Once the installer is starting there's no way back.</summary>
    private void NotesBack()
    {
        if (_notes is not { } n || (n.Updating && _updater.State == UpdateState.Installing))
        {
            return;
        }

        _crowd.MenuBack();
        if (n.Updating && _updater.State is UpdateState.Downloading or UpdateState.Verifying)
        {
            _updater.Cancel();
            n.Updating = n.OnPrimary = false;
            return;
        }

        _notes = null;
    }

    private void OnNotesPointer(NotesPointerKind kind)
    {
        switch (kind)
        {
            case NotesPointerKind.HoverPrimary or NotesPointerKind.HoverSecondary:
                NotesSelect(kind == NotesPointerKind.HoverPrimary);
                break;
            case NotesPointerKind.Primary when _notes != null:
                _notes.OnPrimary = true;
                NotesChoose();
                break;
            case NotesPointerKind.Secondary:
                NotesBack();
                break;
            case NotesPointerKind.Outside when NotesNow() is { Progress: null }: // a stray click doesn't stop a download
                NotesBack();
                break;
        }
    }

    /// <summary>Godot's input while the notes are open. True when it was theirs (everything but the mouse).</summary>
    private bool HandleNotesInput(InputEvent e, double now)
    {
        if (_notes == null || e is InputEventMouse)
        {
            return false;
        }

        switch (e)
        {
            case InputEventKey { Pressed: true } key:
                switch (key.PhysicalKeycode)
                {
                    case Key.Up or Key.Down:
                        _hud.ScrollNotes(key.PhysicalKeycode == Key.Up ? -NotesStep : NotesStep);
                        break;
                    case Key.Pageup or Key.Pagedown:
                        _hud.ScrollNotes(key.PhysicalKeycode == Key.Pageup ? -NotesPage : NotesPage);
                        break;
                    case Key.Home or Key.End:
                        _hud.ScrollNotes(key.PhysicalKeycode == Key.Home ? -1e6f : 1e6f);
                        break;
                    case Key.Left or Key.Right:
                        NotesSelect(key.PhysicalKeycode == Key.Right);
                        break;
                    case Key.Tab when !key.Echo:
                        NotesSelect(!_notes.OnPrimary);
                        break;
                    case Key.Enter or Key.KpEnter or Key.Space when !key.Echo && !key.AltPressed:
                        NotesChoose();
                        break;
                    case Key.Escape or Key.Backspace or Key.F2 when !key.Echo:
                        NotesBack();
                        break;
                    default:
                        HandleGlobalKey(key); // fullscreen, the debug line: never the menu underneath
                        break;
                }

                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back }:
                NotesBack();
                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start }:
                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadLeft or JoyButton.DpadRight } pad when !FretOrStrumButton(pad.ButtonIndex):
                NotesSelect(pad.ButtonIndex == JoyButton.DpadRight);
                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown } pad when !FretOrStrumButton(pad.ButtonIndex) && !IsDrumDevice(pad.Device):
                _hud.ScrollNotes(pad.ButtonIndex == JoyButton.DpadUp ? -NotesStep : NotesStep);
                return true;
        }

        if (e is InputEventJoypadButton or InputEventJoypadMotion)
        {
            _controls.Handle(e, now); // frets and strums come back through NotesPad
        }

        return true;
    }

    private const float NotesStep = 80, NotesPage = 300;

    private void NotesPad(PlayInput input)
    {
        if (!input.FromGuitar)
        {
            return;
        }

        switch (input.Kind)
        {
            case PlayInputKind.Strum:
                _hud.ScrollNotes(input.Lane < 0 ? -NotesStep : NotesStep);
                break;
            case PlayInputKind.FretDown when input.Lane == 0:
                NotesChoose();
                break;
            case PlayInputKind.FretDown when input.Lane == 1:
                NotesBack();
                break;
            case PlayInputKind.FretDown when input.Lane is 2 or 3:
                NotesSelect(input.Lane == 3);
                break;
        }
    }

    private void ApplyNotesToHud(HudModel m, bool guitar)
    {
        m.Notes = NotesNow();
        if (m.Notes is not { } n)
        {
            return;
        }

        var press = n.Primary.Length > 0 && n.OnPrimary ? n.Primary : n.Secondary;
        press = press.Length > 0 ? press[0] + press[1..].ToLowerInvariant() : "";
        var prompts = new List<Prompt> { new(guitar ? "strum" : "↑↓", "Read on") };
        if (n.Primary.Length > 0)
        {
            prompts.Add(new Prompt(guitar ? "yellow" : "◀▶", "Choose"));
        }

        if (press.Length > 0)
        {
            prompts.Add(new Prompt(guitar ? "green" : "Enter", press));
            if (n.Progress == null)
            {
                prompts.Add(new Prompt(guitar ? "red" : "Esc", "Close"));
            }
        }

        m.Prompts = prompts;
        m.Help = "";
    }
}
