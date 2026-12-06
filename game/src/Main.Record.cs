using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Bridge;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Stage;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// RECORD: riff over a song and Riffover writes down what you play. A take runs like a song (cue, count-in, the stage)
/// but nothing is judged: every strum, chord, hold, hammer-on and drum hit becomes a note (Charts/TakeRecorder.cs), and
/// what you play rises up the highway behind the strike line. When the take ends (the song ends, or STOP TAKE in the
/// pause menu) STUDIO shows the TAKE page: SAVE AS A VERSION, TRY AGAIN, and every take of this sitting to choose from.
/// A saved take is a version like any other, with Hard, Medium and Easy made from it (Charts/ChartReducer.cs).
/// </summary>
public partial class Main
{
    private sealed class RecordedTake
    {
        public required int Number { get; init; }
        public required List<Note> Notes { get; init; }
        public required int Count { get; init; }
        public required double Length { get; init; }
        public required Instrument Instrument { get; init; }

        /// <summary>The version it was saved as, once it is.</summary>
        public int? SavedAs { get; set; }
    }

    private sealed class RecordSession
    {
        public required string Key { get; init; }
        public required string Title { get; init; }
        public required string Artist { get; init; }

        /// <summary>The song's chart when it has one: its beat grid (count-in, beat lines, LINE UP NOTES) and the guide notes.</summary>
        public Chart? Guide { get; set; }

        /// <summary>What the music app reported when RECORD started (a song not in the setlist yet is saved from it).</summary>
        public required MediaSnapshot Source { get; init; }

        public required Part PartBefore { get; init; }
        public bool ShowGuide { get; set; }
        public List<RecordedTake> Takes { get; } = new();
        public int Current { get; set; } = -1;
        public TakeRecorder? Live { get; set; }

        /// <summary>The TAKE page is open (between takes).</summary>
        public bool Reviewing { get; set; }

        /// <summary>0 off, 1 gentle, 2 tight.</summary>
        public int LineUp { get; set; }

        /// <summary>Where BACK returns: a song's versions page, or CREATE.</summary>
        public string? ReturnToVersions { get; init; }

        public RecordedTake? Take => Current >= 0 && Current < Takes.Count ? Takes[Current] : null;

        public bool HasGrid => Guide is { Beats.Count: >= 2 };
    }

    private RecordSession? _rec;

    private bool Recording => _rec is { Reviewing: false };

    private static readonly string[] LineUpNames = { "OFF", "GENTLE", "TIGHT" };

    /// <summary>The RECORD row: on CREATE (what the music app plays) and on a song's pages (RECORD OVER IT, with the song's chart as a guide).</summary>
    private MenuEntry RecordEntry(MediaSnapshot snap, SongEntry? song, string id = "record", string label = "RECORD")
    {
        if (song != null)
        {
            var own = SongHasOwnAudio(song);
            if (own || (HasMusicApp && snap.HasTrack && snap.TimelineOk && KeyOf(snap) == song.TrackKey))
            {
                return new MenuEntry(id, new MenuItem(label,
                    Hint: $"Riff over “{Short(song.Title)}” and Riffover writes down everything you play: your own chart. Its chart scrolls by as a guide (turn it off between takes), every take is kept until you leave, and the one you save becomes a new version."),
                    () => StartRecording(song, snap, guide: true));
            }

            if (!HasMusicApp)
            {
                return SoonEntry(id, label,
                    $"“{Short(song.Title)}” has no audio of its own, so RECORD would play it through your music app: that's coming to {Riffover.Platform.Capabilities.OsName}. Songs with their own audio record right away.");
            }

            return new MenuEntry(id, new MenuItem(label, "PLAY IT FIRST",
                $"RECORD plays along with your music app: play “{Short(song.Title)}” there and this starts right here.", Enabled: false));
        }

        if (!HasMusicApp)
        {
            return SoonEntry(id, label,
                $"RECORD over what your music app plays is coming to {Riffover.Platform.Capabilities.OsName}. To record over a song with its own audio, open it in YOUR CHARTS and choose RECORD OVER IT.");
        }

        if (!snap.HasTrack)
        {
            return new MenuEntry(id, new MenuItem(label, Hint: "Play any song in your music app and riff over it: Riffover writes down everything you play.", Enabled: false));
        }

        if (!snap.TimelineOk)
        {
            return new MenuEntry(id, new MenuItem(label, Hint: $"{NoTimelineTitle(snap)}. {NoTimelineHint}", Enabled: false));
        }

        var known = FindSong(snap);
        return new MenuEntry(id, new MenuItem(label,
            Hint: known != null
                ? $"Riff over “{Short(snap.Title)}” from the top and Riffover writes down everything you play. Its chart scrolls by as a guide; every take is kept until you leave, and the one you save becomes a new version."
                : $"Riff over “{Short(snap.Title)}” from the top and Riffover writes down everything you play: strums, chords, holds and hammer-ons. Try as many takes as you like; the one you save goes in your setlist."),
            () => StartRecording(known, snap, guide: known != null));
    }

