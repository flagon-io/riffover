using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Bridge;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Stage;
using Riffover.UI;

namespace Riffover;

/// <summary>Feeds the 3D stage and builds the HUD model each frame.</summary>
public partial class Main
{
    private readonly List<GemView> _gemViews = new();
    private readonly List<StageZone> _zones = new(); // the part's marked stretches, from LoadJudge
    private readonly List<StageZone> _zoneViews = new();
    private bool _inSolo, _inEnding;
    private readonly HudModel _model = new();

    /// <summary>
    /// The stage plays its demo loop behind menus. From the moment a song is picked it shows only
    /// that song's chart (an empty highway while the music app is being cued), never leftovers.
    /// </summary>
    private void DriveStage(double now)
    {
        TickPlayers();
        var live = _phase is Phase.Intro or Phase.Playing or Phase.Paused or Phase.Editor;
        _stage.Demo = !live;
        _stage.PlayView = live;
        _stage.Drums = OnDrums;
        _controls.DrumMode = live && KeyboardOnDrums; // keys become kick and pads (for whichever player has the keyboard)
        _stage.TwoUp = live && TwoPlaying;
        if (!live)
        {
            return;
        }

        var t = RenderTimeAt(now);
        _gemViews.Clear();
        foreach (var n in _judge.Notes)
        {
            if (n.Skipped || n.End < t - 1.0 || n.T > t + 4.0)
            {
                continue;
            }

            if (n.Hit && !n.SustainActive)
            {
                continue; // hit gems vanish; sustains keep their tail burning
            }

            var sustaining = n.Hit && n.SustainActive;
            _gemViews.Add(new GemView(n.T, n.Lane, n.Note.Len, n.Missed || _seat1.Out, sustaining, n.Hopo,
                Surge: n.SurgePhrase >= 0 && !n.SurgeLost, Wobble: sustaining && _judge.Whammy, Open: n.Open && !OnDrums, Tap: n.Tap,
                Cymbal: OnDrums && n.Note.Cymbal, Accent: OnDrums && n.Note.Accent, Ghost: OnDrums && n.Note.Ghost,
                Activation: n.Activation && _judge.SurgeReady && !n.Resolved));
        }

        if (_rec != null)
        {
            RecordStageViews(t);
        }

        if (_edit is { Testing: false })
        {
            EditorStageViews(t);
        }

        // Marked stretches ahead: lanes, solos, the ending, and fills while Surge is ready.
        _zoneViews.Clear();
        foreach (var z in _zones)
        {
            if (z.T + z.Len >= t - 1.0 && z.T <= t + 4.0 && (z.Kind != ZoneKind.Fill || _judge.SurgeReady))
            {
                _zoneViews.Add(z);
            }
        }

        _stage.SetZones(_zoneViews);

        // Call out a solo and the big rock ending as they start.
        var inSolo = _judge.ActiveSolo != null;
        if (inSolo && !_inSolo && _phase == Phase.Playing)
        {
            Banner("SOLO!");
        }

        _inSolo = inSolo;
        var inEnding = _judge.InEnding(t);
        if (inEnding && !_inEnding && _phase == Phase.Playing)
        {
            Banner("BIG ROCK ENDING! PLAY ANYTHING");
        }

        _inEnding = inEnding;

        var beatLen = _chart?.BeatLengthAt(t) ?? 0.5;
        var origin = _chart is { Beats.Count: > 0 } ? _chart.Beats[0] : 0;
        // The crowd and band follow the player: the crowd meter most, then the streak, multiplier and Surge.
        // With two players, the crowd follows the better of them.
        _stage.CrowdPerf = TwoPlaying ? Math.Max(CrowdPerfOf(_judge, _health), CrowdPerfOf(_judge2, _health2)) : CrowdPerfOf(_judge, _health);
        _stage.SetSong(t, beatLen, origin, _gemViews, HeldNow(0), _judge.SurgeMeter, _judge.SurgeActive, _barLines);
        _stage.SetCrowd(_health.Value, NoFail);
        DriveSecondHighway(t, live);
    }

