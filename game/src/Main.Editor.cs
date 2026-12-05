using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Bridge;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Stage;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// The chart editor: the song's chart on the game's own highway, paused, with the strike line as the cursor. It edits
/// the chart, never the music. The audio is the song's own file when Riffover has one (exact pause and seek); otherwise
/// the music app plays it, the same as AUTO CHART and RECORD. Step along the beat grid at the snap, toggle gems with the
/// frets, play from any spot (frets then place notes as it plays), TEST FROM HERE on stage, and SAVE AS A VERSION; Hard,
/// Medium and Easy are made from the Expert you edit unless you keep the ones it has. The model is Charts/ChartEdit.cs.
/// </summary>
public partial class Main
{
    private sealed class EditSession
    {
        public required SongEntry Song { get; init; }

        /// <summary>The chart as opened: its beat grid (edited with the grid tools) and everything that isn't this part's notes.</summary>
        public required Chart Chart { get; init; }

        public required Instrument Instrument { get; init; }
        public required ChartEdit Edit { get; set; }
        public required Part PartBefore { get; init; }

        public bool Playing { get; set; }
        public bool Testing { get; set; }

        /// <summary>Hard, Medium and Easy made from the edited Expert on save, or kept as they are.</summary>
        public bool KeepLower { get; set; }

        public bool GridChanged { get; set; }
        public int? SavedAs { get; set; }

        /// <summary>LEAVE with unsaved changes: the menu asks first.</summary>
        public bool LeaveArmed { get; set; }

        public bool Dirty => Edit.Dirty || GridChanged;
    }

    private EditSession? _edit;

    /// <summary>The EDIT row on a song's pages: open the version PLAY uses in the editor.</summary>
    private MenuEntry EditEntry(SongEntry? song, MediaSnapshot snap, string id = "edit", string label = "EDIT IT")
    {
        if (song == null)
        {
            return new MenuEntry(id, new MenuItem(label, Hint: "Adding it to your setlist…", Enabled: false));
        }

        if (SongHasOwnAudio(song) || (snap.HasTrack && snap.TimelineOk && snap.CanSeek && KeyOf(snap) == song.TrackKey))
        {
            return new MenuEntry(id, new MenuItem(label,
                Hint: $"Open the version PLAY uses in the chart editor, on the highway: step through “{Short(song.Title)}” at the snap, toggle gems with your frets, play it from any spot and TEST FROM HERE. Saving makes a new version; the one you have stays."),
                () => OpenEditor(song, snap));
        }

        if (snap.HasTrack && KeyOf(snap) == song.TrackKey && !snap.CanSeek)
        {
            return new MenuEntry(id, new MenuItem(label, "CAN'T SEEK",
                $"{AppLabel(snap, capital: true)} doesn't let Riffover jump around the song, which the editor needs. Try a desktop player.", Enabled: false));
        }

        return new MenuEntry(id, new MenuItem(label, "PLAY IT FIRST",
            $"The editor plays the song through your music app: play “{Short(song.Title)}” there, and this opens it right here. (Songs with their own audio open straight away.)", Enabled: false));
    }