    /// <summary>A song that plays from its own audio (downloaded or imported with it), not the music app.</summary>
    private bool SongHasOwnAudio(SongEntry song) => CatalogSongFor(song.TrackKey) != null || ImportedStemsFor(song) != null;

    private void StartRecording(SongEntry? song, MediaSnapshot snap, bool guide)
    {
        if (song == null && DeferUntilSettled(snap, s => StartRecording(FindSong(s), s, guide)))
        {
            return;
        }

        var chart = song != null ? ChartLibrary.TryLoad(song.Path, out _) : null;
        _rec = new RecordSession
        {
            Key = song?.TrackKey ?? KeyOf(snap),
            Title = song?.Title ?? snap.Title,
            Artist = song?.Artist ?? snap.Artist,
            Guide = chart,
            Source = snap,
            PartBefore = MyPart,
            ShowGuide = guide && chart != null && chart.Has(MyPart.Instrument == Instrument.Vocals ? Instrument.Guitar : MyPart.Instrument), // a singer records guitar
            ReturnToVersions = _versionsKey,
        };
        GD.Print($"[record] {_rec.Key}: {MyPart.Instrument}{(_rec.ShowGuide ? ", guide on" : "")}{(chart != null ? $", beat grid {chart.Beats.Count} beats" : "")}");
        BeginTake();
    }

    /// <summary>Starts (or starts again) a take: from the top, with a count-in.</summary>
    private void BeginTake()
    {
        var rec = _rec!;
        rec.Reviewing = false;
        rec.Live = null;
        // Not remembered: the player's own pick comes back after. RECORD taps notes, so a singer records guitar.
        P1.Part = MyPart with { Instrument = MyPart.Instrument == Instrument.Vocals ? Instrument.Guitar : MyPart.Instrument, Difficulty = Difficulty.Expert };
        if (SongByKey(rec.Key) is { } song)
        {
            StartSong(song); // its own audio, or the music app (cued there when it's on another song)
            return;
        }

        var snap = _bridge.Current;
        if (snap.HasTrack && KeyOf(snap) == rec.Key)
        {
            BeginIntro(snap);
            return;
        }

        EndRecording();
        EnterStudio($"Play “{Short(rec.Title)}” again", $"RECORD follows {AppLabel(rec.Source)}: it moved to another song.");
    }

    /// <summary>BeginIntro for a take: the song's chart for its beat grid and guide, or an empty one at 120 BPM.</summary>
    private void BeginRecordIntro(MediaSnapshot snap)
    {
        var rec = _rec!;
        if (KeyOf(snap) != rec.Key)
        {
            EndRecording();
            EnterStudio($"“{Short(rec.Title)}” isn't playing", $"RECORD follows {AppLabel(snap)}. Play the song there and choose RECORD again.");
            return;
        }

        DisplayServer.WindowMoveToForeground();
        var chart = rec.Guide ?? BlankChart(rec, snap.DurationSec);
        _playingVersion = null;
        GD.Print($"[flow] record take {rec.Takes.Count + 1} of {rec.Key} from {snap.AppName} ({MyPart.Instrument})");
        StartIntro(chart, rec.Key, snap);
    }