    private void UpdateHud(MediaSnapshot snap)
    {
        var m = _model;
        var now = Now;
        var learned = snap.HasTrack && _learnedKeys.Contains(KeyOf(snap));
        BuildControllerStatus(m, now);
        m.BuildBadge = BuildBadge;
        m.AccountName = _account.SignedIn ? _account.DisplayName.ToUpperInvariant() : "";
        m.SettingsPage = _phase != Phase.Settings ? "" : _settingsPage switch
        {
            SettingsPage.Sources => _sourceOpen != null && _addConfirm == null
                ? (_settings.Sources.FirstOrDefault(s => s.Url == _sourceOpen)?.Name ?? "SOURCE").ToUpperInvariant()
                : "EXPLORE SOURCES",
            SettingsPage.Account => "ACCOUNT",
            SettingsPage.Graphics => "GRAPHICS",
            _ => "",
        };
        m.SettingsPageParent = _phase == Phase.Settings && _settingsPage == SettingsPage.Sources && _sourceOpen != null && _addConfirm == null ? "EXPLORE SOURCES" : "";
        m.StudioPage = _phase != Phase.Studio ? "" : _studioMade is { } made ? Short(made.Title).ToUpperInvariant() : _studioLearn ? "CREATE" : "";
        m.StudioMade = _phase == Phase.Studio && _studioMade != null;
        m.StudioCard = _phase == Phase.Studio ? TakeCard() ?? VersionsCard() : null;
        m.StudioEyebrow = _rec is { Reviewing: true } ? "STUDIO  ·  RECORD" : "";
        if (_rec is { Reviewing: true } rec && _phase == Phase.Studio)
        {
            m.StudioPage = rec.Take is { } tk ? $"TAKE {tk.Number}" : "RECORD";
        }
        else if (m.StudioCard != null)
        {
            m.StudioPage = _versionsKey is { } vk && SongByKey(vk) is { } vs ? Short(vs.Title).ToUpperInvariant() : "YOUR CHARTS";
        }
        m.StudioLearn = _phase == Phase.Studio && _studioLearn;
        m.Screen = _phase switch
        {
            Phase.Studio => Screen.Studio,
            Phase.Setlist => Screen.Setlist,
            Phase.Part => Screen.Part,
            Phase.Explore => Screen.Explore,
            Phase.Settings => Screen.Settings,
            Phase.Cue => Screen.Cue,
            Phase.Learning => _learnStage == LearnStage.Rewinding ? Screen.Cueing : Screen.Learning,
            Phase.Analyzing => Screen.Analyzing,
            Phase.Intro => Screen.Intro,
            Phase.Playing or Phase.Editor => Screen.Playing,
            Phase.Paused => Screen.Paused,
            Phase.Results => Screen.Results,
            Phase.Binding => Screen.Binding,
            Phase.Calibrate => Screen.Calibrate,
            _ => Screen.Menu,
        };

        // Menus show the app's live track; in-song screens show the song being played.
        var song = _phase switch
        {
            Phase.Menu or Phase.Studio => snap,
            Phase.Cue when _cueSong != null => snap with { Title = _cueSong.Title, Artist = _cueSong.Artist },
            _ => _songSnap,
        };
        m.HasTrack = song.HasTrack;
        m.Title = song.Title;
        m.Artist = song.Artist;
        m.AppName = PlayingLocal ? "" : song.AppName;
        m.LocalPlayer = PlayingLocal;
        m.Credit = _phase is Phase.Intro or Phase.Playing or Phase.Paused or Phase.Results ? CreditFor(_songKey) : "";
        m.PlayerPlaying = snap.State == PlaybackState.Playing;
        m.TimelineOk = snap.TimelineOk;
        m.PinnedMissing = PinnedMissing ? PinnedName : "";
        m.Learned = learned;
        var top = learned ? _scores.Top(KeyOf(snap)) : null;
        m.BestLine = top == null ? "" : $"BEST {top.Value.Best.Score:N0} · {top.Value.Best.AccuracyPct}% {Chart.DisplayName(top.Value.Difficulty).ToUpperInvariant()}";

        m.Message = _toast;
        m.MessageSub = _toastSub;
        m.MessageAge = now - _toastAt;

        _entries = BuildEntries(snap);
        m.Menu = _entries.Select(e => e.Item).ToList();
        m.MenuIndex = SelectedIndex(_entries);

        if (_phase == Phase.Setlist)
        {
            BuildSetlist(snap, m);
        }
        else if (_phase == Phase.Calibrate)
        {
            BuildCalibrationHud(m, Now);
        }
        else if (_phase == Phase.Part)
        {
            BuildPart(m);
            BuildPartTwo(m);
        }
        else if (_phase == Phase.Explore)
        {
            BuildExplore(m);
        }

        var signingIn = _phase == Phase.Settings && _settingsPage == SettingsPage.Account && !_account.SignedIn && _signInShown != null;
        m.AccountQr = signingIn ? _signInQr : null;
        m.AccountPage = signingIn ? _signInShown!.VerificationUri.Replace("https://", "").Replace("http://", "") : "";
        m.AccountStatus = _phase == Phase.Results ? AccountStatus : "";

        m.CueStatus = _phase == Phase.Cue ? CueStatus(snap) : "";
        m.CueLoading = _phase == Phase.Cue && _localWait != null;
        var cueApp = _settings.PinnedPlayerAppId ?? snap.AppId;
        m.CueApp = _phase == Phase.Cue ? _cueApp : PlayerApps.DisplayName(cueApp);

        m.LearnThrough = _learnStage == LearnStage.Listening ? LearnedThroughSec : 0;
        m.LearnDuration = _songSnap.DurationSec;
        m.Level = _phase == Phase.Learning ? _recorder.Level : 0;
        m.ListeningSource = _recorder.Listening;

        m.CountIn = _phase == Phase.Intro ? _clicksPlayed : 0;
        m.Resuming = _resuming;
        m.Editing = _edit is { Testing: false };
        m.PauseTitle = _edit is { Testing: false } ? "EDITOR" : "PAUSED";
        if (_edit is { Testing: false } ed)
        {
            m.EditSnap = ed.Edit.SnapLabel;
            m.EditBar = ed.Edit.Position;
            m.EditInfo = $"{Instruments.Info(ed.Instrument).Name.ToUpperInvariant()} EXPERT  ·  {ed.Edit.Count} NOTES{(ed.Dirty ? "  ·  UNSAVED" : ed.SavedAs is { } sv ? $"  ·  SAVED AS VERSION {sv}" : "")}";
        }

        m.Recording = _rec is { Reviewing: false };
        m.RecordNotes = _rec?.Live?.Count ?? 0;
        m.RecordTake = (_rec?.Takes.Count ?? 0) + 1;
        m.Score = _judge.Score;
        m.Streak = _judge.Streak;
        m.Multiplier = _judge.Multiplier;
        m.SurgeMeter = _judge.SurgeMeter;
        m.SurgeActive = _judge.SurgeActive;
        m.AccuracyPct = (int)Math.Round(_judge.Accuracy * 100);
        m.Health = _health.Value;
        m.NoFail = NoFail;
        m.SongTime = Math.Max(0, SongTimeAt(now));
        m.SongDuration = _songSnap.DurationSec;
        m.SongProgress = _songSnap.DurationSec > 0 ? m.SongTime / _songSnap.DurationSec : 0;
        m.HighwayKnown = _stage.HighwayOnScreen(out m.StrikeLeft, out m.StrikeRight, out m.HighwayFar);
        m.RailsKnown = _stage.RailCapsOnScreen(out m.RailCapLeft, out m.RailCapRight);
        m.JudgeText = _judgeText;
        m.JudgeSub = _judgeSub;
        m.JudgeColor = _judgeColor;
        m.JudgeSerial = _judgeSerial;
        m.BannerText = _bannerText;
        m.BannerSerial = _bannerSerial;
        m.Results = _results;
        BuildPlayTwo(m);

        m.BindPrompt = _controls.BindingPrompt;
        m.BindLane = _controls.BindingLane;

        var guitar = _controls.LastInputWasGuitar;
        m.Help = _phase switch
        {
            Phase.Menu => guitar ? "Strum ▲▼ choose · Green select" : "↑↓ choose · Enter select · F11 fullscreen",
            Phase.Studio => guitar ? "Strum ▲▼ choose · Green select · Red back" : "↑↓ choose · Enter select · Esc back",
            Phase.Setlist when SetlistEmpty => guitar ? "Strum, Yellow or Blue choose · Green select · Red back" : "◀ ▶ choose · Enter select · Esc back",
            Phase.Setlist when _listsOpen => guitar ? "Strum ▲▼ choose · Green select · Red or Orange close" : "↑↓ choose · Enter select · type to name a list · Esc close",
            Phase.Setlist => guitar ? "Strum ▲▼ choose · Yellow/Blue list · Green play · Orange lists · Red back · Start auto chart · Select forget" : "↑↓ choose · ◀ ▶ list · Enter play · F3 lists · type to search · Tab sort · F5 re-learn · F6 export chart · Del forget · Esc back",
            Phase.Part => _partStep == 0
                ? guitar ? "Strum ▲▼ or Yellow/Blue choose · Green pick · Red back" : "◀ ▶ choose instrument · Enter pick · Esc back"
                : guitar ? "Strum ▲▼ choose · Green start · Red change instrument" : "↑↓ choose difficulty · Enter start · Esc change instrument",
            Phase.Explore when OnCatalogTab => guitar
                ? "Strum ▲▼ choose · Green download / play · Yellow/Blue tab · Start switch chart · Select delete · Red back"
                : "↑↓ choose · ◀ ▶ tab · Enter download / play · F5 switch chart · F4 add sources · Del delete · type to search · Esc back",
            Phase.Explore => guitar
                ? "Strum ▲▼ choose · Green open (then choose a button) · Yellow/Blue row · Orange filter · Start switch source · Select delete · Red back"
                : "↑↓ choose · ◀ ▶ row · Enter open (then ◀ ▶ a button, Enter press it, Esc back) · Tab filter · F5 switch source · F4 add sources · Del delete · type to search · Esc back",
            Phase.Settings => guitar ? "Strum ▲▼ choose · Yellow/Blue change · Red back" : "↑↓ choose · ◀ ▶ change · Esc back",
            Phase.Cue => PinnedMissing ? (guitar ? "Green use any app · Red cancel" : "Enter use any app · Esc cancel") : "Esc cancel",
            Phase.Results => "↑↓ choose · Enter select · Esc menu",
            Phase.Paused => "Esc resume",
            Phase.Editor => _edit!.Playing
                ? guitar ? "PLAYING · frets place gems at the snap · Start stop" : "PLAYING · A S D F G place gems at the snap · Space stop"
                : guitar
                    ? "Strum ▲▼ step · frets toggle gems · d-pad ◀▶ snap · Start play · Select menu"
                    : "↑↓ step · PgUp/PgDn bar · A S D F G or 1-5 toggle · O open · H hammer-on · Shift+↑↓ sustain · Del · Space play · T test · Ctrl+Z/S · Esc menu",
            Phase.Playing or Phase.Intro when _rec != null => OnDrums
                ? "RECORDING · every hit is written down · pads D F J K, kick Space · Esc stop or start over"
                : guitar
                    ? "RECORDING · play anything: strums, chords, holds and hammer-ons are written down · pause to stop or start over"
                    : _controls.TapMode
                        ? "RECORDING · tap A S D F G, Enter for an open note · Esc stop or start over"
                        : "RECORDING · hold A S D F G + strum Enter/Space/↑/↓ · Esc stop or start over",
            Phase.Playing or Phase.Intro when OnDrums => "Pads D F J K · kick Space · Shift Surge · Esc pause",
            Phase.Playing or Phase.Intro => guitar
                ? "Hit the glowing phrases to charge Surge · tilt up or Select to unleash it · whammy sustains for more"
                : _controls.TapMode
                    ? "Tap A S D F G as notes cross the line · Shift Surge · Esc pause"
                    : "Hold A S D F G + strum Enter/Space/↑/↓ · Shift Surge · Esc pause",
            Phase.Learning or Phase.Analyzing => "Esc cancels",
            _ => "",
        };
        m.Prompts = PromptsFor(guitar);
        if (m.TwoPlayers && _phase is Phase.Playing or Phase.Intro)
        {
            m.Help = "Two players · Start or Esc pauses · Select, tilt or Shift for Surge";
        }

        var mode = guitar ? "guitar (strum)" : _settings.KeyboardTapMode ? "keyboard (tap)" : "keyboard (strum)";
        var bridge = _bridge.IsAvailable ? _bridge.Name : $"{_bridge.Name}: {_bridge.LastError}";
        if (_bridge.IsAvailable && _bridge.LastError != null)
        {
            bridge += $" ({_bridge.LastError})";
        }

        m.Debug = !_showDebug ? "" :
            $"{bridge} · app: {(snap.AppId.Length > 0 ? snap.AppId : "none")}{(snap.TimelineOk ? "" : " (no timeline)")} · learn audio: {_recorder.Source}\n" +
            $"input {mode}{(_guitars.Connected.Count > 0 ? $" ({string.Join(", ", _guitars.Connected)})" : "")} · offset {_settings.AudioOffsetMs:+0;-0;0}ms · start delay {_settings.PlayLatencyFor(PlayerApps.Key(snap.AppId)):0}ms · window ±{_judge.HitWindow * 1000:0}ms\n" +
            $"pos {snap.PositionSec:0.00}/{snap.DurationSec:0.0}s · clock {SongTimeAt(now):0.00}s · drift {_clock.LastDriftSec * 1000:+0;-0;0}ms";

        ShotOverrides(m);
        _hud.Apply(m);
    }