    private void OpenEditor(SongEntry song, MediaSnapshot snap)
    {
        var chart = ChartLibrary.TryLoad(song.Path, out var error);
        if (chart == null)
        {
            Toast("Couldn't open the chart", error ?? "");
            return;
        }

        var instrument = chart.Has(MyPart.Instrument) ? MyPart.Instrument : chart.Instruments.FirstOrDefault();
        if (chart.Beats.Count < 2)
        {
            var beat = 60.0 / Math.Clamp(chart.Bpm, 40, 240);
            chart.Beats = Enumerable.Range(0, (int)(Math.Max(chart.DurationSec, 30) / beat) + 8).Select(i => i * beat).ToList();
        }

        // The song's own audio, or the music app (already on this song: the row checked).
        if (CatalogSongFor(song.TrackKey) is { } downloaded)
        {
            if (!ActivateLocal(downloaded))
            {
                return;
            }
        }
        else if (ImportedStemsFor(song) != null)
        {
            PrefetchStems(song);
            if (!(PlayingLocal && _localImported == song.Provenance!.ImportedFrom))
            {
                ActivateImported(song); // when the stems are loaded; otherwise playing waits for them
            }
        }
        else
        {
            _bridge.LockedAppId = snap.AppId;
            if (snap.State == PlaybackState.Playing)
            {
                _ = _bridge.PauseAsync();
            }
        }

        var duration = Math.Max(chart.DurationSec, snap.DurationSec);
        _edit = new EditSession
        {
            Song = song,
            Chart = chart,
            Instrument = instrument,
            PartBefore = MyPart,
            Edit = new ChartEdit(chart.NotesFor(instrument, Difficulty.Expert), chart.BeatAt, chart.TimeAt, duration > 0 ? duration : 600),
            // Hand-made charts often have lower difficulties written by hand: keep them unless asked.
            KeepLower = song.Provenance is { Origin: ChartOrigin.Authored } && song.Provenance.Generator == null,
        };
        Player1.Part = new Part(instrument, Difficulty.Expert);
        _chart = chart;
        _songKey = song.TrackKey;
        _songSnap = snap with { Title = song.Title, Artist = song.Artist };
        _playingVersion = null;
        _judge.Load(Array.Empty<Note>(), 0);
        _zones.Clear();
        _barLines = chart.Beats.ToList();
        _results = null;
        _edit.Edit.MoveTo(Math.Max(0, chart.NotesFor(instrument, Difficulty.Expert).FirstOrDefault()?.T ?? 0));
        ParkEditorClock();
        _phase = Phase.Editor;
        GD.Print($"[editor] {song.TrackKey}: {instrument} expert, {_edit.Edit.Notes.Count} notes, {(PlayingLocal ? "own audio" : $"via {snap.AppName}")}");
    }

    /// <summary>Paused: the clock sits on the cursor, so the highway shows it at the strike line.</summary>
    /// <remarks>A hair before the cursor: the highway only draws gems still ahead of the clock, and the ones at the cursor belong on the line.</remarks>
    private void ParkEditorClock() => _clock.Set(_edit!.Edit.Cursor + OffsetSec - 0.015, Now, running: false);

    private void TickEditor(MediaSnapshot snap, double now)
    {
        var edit = _edit!;
        PollGuitarExtras();
        DrainEditorInputs();
        if (!edit.Playing)
        {
            ParkEditorClock();
            return;
        }

        _clock.Observe(snap, now, DateTimeOffset.UtcNow);
        var t = SongTimeAt(now);
        if (snap.State is PlaybackState.Stopped || (edit.Edit.Duration > 0 && t >= edit.Edit.Duration - 0.2))
        {
            StopEditorPlayback();
        }
    }

    /// <summary>Guitar and pad inputs in the editor: strum steps, frets toggle gems (or place them while it plays).</summary>
    private void DrainEditorInputs()
    {
        var edit = _edit!;
        while (_controls.TryDequeue(out var input))
        {
            if (!input.FromGuitar)
            {
                continue; // the keyboard is read as keys (HandleEditorKey)
            }

            switch (input.Kind)
            {
                case PlayInputKind.Strum when !edit.Playing:
                    edit.Edit.Step(input.Lane < 0 ? 1 : -1); // strum up: further up the highway
                    break;
                case PlayInputKind.FretDown when input.Lane is >= 0 and < Controls.LaneCount:
                    EditorFret(input.Lane, SongTimeAt(input.LocalTime));
                    break;
            }
        }

        // Holding the strum bar keeps stepping, like holding an arrow key.
        if (_controls.StrumRepeat(Now) is var held and not 0 && !edit.Playing)
        {
            edit.Edit.Step(held < 0 ? 1 : -1);
        }
    }