    private static Chart BlankChart(RecordSession rec, double duration)
    {
        // A steady 120 BPM grid: the count-in's tempo, and a tempo map for the saved file (notes keep the times they were played at).
        var beats = (int)Math.Ceiling(Math.Max(duration, 30) / 0.5) + 8;
        return new Chart
        {
            Title = rec.Title,
            Artist = rec.Artist,
            DurationSec = duration,
            Bpm = 120,
            Beats = Enumerable.Range(0, beats).Select(i => i * 0.5).ToList(),
        };
    }

    /// <summary>LoadJudge for a take: nothing to judge, a fresh take, and the guide's beat lines.</summary>
    private void LoadRecording()
    {
        var rec = _rec!;
        P1.Judge.Load(Array.Empty<Note>(), 0);
        P1.Zones.Clear();
        P1.InSolo = P1.InEnding = false;
        _barLines = rec.Guide?.BarLines() ?? [];
        rec.Live = new TakeRecorder(OnDrums);
    }

    /// <summary>The play inputs of a take, in order, with the frets as they were at each.</summary>
    private void RecordInput(TakeRecorder live, PlayInput input, double t, bool[] held)
    {
        switch (input.Kind)
        {
            case PlayInputKind.Strum when !_controls.TapMode:
                live.Strum(t, held);
                break;
            case PlayInputKind.Strum when !OnDrums:
                live.TapOpen(t);
                break;
            case PlayInputKind.FretDown when _controls.TapMode:
                live.Tap(t, input.Lane);
                live.Frets(t, held, hopos: false);
                break;
            case PlayInputKind.FretDown or PlayInputKind.FretUp:
                live.Frets(t, held, hopos: !_controls.TapMode);
                break;
        }
    }

    /// <summary>Every frame of a take: hammer-ons settle and held notes grow.</summary>
    private void TickRecording(double songTime)
    {
        if (_rec?.Live is { } live)
        {
            live.Advance(songTime);
            live.Ring(songTime);
        }
    }

    /// <summary>
    /// The stage during a take: the guide's notes coming down (dimmed), and what you've played rising up the highway
    /// behind the strike line, newest nearest, as if the highway ran backwards.
    /// </summary>
    private void RecordStageViews(double t)
    {
        var rec = _rec!;
        if (rec.ShowGuide && rec.Guide != null)
        {
            foreach (var n in rec.Guide.NotesFor(MyPart.Instrument, Difficulty.Expert))
            {
                if (n.T + n.Len >= t && n.T <= t + 4.0)
                {
                    P1.Gems.Add(new GemView(n.T, n.Lane, n.Len, Missed: true, Sustaining: false, Open: n.Open && !OnDrums, Cymbal: OnDrums && n.Cymbal));
                }
            }
        }

        if (rec.Live is not { } live)
        {
            return;
        }

        const double trail = 1.5; // seconds of what you played stay on the highway
        foreach (var n in live.Notes)
        {
            var end = live.IsRinging(n) ? t : n.T + n.Len;
            if (end < t - trail || n.T > t)
            {
                continue;
            }

            // Mirrored around now: the newest end at the strike line, the note's start further up.
            var head = t + (t - end);
            var sustaining = live.IsRinging(n);
            P1.Gems.Add(new GemView(head, n.Lane, Math.Max(0, end - n.T), Missed: false, Sustaining: sustaining, Hopo: n.Hopo, Open: n.Open && !OnDrums));
        }
    }