    /// <summary>
    /// The button prompts along the bottom of each screen: the keyboard's keys, or the frets (which
    /// double as an Xbox pad's A B Y X and LB) once a guitar or pad was used. None while playing.
    /// </summary>
    private Prompt[] PromptsFor(bool guitar)
    {
        static Prompt P(string key, string label) => new(key, label);
        return _phase switch
        {
            Phase.Menu => guitar
                ? new[] { P("strum", "Choose"), P("green", "Select") }
                : new[] { P("↑↓", "Choose"), P("Enter", "Select"), P("F11", "Fullscreen") },
            Phase.Studio => guitar
                ? new[] { P("strum", "Choose"), P("green", "Select"), P("red", "Back") }
                : new[] { P("↑↓", "Choose"), P("Enter", "Select"), P("Esc", "Back") },
            Phase.Setlist when SetlistEmpty => guitar
                ? new[] { P("strum", "Choose"), P("green", "Select"), P("red", "Back") }
                : new[] { P("◀▶", "Choose"), P("Enter", "Select"), P("Esc", "Back") },
            Phase.Setlist when _listsOpen => guitar
                ? new[] { P("strum", "Choose"), P("green", "Select"), P("red", "Close") }
                : new[] { P("↑↓", "Choose"), P("Enter", "Select"), P("Esc", "Close") },
            Phase.Setlist => SetlistPrompts(guitar),
            Phase.Part when _partStep == 0 => guitar
                ? new[] { P("yellow/blue", "Instrument"), P("green", "Pick"), P("red", "Back") }
                : new[] { P("◀▶", "Instrument"), P("Enter", "Pick"), P("Esc", "Back") },
            Phase.Part => guitar
                ? new[] { P("strum", "Difficulty"), P("green", "Start"), P("red", "Instrument") }
                : new[] { P("↑↓", "Difficulty"), P("Enter", "Start"), P("Esc", "Instrument") },
            Phase.Explore when OnCatalogTab => guitar
                ? new[] { P("strum", "Choose"), P("yellow/blue", "Tab"), P("green", "Get / Play"), P("start", "Switch chart"), P("select", "Delete"), P("red", "Back") }
                : new[] { P("↑↓", "Choose"), P("◀▶", "Tab"), P("Enter", "Get / Play"), P("F5", "Switch chart"), P("F4", "Add sources"), P("Del", "Delete"), P("Esc", "Back") },
            Phase.Explore => ExplorePrompts(guitar),
            Phase.Settings => guitar
                ? new[] { P("strum", "Choose"), P("yellow/blue", "Change"), P("green", "Select"), P("red", "Back") }
                : new[] { P("↑↓", "Choose"), P("◀▶", "Change"), P("Enter", "Select"), P("Esc", "Back") },
            Phase.Cue => PinnedMissing
                ? guitar ? new[] { P("green", "Use any app"), P("red", "Cancel") } : new[] { P("Enter", "Use any app"), P("Esc", "Cancel") }
                : guitar ? new[] { P("red", "Cancel") } : new[] { P("Esc", "Cancel") },
            Phase.Results => guitar
                ? new[] { P("strum", "Choose"), P("green", "Select"), P("red", "Main menu") }
                : new[] { P("↑↓", "Choose"), P("Enter", "Select"), P("Esc", "Main menu") },
            Phase.Paused => guitar
                ? new[] { P("strum", "Choose"), P("green", "Select"), P("red", "Resume") }
                : new[] { P("↑↓", "Choose"), P("Enter", "Select"), P("Esc", "Resume") },
            Phase.Calibrate when CalibrationRunning => guitar ? new[] { P("strum", "Tap") } : new[] { P("Enter", "Tap"), P("Esc", "Cancel") },
            Phase.Calibrate => guitar
                ? new[] { P("strum", "Choose"), P("green", "Select"), P("red", "Back") }
                : new[] { P("↑↓", "Choose"), P("Enter", "Select"), P("Esc", "Back") },
            Phase.Learning or Phase.Analyzing or Phase.Binding => new[] { P("Esc", "Cancel") },
            _ => Array.Empty<Prompt>(),
        };
    }