    private void EditorFret(int lane, double at)
    {
        var edit = _edit!;
        if (edit.Playing)
        {
            edit.Edit.Place(lane, at);
        }
        else
        {
            edit.Edit.Toggle(lane);
        }

        _stage.Hit(lane);
    }

    /// <summary>Keys and pad buttons in the editor. Everything but the guitar's frets and strum, which go through Controls.</summary>
    private bool HandleEditorInput(InputEvent e, double now)
    {
        var edit = _edit!;
        switch (e)
        {
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start }:
                ToggleEditorPlayback();
                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back }:
                OpenEditorMenu();
                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadLeft or JoyButton.DpadRight } d:
                edit.Edit.ChangeSnap(d.ButtonIndex == JoyButton.DpadRight ? 1 : -1);
                return true;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel when !edit.Playing:
                edit.Edit.Step(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
                return true;
            case InputEventKey { Pressed: true } key:
                return HandleEditorKey(key, now);
            case InputEventKey:
                return true; // key ups: nothing (the keyboard never reaches Controls here)
        }

        return false;
    }

    private bool HandleEditorKey(InputEventKey key, double now)
    {
        var edit = _edit!;
        var e = edit.Edit;
        var ctrl = key.CtrlPressed || key.MetaPressed;
        var shift = key.ShiftPressed;
        switch (key.PhysicalKeycode)
        {
            case Key.Escape:
                OpenEditorMenu();
                return true;
            case Key.Space when !key.Echo:
                ToggleEditorPlayback();
                return true;
            case Key.Z when ctrl:
                Toast(shift ? e.Redo() ? "Redone" : "Nothing to redo" : e.Undo() ? "Undone" : "Nothing to undo", "");
                return true;
            case Key.Y when ctrl:
                Toast(e.Redo() ? "Redone" : "Nothing to redo", "");
                return true;
            case Key.S when ctrl:
                SaveEdit();
                return true;
        }

        if (edit.Playing)
        {
            // While it plays, frets place gems at the snap nearest when they're pressed.
            if (!key.Echo && FretKey(key.PhysicalKeycode) is { } live)
            {
                EditorFret(live, SongTimeAt(now));
            }

            return true;
        }

        switch (key.PhysicalKeycode)
        {
            case Key.Up when shift:
                e.Sustain(1);
                break;
            case Key.Down when shift:
                e.Sustain(-1);
                break;
            case Key.Up when ctrl:
                e.JumpToNote(1);
                break;
            case Key.Down when ctrl:
                e.JumpToNote(-1);
                break;
            case Key.Up:
                e.Step(1);
                break;
            case Key.Down:
                e.Step(-1);
                break;
            case Key.Pageup:
                e.StepBars(1);
                break;
            case Key.Pagedown:
                e.StepBars(-1);
                break;
            case Key.Home:
                e.MoveTo(0);
                break;
            case Key.End:
                e.MoveTo(e.Notes.Count > 0 ? e.Notes[^1].T : 0);
                break;
            case Key.Left:
                e.ChangeSnap(-1);
                break;
            case Key.Right:
                e.ChangeSnap(1);
                break;
            case Key.O or Key.Key0 when !key.Echo && edit.Instrument != Instrument.Drums:
                e.ToggleOpen();
                break;
            case Key.H when !key.Echo && edit.Instrument != Instrument.Drums:
                e.ToggleHopo();
                break;
            case Key.Delete or Key.Backspace:
                e.DeleteAtCursor();
                break;
            case Key.T when !key.Echo:
                TestFromHere();
                break;
            default:
                if (!key.Echo && FretKey(key.PhysicalKeycode) is { } lane)
                {
                    EditorFret(lane, e.Cursor);
                }

                break;
        }

        return true;
    }

    /// <summary>A–G and 1–5 are the five frets.</summary>
    private static int? FretKey(Key key) => key switch
    {
        Key.A or Key.Key1 => 0,
        Key.S or Key.Key2 => 1,
        Key.D or Key.Key3 => 2,
        Key.F or Key.Key4 => 3,
        Key.G or Key.Key5 => 4,
        _ => null,
    };

    private void ToggleEditorPlayback()
    {
        if (_edit!.Playing)
        {
            StopEditorPlayback();
        }
        else
        {
            StartEditorPlayback();
        }
    }

    /// <summary>Plays from a beat before the cursor; the highway scrolls with the song.</summary>
    private void StartEditorPlayback()
    {
        var edit = _edit!;
        if (_stemLoad is { Task.IsCompleted: false } && !PlayingLocal)
        {
            Toast("Loading the song's audio…", "Press play again in a moment.");
            return;
        }

        if (_stemLoad is { Task.IsCompleted: true } && ImportedStemsFor(edit.Song) != null && !PlayingLocal)
        {
            ActivateImported(edit.Song);
        }

        var from = Math.Max(0, edit.Chart.TimeAt(edit.Chart.BeatAt(edit.Edit.Cursor) - 1));
        var position = Math.Max(0, from + OffsetSec);
        var bridge = _bridge;
        _ = Task.Run(async () =>
        {
            await bridge.SeekAsync(position);
            await bridge.PlayAsync();
        });
        _clock.Set(position, Now, running: true);
        edit.Playing = true;
        _controls.ClearQueue();
    }

    /// <summary>Stops where it is: the cursor lands on the snap nearest the stop.</summary>
    private void StopEditorPlayback()
    {
        var edit = _edit!;
        _ = _bridge.PauseAsync();
        edit.Playing = false;
        edit.Edit.MoveTo(SongTimeAt(Now));
        ParkEditorClock();
    }

    /// <summary>The stage in the editor: the part's notes around the cursor, the ones at the cursor lit up blue.</summary>
    private void EditorStageViews(double t)
    {
        var edit = _edit!;
        var drums = edit.Instrument == Instrument.Drums;
        foreach (var n in edit.Edit.Notes)
        {
            if (n.T + n.Len < t - 0.6 || n.T > t + 4.0)
            {
                continue;
            }

            var atCursor = !edit.Playing && Math.Abs(n.T - edit.Edit.Cursor) <= 0.012;
            _gemViews.Add(new GemView(n.T, n.Lane, n.Len, Missed: false, Sustaining: false, Hopo: n.Hopo, Surge: atCursor,
                Open: n.Open && !drums, Tap: n.Tap, Cymbal: drums && n.Cymbal, Accent: drums && n.Accent, Ghost: drums && n.Ghost));
        }
    }

    // --- The editor's menu (the pause screen) ------------------------------------

    private void OpenEditorMenu()
    {
        var edit = _edit!;
        if (edit.Playing)
        {
            StopEditorPlayback();
        }

        edit.LeaveArmed = false;
        _phase = Phase.Paused;
        _menuSel.Remove(Phase.Paused);
    }

    private void ResumeEditor()
    {
        _edit!.LeaveArmed = false;
        _phase = Phase.Editor;
        _controls.ClearQueue();
    }

    private List<MenuEntry> EditMenu()
    {
        var edit = _edit!;
        var e = edit.Edit;
        var list = new List<MenuEntry>();
        if (edit.LeaveArmed)
        {
            list.Add(new MenuEntry("stay", new MenuItem("KEEP EDITING", Hint: "Back to the chart."), ResumeEditor));
            list.Add(new MenuEntry("leave", new MenuItem("DISCARD CHANGES", Hint: "Leave the editor. What you changed since you last saved is thrown away; the song's versions stay as they are."), LeaveEditor));
            return list;
        }

        list.Add(new MenuEntry("resume", new MenuItem("KEEP EDITING", Hint: "Back to the chart, where you were."), ResumeEditor));
        list.Add(new MenuEntry("save", edit.Dirty
            ? new MenuItem("SAVE AS A VERSION", "UNSAVED",
                $"Keep this as a new version of “{Short(edit.Song.Title)}”: the Expert you edited{(edit.KeepLower ? ", with Hard, Medium and Easy as they were" : ", with Hard, Medium and Easy made from it")}. PLAY uses it from now on; the version you started from stays in VERSIONS.")
            : new MenuItem("SAVE AS A VERSION", edit.SavedAs is { } v ? $"SAVED · VERSION {v}" : "NO CHANGES", edit.SavedAs != null ? "Saved. Keep editing and save again for another version." : "Nothing changed yet.", Enabled: false),
            SaveEdit));
        list.Add(new MenuEntry("test", new MenuItem("TEST FROM HERE", "", "Play it on stage from a bar before the cursor, notes judged like a run (no score kept). Stop with Esc and you're back at the cursor."), TestFromHere));
        list.Add(new MenuEntry("undo", new MenuItem("UNDO", "", "Take back the last change (Ctrl+Z).", Enabled: e.CanUndo), () => e.Undo()));
        list.Add(new MenuEntry("redo", new MenuItem("REDO", "", "Put it back (Ctrl+Y).", Enabled: e.CanRedo), () => e.Redo()));
        list.Add(new MenuEntry("snap", new MenuItem("SNAP", e.SnapLabel, "How far each step moves and where gems land: from quarter notes (1/4) to thirty-seconds (1/32), triplets included. ◀ ▶ to change.", Adjustable: true),
            null, d => e.ChangeSnap(d)));
        if (edit.Instrument != Instrument.Drums || edit.Chart.Difficulties(edit.Instrument).Count > 1)
        {
            list.Add(new MenuEntry("lower", new MenuItem("LOWER DIFFICULTIES", edit.KeepLower ? "KEEP AS THEY ARE" : "MAKE FROM EXPERT",
                edit.KeepLower
                    ? "Hard, Medium and Easy stay as they were: only Expert changes."
                    : "Hard, Medium and Easy are made fresh from the Expert you edited when you save: on-beat notes and holds first, fewer chords and lanes on the way down.",
                Adjustable: true), () => edit.KeepLower = !edit.KeepLower, _ => edit.KeepLower = !edit.KeepLower));
        }

        list.Add(new MenuEntry("grid", new MenuItem("BEAT GRID", $"{60 / edit.Chart.BeatLengthAt(e.Cursor):0} BPM",
            "If the beat lines don't sit on the song's beat: ◀ halves the grid (half tempo), ▶ doubles it. Notes keep their times.", Adjustable: true), null, d => ChangeGrid(d)));
        list.Add(new MenuEntry("nudge", new MenuItem("NUDGE GRID", "", "Slide every beat line 10 ms earlier (◀) or later (▶), until the click lands on the beat. Notes keep their times.", Adjustable: true),
            null, d => NudgeGrid(d * 0.01)));
        list.Add(new MenuEntry("leave", new MenuItem("LEAVE", edit.Dirty ? "UNSAVED" : "", edit.Dirty ? "Leave the editor (it asks first: you have unsaved changes)." : "Back to the song's page."),
            () =>
            {
                if (edit.Dirty)
                {
                    edit.LeaveArmed = true;
                    _menuSel[Phase.Paused] = "stay";
                }
                else
                {
                    LeaveEditor();
                }
            }));
        return list;
    }

    /// <summary>Halves (−) or doubles (+) the beat grid: every other beat line, or one between each.</summary>
    private void ChangeGrid(int dir)
    {
        var edit = _edit!;
        var beats = edit.Chart.Beats;
        if (dir < 0 && beats.Count > 8)
        {
            edit.Chart.Beats = beats.Where((_, i) => i % 2 == 0).ToList();
        }
        else if (dir > 0 && edit.Chart.BeatLengthAt(edit.Edit.Cursor) > 0.25)
        {
            var doubled = new List<double>(beats.Count * 2);
            for (var i = 0; i < beats.Count; i++)
            {
                doubled.Add(beats[i]);
                if (i + 1 < beats.Count)
                {
                    doubled.Add((beats[i] + beats[i + 1]) / 2);
                }
            }

            edit.Chart.Beats = doubled;
        }
        else
        {
            return;
        }

        edit.Chart.Bpm = 60 / edit.Chart.BeatLengthAt(edit.Edit.Cursor);
        RegridEditor();
    }

    private void NudgeGrid(double sec)
    {
        var edit = _edit!;
        edit.Chart.Beats = edit.Chart.Beats.Select(b => Math.Round(b + sec, 4)).ToList();
        edit.Chart.ChartStartSec = Math.Max(0, edit.Chart.ChartStartSec + sec);
        RegridEditor();
    }

    /// <summary>The grid changed: the model follows it (keeping its notes, cursor and undo is reset) and the highway redraws its lines.</summary>
    private void RegridEditor()
    {
        var edit = _edit!;
        var cursor = edit.Edit.Cursor;
        var snap = edit.Edit.Snap;
        edit.Edit = new ChartEdit(edit.Edit.Notes, edit.Chart.BeatAt, edit.Chart.TimeAt, edit.Edit.Duration);
        edit.Edit.ChangeSnap(snap - edit.Edit.Snap);
        edit.Edit.MoveTo(cursor, snap: false);
        edit.GridChanged = true;
        _barLines = edit.Chart.Beats.ToList();
    }

    private void LeaveEditor()
    {
        var edit = _edit!;
        _ = _bridge.PauseAsync();
        EndEditor();
        _phase = Phase.Studio;
        _studioLearn = false;
        _chartsList = false;
        _versionOpen = null;
        if (SongByKey(edit.Song.TrackKey) is { } song && CanVersion(song))
        {
            _studioMade = null;
            _versionsKey = song.TrackKey;
        }
        else
        {
            _studioMade = (edit.Song.TrackKey, edit.Song.Title);
        }

        _menuSel[Phase.Studio] = "edit";
    }

    /// <summary>The editor is closed: the player's part comes back, and the music app is followed freely again.</summary>
    private void EndEditor()
    {
        if (_edit is not { } edit)
        {
            return;
        }

        Player1.Part = edit.PartBefore;
        _edit = null;
        _chart = null;
        _barLines = null;
        _clock.Reset();
        _bridge.LockedAppId = null;
        DeactivateLocal();
    }

    // --- TEST FROM HERE ------------------------------------------------------------

    /// <summary>Plays the chart as edited on stage, from a bar before the cursor, judged like a run but never scored.</summary>
    private void TestFromHere()
    {
        var edit = _edit!;
        if (edit.Playing)
        {
            StopEditorPlayback();
        }

        if (edit.Edit.Notes.Count == 0)
        {
            Toast("Nothing to test yet", "Add some notes first.");
            return;
        }

        var test = new Chart
        {
            Title = edit.Chart.Title,
            Artist = edit.Chart.Artist,
            DurationSec = edit.Chart.DurationSec,
            Bpm = edit.Chart.Bpm,
            Beats = edit.Chart.Beats,
            TimeSignatures = edit.Chart.TimeSignatures,
            HopoThreshold = edit.Chart.HopoThreshold,
            Drums = edit.Instrument == Instrument.Drums ? edit.Chart.Drums ?? DrumKit.FourLane : null,
        };
        test.Parts[Chart.Key(edit.Instrument)] = new() { [Chart.Key(Difficulty.Expert)] = edit.Edit.Notes.Select(n => n.Clone()).ToList() };
        var from = Math.Max(0, edit.Chart.TimeAt(edit.Chart.BeatAt(edit.Edit.Cursor) - 4));
        edit.Testing = true;
        _chart = test;
        Player1.Part = new Part(edit.Instrument, Difficulty.Expert);
        _barLines = null;
        LoadJudge(from);
        _health.Reset(Difficulty.Expert);
        _failPending = false;
        _clock.Set(from + OffsetSec, Now, running: false);
        GD.Print($"[editor] test from {from:0.00}s");
        BeginResume(); // pause, seek to the clock, count in, play
    }

    /// <summary>The test is over (Esc, the song ended, or the app paused): back to the editor at the cursor.</summary>
    private void EndTest()
    {
        var edit = _edit!;
        _ = _bridge.PauseAsync();
        var hits = _judge.Hits;
        var playable = _judge.Notes.Count(n => n.Hit || n.Missed);
        _crowd.StopMurmur(0.2f);
        _judge.Load(Array.Empty<Note>(), 0);
        _zones.Clear();
        _chart = edit.Chart;
        _barLines = edit.Chart.Beats.ToList();
        edit.Testing = false;
        _resuming = false;
        _controls.ClearQueue();
        _phase = Phase.Editor;
        ParkEditorClock();
        if (playable > 0)
        {
            Toast($"Hit {hits} of {playable}", "Back at the cursor. TEST FROM HERE again with T.");
        }
    }

    // --- Saving --------------------------------------------------------------------

    private void SaveEdit()
    {
        var edit = _edit!;
        if (!edit.Dirty)
        {
            Toast("Nothing to save", "No changes since you opened it or last saved.");
            return;
        }

        try
        {
            var song = edit.Song;
            KeepCurrentVersion(song); // the version it started from stays

            var chart = ChartLibrary.TryLoad(song.Path, out var error) ?? throw new InvalidOperationException(error ?? "couldn't read the chart");
            chart.Beats = edit.Chart.Beats.ToList();
            chart.Bpm = edit.Chart.Bpm;
            chart.ChartStartSec = edit.Chart.ChartStartSec;
            var key = Chart.Key(edit.Instrument);
            var drums = edit.Instrument == Instrument.Drums;
            var notes = edit.Edit.Notes.Select(n => n.Clone()).ToList();
            if (edit.KeepLower && chart.Parts.TryGetValue(key, out var existing))
            {
                existing[Chart.Key(Difficulty.Expert)] = notes;
            }
            else
            {
                chart.Parts[key] = ChartReducer.Difficulties(notes, chart.BeatAt, drums);
            }

            chart.Surge?.Remove(key); // phrases are planned again for the new notes
            if (chart.Meta?.GetValueOrDefault("loading_phrase")?.StartsWith("Generated by Riffover", StringComparison.Ordinal) == true)
            {
                chart.Meta.Remove("loading_phrase");
            }

            chart.Provenance = new Provenance
            {
                Origin = ChartOrigin.Authored,
                Generator = new GeneratorInfo { Id = ChartEdit.GeneratorId, Game = GameVersion },
                Source = chart.Provenance?.Source ?? new SourceMedia { Title = song.Title, Artist = song.Artist, DurationSec = song.DurationSec },
                CreatedAt = DateTime.UtcNow,
                Author = _account.SignedIn ? _account.DisplayName : chart.Provenance?.Author,
                ListingId = chart.Provenance?.ListingId,
            };

            var path = SongLibrary.LearnPath(song, song.Artist, song.Title, song.DurationSec, song.TrackKey);
            ChartLibrary.Save(chart, path);
            var version = ChartVersions.SaveCurrent(path, VersionHow.Edit);
            VersionsChanged();
            _libraryDirty = true;
            RefreshLibrary();
            edit.Edit.MarkSaved();
            edit.GridChanged = false;
            edit.SavedAs = version?.Number;
            _crowd.MenuConfirm();
            Toast(version != null ? $"Saved as version {version.Number}" : "Saved", $"“{Short(song.Title)}” plays it now. The version you started from is in VERSIONS.");
            GD.Print($"[editor] saved {song.TrackKey} as version {version?.Number} ({notes.Count} expert notes) in {path}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[editor] couldn't save: {ex}");
            Toast("Couldn't save", ex.Message);
        }
    }
}