    /// <summary>The take is over (the song ended or the player stopped it): keep it and open the TAKE page.</summary>
    private void FinishTake(bool keep = true)
    {
        var rec = _rec!;
        var at = Math.Max(0, SongTimeAt(Now));
        _ = _bridge.PauseAsync();
        _crowd.SongEnded();
        _crowd.StopMurmur(0.3f);
        if (rec.Live is { } live && keep)
        {
            live.Finish(at);
            if (live.Count > 0)
            {
                rec.Takes.Add(new RecordedTake { Number = rec.Takes.Count + 1, Notes = live.Take(), Count = live.Count, Length = Math.Max(at, live.LastEnd), Instrument = MyPart.Instrument });
                rec.Current = rec.Takes.Count - 1;
                _crowd.Applause(0.6f);
                GD.Print($"[record] take {rec.Takes.Count}: {live.Count} notes over {at:0.0}s");
            }
            else
            {
                Toast("Nothing recorded", "Play along while the song runs and every note is written down. TRY AGAIN when you're ready.");
            }
        }

        rec.Live = null;
        rec.Reviewing = true;
        P1.Judge.Load(Array.Empty<Note>(), 0);
        _clock.Reset();
        _chart = null;
        _controls.ClearQueue();
        _phase = Phase.Studio;
        _studioLearn = false;
        _studioMade = null;
        _chartsList = false;
        _versionsKey = null;
        _versionOpen = null;
        _menuSel[Phase.Studio] = rec.Take is { SavedAs: null } ? "save" : "again";
    }

    /// <summary>The session is over: the player's own part comes back, and the music app is followed freely again.</summary>
    private void EndRecording()
    {
        if (_rec is not { } rec)
        {
            return;
        }

        P1.Part = rec.PartBefore;
        _rec = null;
        _bridge.LockedAppId = null;
        DeactivateLocal();
    }

    // --- The TAKE page ---------------------------------------------------------

    private List<MenuEntry> TakeMenu()
    {
        var rec = _rec!;
        var list = new List<MenuEntry>();
        var unsaved = rec.Takes.Count(t => t.SavedAs == null);
        if (rec.Take is { } take)
        {
            list.Add(take.SavedAs is { } version
                ? new MenuEntry("save", new MenuItem("SAVED", $"VERSION {version}", $"Take {take.Number} is version {version} of the song's chart, the one PLAY uses now. PLAY IT from the menu, or keep recording.", Enabled: false))
                : new MenuEntry("save", new MenuItem("SAVE AS A VERSION", $"TAKE {take.Number}",
                    $"Keep take {take.Number} as a new version of “{Short(rec.Title)}”: Expert as you played it{(rec.LineUp > 0 ? $" (lined up {LineUpNames[rec.LineUp].ToLowerInvariant()})" : "")}, with Hard, Medium and Easy made from it. It's the version PLAY uses; the others stay in VERSIONS."),
                    SaveTake));
        }

        list.Add(new MenuEntry("again", new MenuItem("TRY AGAIN", rec.Takes.Count > 0 ? $"TAKE {rec.Takes.Count + 1}" : "",
            rec.Takes.Count > 0 ? "Another take from the top. This one stays in your takes until you leave RECORD." : "From the top, with a count-in."), BeginTake));

        if (rec.Takes.Count > 1)
        {
            list.Add(new MenuEntry("take", new MenuItem("TAKE", $"{rec.Current + 1} OF {rec.Takes.Count}",
                "Every take of this sitting: pick the one to save. ◀ ▶ to choose.", Adjustable: true), null,
                d => rec.Current = Math.Clamp(rec.Current + d, 0, rec.Takes.Count - 1)));
        }

        if (rec.HasGrid)
        {
            list.Add(new MenuEntry("lineup", new MenuItem("LINE UP NOTES", LineUpNames[rec.LineUp],
                rec.LineUp switch
                {
                    0 => "Saved exactly as you played it. GENTLE nudges notes halfway to the beat; TIGHT snaps them onto it (to sixteenths).",
                    1 => "Notes move halfway to the nearest sixteenth when you save: tidier, still your feel.",
                    _ => "Notes snap onto the nearest sixteenth when you save.",
                }, Adjustable: true), null, d => rec.LineUp = Math.Clamp(rec.LineUp + d, 0, 2)));
        }
        else
        {
            list.Add(new MenuEntry("lineup", new MenuItem("LINE UP NOTES", "OFF",
                "Needs the song's beat grid: AUTO CHART it first and RECORD over that, and notes can be lined up to the beat.", Enabled: false)));
        }

        if (rec.Guide != null && rec.Guide.Has(MyPart.Instrument))
        {
            list.Add(new MenuEntry("guide", new MenuItem("GUIDE", rec.ShowGuide ? "ON" : "OFF",
                "The song's chart scrolling by while you record, dimmed, to play along with or against. Applies from the next take.", Adjustable: true),
                () => rec.ShowGuide = !rec.ShowGuide, _ => rec.ShowGuide = !rec.ShowGuide));
        }

        var instrument = MyPart.Instrument;
        list.Add(new MenuEntry("part", new MenuItem("PART", Instruments.Info(instrument).Name.ToUpperInvariant(),
            "What the next take records: guitar (strums, chords, holds, hammer-ons) or drums (every hit).", Adjustable: true), null,
            d =>
            {
                var next = instrument == Instrument.Drums ? Instrument.Guitar : Instrument.Drums;
                P1.Part = MyPart with { Instrument = next };
                rec.ShowGuide = rec.ShowGuide && rec.Guide?.Has(next) == true;
            }));

        list.Add(new MenuEntry("back", new MenuItem("BACK", Hint: unsaved > 0 ? $"Leave RECORD ({(unsaved == 1 ? "1 take" : $"{unsaved} takes")} not saved: it asks first)." : "Leave RECORD."), () => Back()));
        return list;
    }