    /// <summary>The setlist's prompts. Auto chart only shows for a chart Riffover's charter made, never a hand-made one.</summary>
    private Prompt[] SetlistPrompts(bool guitar)
    {
        if (_filtered.Count == 0)
        {
            return guitar
                ? new[] { new Prompt("yellow/blue", "List"), new Prompt("red", "Back") }
                : new[] { new Prompt("◀▶", "List"), new Prompt("Esc", "Back") };
        }

        var auto = _setIndex < _filtered.Count && AutoCharted(_filtered[_setIndex]);
        var list = guitar
            ? new List<Prompt> { new("strum", "Choose"), new("yellow/blue", "List"), new("green", "Play"), new("orange", "Lists") }
            : new List<Prompt> { new("↑↓", "Choose"), new("◀▶", "List"), new("Enter", "Play"), new("F3", "Lists"), new("Tab", "Sort") };
        if (auto)
        {
            list.Add(guitar ? new("start", "Auto chart") : new("F5", "Auto chart"));
        }

        list.Add(guitar ? new("select", "Forget") : new("Del", "Forget"));
        list.Add(guitar ? new("red", "Back") : new("Esc", "Back"));
        return list.ToArray();
    }

    /// <summary>"CHARTER 1.0.0 · GAME 0.1.0 · <APP>": who made a chart, for the setlist detail.</summary>
    private static string ChartSource(SongEntry s)
    {
        var p = s.Provenance;
        if (p == null)
        {
            return "CHARTER: OLDER, UNVERSIONED";
        }

        if (p.Origin == ChartOrigin.Authored)
        {
            return p.Author is { Length: > 0 } author ? $"CHARTED BY {author}".ToUpperInvariant() : "HAND-CHARTED";
        }

        var parts = new List<string>();
        if (p.Generator is { } g)
        {
            parts.Add($"CHARTER {g.Version}");
            if (g.Game.Length > 0)
            {
                parts.Add($"GAME {g.Game}");
            }
        }

        if (p.Source.App.Length > 0)
        {
            parts.Add(p.Source.App.ToUpperInvariant());
        }

        return string.Join(" · ", parts);
    }