    /// <summary>Back on the TAKE page: leave, after asking when there are takes nobody saved.</summary>
    private void TakeBack()
    {
        var rec = _rec!;
        var unsaved = rec.Takes.Count(t => t.SavedAs == null);
        if (unsaved > 0)
        {
            AskFirst(new ConfirmQuestion(unsaved == 1 ? "DISCARD THE TAKE?" : $"DISCARD {unsaved} TAKES?",
                    $"You leave RECORD, and {(unsaved == 1 ? "the take you didn't save is" : $"the {unsaved} takes you didn't save are")} thrown away. Saved ones stay in VERSIONS.",
                    "DISCARD", "SAVE AS A VERSION first to keep one.", "Record"),
                LeaveRecording);
            return;
        }

        _crowd.MenuBack();
        LeaveRecording();
    }

    private void LeaveRecording()
    {
        var rec = _rec!;
        var saved = rec.Takes.LastOrDefault(t => t.SavedAs != null);
        EndRecording();
        _phase = Phase.Studio;
        if (saved != null && SongByKey(rec.Key) != null)
        {
            _songKey = rec.Key;
            _studioMade = (rec.Key, rec.Title);
            _menuSel[Phase.Studio] = "play";
        }
        else if (rec.ReturnToVersions is { } key && SongByKey(key) != null)
        {
            _versionsKey = key;
            _menuSel[Phase.Studio] = "record";
        }
        else
        {
            _studioLearn = true;
            _menuSel[Phase.Studio] = "record";
        }
    }

    /// <summary>The TAKE page's side card.</summary>
    private StudioCard? TakeCard()
    {
        if (_rec is not { Reviewing: true } rec)
        {
            return null;
        }

        if (rec.Take is not { } take)
        {
            return new StudioCard("RECORD", rec.Title, rec.Artist, "NO TAKE YET", false,
                "Nothing was recorded. TRY AGAIN and play along: every strum, chord, hold and hammer-on is written down.");
        }

        var how = take.Instrument == Instrument.Drums ? "drum hits" : "notes";
        return new StudioCard($"TAKE {take.Number} OF {rec.Takes.Count}", rec.Title,
            $"{take.Count} {how}  ·  {FormatTime(take.Length)}  ·  {Instruments.Info(take.Instrument).Name}",
            take.SavedAs is { } v ? $"SAVED AS VERSION {v}" : "NOT SAVED YET", take.SavedAs != null,
            "Save the take you like as a version, or TRY AGAIN: every take of this sitting is kept until you leave RECORD.");
    }

    private void SaveTake()
    {
        var rec = _rec!;
        if (rec.Take is not { SavedAs: null } take)
        {
            return;
        }

        try
        {
            var drums = take.Instrument == Instrument.Drums;
            var grid = rec.Guide is { Beats.Count: >= 2 } g ? g : BlankChart(rec, Math.Max(rec.Source.DurationSec, take.Length));
            var notes = rec.LineUp > 0 && rec.HasGrid ? ChartReducer.LineUp(take.Notes, grid.BeatAt, grid.TimeAt, rec.LineUp == 1 ? 0.5 : 1) : take.Notes;
            var parts = ChartReducer.Difficulties(notes, grid.BeatAt, drums);

            var song = SongByKey(rec.Key);
            if (song != null)
            {
                KeepCurrentVersion(song); // the chart it has stays, as a version
            }

            // The song's chart with this part replaced (its other parts stay), or a new chart for a song not in the setlist.
            var chart = song != null ? ChartLibrary.TryLoad(song.Path, out _) : null;
            chart ??= BlankChart(rec, Math.Max(rec.Source.DurationSec, take.Length));
            var key = Chart.Key(take.Instrument);
            chart.Parts[key] = parts;
            chart.Surge?.Remove(key);
            chart.Solos?.Remove(key);
            chart.Lanes?.Remove(key);
            chart.Fills?.Remove(key);
            chart.BigRockEndings?.Remove(key);
            if (drums)
            {
                chart.Drums ??= DrumKit.FourLane;
                chart.DiscoFlips = null;
            }

            chart.Meta?.Remove("charter");
            chart.Meta?.Remove("frets");
            chart.Meta?.Remove("loading_phrase"); // "Generated by Riffover…" from an auto chart it replaced
            chart.Provenance = new Provenance
            {
                Origin = ChartOrigin.Authored,
                Generator = new GeneratorInfo { Id = TakeRecorder.GeneratorId, Game = GameVersion },
                Source = chart.Provenance?.Source ?? new SourceMedia
                {
                    Title = rec.Source.Title,
                    Artist = rec.Source.Artist,
                    Album = rec.Source.Album,
                    DurationSec = rec.Source.DurationSec,
                    App = PlayerApps.DisplayName(rec.Source.AppId),
                },
                CreatedAt = DateTime.UtcNow,
                Author = _account.SignedIn ? _account.DisplayName : null,
            };

            var path = SongLibrary.LearnPath(song, rec.Artist, rec.Title, rec.Source.DurationSec, rec.Key);
            ChartLibrary.Save(chart, path);
            var version = ChartVersions.SaveCurrent(path, VersionHow.Take);
            VersionsChanged();
            _libraryDirty = true;
            RefreshLibrary();
            take.SavedAs = version?.Number ?? 1;
            rec.Guide ??= chart; // later takes of a new song get its grid (and this take as a guide)
            _crowd.MenuConfirm();
            Toast($"Saved take {take.Number} as version {take.SavedAs}", $"“{Short(rec.Title)}” plays it now, on all four difficulties. Keep recording, or BACK to play it.");
            GD.Print($"[record] saved take {take.Number} of {rec.Key} as version {take.SavedAs} ({notes.Count} expert notes) in {path}");
            _menuSel[Phase.Studio] = "back";
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[record] couldn't save take {take.Number}: {ex}");
            Toast("Couldn't save the take", ex.Message);
        }
    }
}