    private void BuildSetlist(MediaSnapshot snap, HudModel m)
    {
        var rows = new List<SetlistRow>();
        for (var i = _setTop; i < Math.Min(_filtered.Count, _setTop + SetlistVisible); i++)
        {
            var s = _filtered[i];
            var top = _scores.Top(s.TrackKey);
            var best = top == null ? "NEW" : $"{top.Value.Best.AccuracyPct}% {Chart.DisplayName(top.Value.Difficulty).ToUpperInvariant()}";
            rows.Add(new SetlistRow(s.Title, s.Artist, $"{s.Bpm:0} BPM · {FormatTime(s.DurationSec)}", best,
                snap.HasTrack && KeyOf(snap) == s.TrackKey, _songlists.IsFavorite(s.TrackKey)));
        }

        m.Setlist = rows;
        m.SetlistTop = _setTop;
        m.SetlistIndex = _setIndex;
        m.SetlistTotal = _filtered.Count;
        m.SetlistEmpty = SetlistEmpty;
        m.SetlistQuery = _query;
        m.SetlistSort = SortLabel;
        // Tabs: a window of up to six around the current one, so many lists never run off the screen.
        var tabs = SetlistTabs();
        var cur = Math.Max(0, tabs.FindIndex(t => t.Id == _setTab));
        _setTabFirst = Math.Clamp(cur - 2, 0, Math.Max(0, tabs.Count - MaxSetlistTabs));
        m.SetlistTabs = tabs.Skip(_setTabFirst).Take(MaxSetlistTabs)
            .Select((t, i) => (i == 0 && _setTabFirst > 0 ? "… " : "") + Short(t.Label, 18) + (i == MaxSetlistTabs - 1 && _setTabFirst + MaxSetlistTabs < tabs.Count ? " …" : ""))
            .ToList();
        m.SetlistTab = cur - _setTabFirst;
        m.SetlistTabKind = cur == 0 ? 0 : tabs[cur].Id == Songlists.FavoritesId ? 1 : 2;
        m.SetlistTabName = tabs[cur].Label;
        m.SetlistMissing = MissingFromTab();
        m.ListsOpen = _listsOpen;
        m.ListsSong = _listsOpen && _setIndex < _filtered.Count ? _filtered[_setIndex].Title : "";
        m.ForgetArmed = _forgetArmed.Length > 0 && _setIndex < _filtered.Count && _filtered[_setIndex].TrackKey == _forgetArmed;

        if (_setIndex < _filtered.Count)
        {
            var s = _filtered[_setIndex];
            var bests = new string[4]; // the song card's four standard rows
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert })
            {
                var b = _scores.Get(s.TrackKey, MyPart.Instrument, d);
                bests[(int)d] = b == null ? "—" : $"{b.Score:N0} · {b.AccuracyPct}%{(b.Version is { } v ? $" · V{v}" : "")}";
            }

            var downloaded = CatalogSongFor(s.TrackKey);
            var length = s.DurationSec > 0 ? FormatTime(s.DurationSec) : "—"; // imported charts may not say
            var added = s.Imported ? "IMPORTED" : "LEARNED";
            var meta = downloaded != null
                ? $"{s.Bpm:0} BPM  ·  {length}  ·  FREE SONG  ·  {downloaded.License.Name}"
                : $"{s.Bpm:0} BPM  ·  {length}  ·  {added} {s.LearnedAt.ToLocalTime():MMM d}{(s.OldChart && AutoCharted(s) ? "  ·  OLD CHART, AUTO CHART IT AGAIN" : "")}";
            var third = downloaded != null
                ? (downloaded.License.Name.ToUpperInvariant(), "LICENSE")
                : (s.LearnedAt.ToLocalTime().ToString("MMM d").ToUpperInvariant(), added);
            m.Detail = new SongDetail(s.Title, s.Artist, meta.ToUpperInvariant(),
                s.NoteCounts, bests, snap.HasTrack && KeyOf(snap) == s.TrackKey, ChartSource(s), downloaded != null, downloaded == null && ImportedStemsFor(s) != null)
            {
                Stats = new[] { ($"{s.Bpm:0}", "BPM"), (length, "LENGTH"), third },
                Note = UpdateAvailableFor(s) is { } step
                    ? $"UPDATE AVAILABLE{(step.Length > 0 ? $" · {step}" : "")}: EXPLORE → ON THIS PC"
                    : downloaded != null ? "" : s.OldChart && AutoCharted(s) ? "OLD CHART: AUTO CHART IT AGAIN" : "",
            };
        }
        else
        {
            m.Detail = null;
        }
    }
}
