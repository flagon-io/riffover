using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Bridge;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Screenshot harness for checking the look of each screen without playing:
///   godot --path game -- --shot=title|cueing|learning|analyzing|setlist|setlist-long|setlist-sort|setlist-middle|explore|explore-installed|explore-onpc|confirm-onpc|confirm-delete-song|confirm-delete-version|confirm-forget|confirm-delete-list|explore|explore-search|menu-getchart|settings-sources|settings-source|settings-account|settings-account-signed-in|settings-display|settings-controllers|settings-songs|settings-privacy|settings-help|setup|setup-controller|setup-test|setup-tested|setup-timing|calibrate|calibrate-run|calibrate-video|calibrate-video-run|calibrate-done|calibrate-none|report|report-note|part|part-difficulty|room|room-join|room-guest|room-part|room-full|room-watching|band|part-soon|settings|settings-sync|cue|intro|playing|paused|paused-difficulty|results --out=C:/path/shot.png [--size=1280x720]
/// The Explore shots (explore, explore-search, menu-getchart, settings-sources) wait for the sources to
/// answer (up to 15 s); point Riffover's source at a local copy of the website with --official-source=….
/// Fakes the state, renders a few frames, saves the viewport and quits. The music app is ignored.
/// --size sets the window size (default: the project's 1280x720), to check the layout from a small
/// window up to 1920x1080. setlist-long swaps in very long names, to check nothing resizes.
/// --look=lefty,shapes,redgreen,150 sets every highway's look (left-handed, shapes, a color set, note speed),
/// and the modifiers: speed120, mirror or shuffle, strums or hopos, vanish;
/// ghost (racing your best run) and replay (a run to watch on the results).
/// --meters=crowd:0.2,surge:0.6,on,fail,earn sets the highway's rails for the in-song shots: the crowd
/// meter, the Surge meter (on: active), fail on (NO FAIL otherwise), and earn: a Surge phrase completes
/// just before the capture, to show its flash.
/// </summary>
public partial class Main
{
    private string? _shot;
    private string _shotOut = "";
    private int _shotFrames;
    private bool _shotGoal; // --look=goal: a tour's goal on stage
    private VenueSize? _shotVenue; // --look=garage, club, theater, arena or stadium
    private bool _shotReplay; // --look=replay: a run to watch on the results
    private string _shotHide = "";
    private bool _shotNoHud;
    private int _shotWaited;
    private int _shotSettled;
    private float? _shotCrowd, _shotSurge;
    private bool _shotSurgeOn, _shotFail, _shotEarn;
    private int _shotStrip;      // --strip=N: save N frames (shot_00.png ...), --step frames apart
    private int _shotStep = 4;
    private double _shotTiming;  // --timing=S: cap at 30 fps, count loop iterations and drawn frames for S seconds
    private double _timingFrom, _timingLast, _timingMaxGap;
    private int _timingLoops, _timingDrawn;
    private bool _timingPrevDrew;
    private readonly List<double> _timingGaps = new(), _timingDrawGaps = new();
    private bool _shotBurst;     // --burst: a big moment just before the first frame is saved
    private int _shotMeasure;    // --measure=N: time N frames and print [perf] (frame, GPU, draws, triangles)
    private readonly System.Collections.Generic.List<double> _shotTimes = new();

    /// <summary>A sample signed-in account for shots (never a real one, and nothing is sent).</summary>
    private void ShotSignIn()
    {
        var store = new Online.MemoryTokenStore();
        store.Save(new Online.AccountTokens
        {
            AccessToken = "shot",
            RefreshToken = "shot",
            AccessExpiresAt = DateTime.UtcNow.AddHours(1),
            Username = "sample-player",
            DisplayName = "Sample Player",
        });
        SetAccount(new Online.AccountClient(new System.Net.Http.HttpClient(), _account.ApiBase, store));
        _publisher = null;
    }

    private void InitShot()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--shot=", StringComparison.Ordinal))
            {
                _shot = arg["--shot=".Length..];
            }
            else if (arg.StartsWith("--out=", StringComparison.Ordinal))
            {
                _shotOut = arg["--out=".Length..];
            }
            else if (arg.StartsWith("--size=", StringComparison.Ordinal) && arg["--size=".Length..].Split('x') is [var w, var h]
                && int.TryParse(w, out var width) && int.TryParse(h, out var height))
            {
                DisplayServer.WindowSetSize(new Vector2I(width, height));
            }
            else if (arg == "--nohud")
            {
                _shotNoHud = true; // the stage alone, to compare with the website's
            }
            else if (arg.StartsWith("--hide=", StringComparison.Ordinal))
            {
                _shotHide = arg["--hide=".Length..];
            }
            else if (arg.StartsWith("--look=", StringComparison.Ordinal))
            {
                var look = arg["--look=".Length..].Split(',');
                _mods = new Game.RunMods
                {
                    Speed = look.Select(x => x.StartsWith("speed", StringComparison.Ordinal) && int.TryParse(x[5..], out var n) ? n : 0).Append(100).First(n => n > 0),
                    Order = look.Contains("mirror") ? NoteOrder.Mirror : look.Contains("shuffle") ? NoteOrder.Shuffle : NoteOrder.Charted,
                    Strike = look.Contains("strums") ? NoteStrike.Strums : look.Contains("hopos") ? NoteStrike.Hopos : NoteStrike.Charted,
                    Vanish = look.Contains("vanish"),
                    FreeSolos = look.Contains("freestyle"),
                };
                _shotReplay = look.Contains("replay");
                _shotVenue = look.Select(x => Enum.TryParse<VenueSize>(x, true, out var v) && !char.IsDigit(x[0]) ? v : (VenueSize?)null).FirstOrDefault(v => v != null);
                _shotGoal = look.Contains("goal");
                if (look.Contains("ghost"))
                {
                    _ghost = System.Threading.Tasks.Task.FromResult<Online.GhostRun?>(new Online.GhostRun("YOUR BEST", new[] { (0.0, 47100) }));
                }

                foreach (var l in _settings.Looks)
                {
                    l.Lefty = look.Contains("lefty");
                    l.Board = BoardDesigns.All.FirstOrDefault(b => look.Contains(b.Id))?.Id ?? "stage";
                    l.Shapes = look.Contains("shapes");
                    l.Inputs = look.Contains("inputs");
                    l.Colors = Array.Find(look, Game.PlayerLook.Palettes.Select(p => p.Id).Contains) ?? "classic";
                    l.Speed = look.Select(x => int.TryParse(x, out var n) ? n : 0).Append(100).First(n => n > 0);
                }
            }
            else if (arg.StartsWith("--meters=", StringComparison.Ordinal))
            {
                foreach (var part in arg["--meters=".Length..].Split(','))
                {
                    var kv = part.Split(':');
                    var value = kv.Length > 1 && float.TryParse(kv[1], System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 0f;
                    switch (kv[0])
                    {
                        case "crowd": _shotCrowd = value; break;
                        case "surge": _shotSurge = value; break;
                        case "on": _shotSurgeOn = true; break;
                        case "fail": _shotFail = true; break;
                        case "earn": _shotEarn = true; break;
                    }
                }
            }
            else if (arg.StartsWith("--strip=", StringComparison.Ordinal))
            {
                _shotStrip = int.Parse(arg["--strip=".Length..]);
            }
            else if (arg.StartsWith("--step=", StringComparison.Ordinal))
            {
                _shotStep = Math.Max(1, int.Parse(arg["--step=".Length..]));
            }
            else if (arg.StartsWith("--measure=", StringComparison.Ordinal))
            {
                _shotMeasure = int.Parse(arg["--measure=".Length..]);
            }
            else if (arg.StartsWith("--perf=", StringComparison.Ordinal))
            {
                // The crowd as if the player were doing this well (0..1), in the menus' demo too.
                _stage.CrowdPerfOverride = float.Parse(arg["--perf=".Length..], System.Globalization.CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--graphics=", StringComparison.Ordinal))
            {
                // A preset (low, medium, high) for this run only.
                if (Enum.TryParse<GraphicsPreset>(arg["--graphics=".Length..], true, out var preset))
                {
                    _graphics = _graphics.WithPreset(preset); // the display settings (VSync, the cap) stay
                    ApplyGraphics(save: false);
                }
            }
            else if (arg.StartsWith("--cam=", StringComparison.Ordinal) && arg["--cam=".Length..].Split(',') is { Length: 6 } c)
            {
                // --cam=x,y,z,lookx,looky,lookz: a fixed camera, to look at the crowd up close.
                var f = Array.ConvertAll(c, v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
                _stage.CameraOverride = (new Vector3(f[0], f[1], f[2]), new Vector3(f[3], f[4], f[5]));
            }
            else if (arg.StartsWith("--timing=", StringComparison.Ordinal))
            {
                // Checks that input is read at FramePacer.InputHz while the frame rate is capped at 30.
                _shotTiming = double.Parse(arg["--timing=".Length..], System.Globalization.CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--scale=", StringComparison.Ordinal))
            {
                // Render scale (percent) for this run, after --graphics.
                _graphics = _graphics with { RenderScale = int.Parse(arg["--scale=".Length..]) };
                ApplyGraphics(save: false);
            }
            else if (arg == "--burst")
            {
                _shotBurst = true;
            }
            else if (arg == "--nohud")
            {
                _hud.Visible = false;
            }
            else if (arg.StartsWith("--crowd-mode=", StringComparison.Ordinal) && Enum.TryParse<Riffover.Stage.CrowdProgression>(arg["--crowd-mode=".Length..], true, out var mode))
            {
                _stage.CrowdMode = mode;
            }
        }

        if (_shot == null)
        {
            return;
        }

        RefreshLibrary();
        var song = _library.FirstOrDefault();
        var key = song?.TrackKey ?? TrackKeys.Make("Demo Artist", "Demo Song", 200);
        _songKey = key;
        // No app id: screenshots show the generic "your music app" wording.
        _songSnap = new MediaSnapshot("", song?.Title ?? "Demo Song", song?.Artist ?? "Demo Artist", "",
            PlaybackState.Playing, 64, song?.DurationSec ?? 200, DateTimeOffset.UtcNow, true);
        ShotTwoPlayerBefore(); // 2p-, 3p-, 4p-…: the same shot with a band in (Main.PlayersShots.cs)
        ShotSurgeBefore(); // surge-…: Surge on, going on, or running out (Main.SurgeShots.cs)

        if (ShotRoom(song))
        {
            return;
        }

        switch (_shot)
        {
            case "cueing":
                _phase = Phase.Learning;
                _learnStage = LearnStage.Rewinding;
                break;
            case "learning":
                _phase = Phase.Learning;
                _learnStage = LearnStage.Listening;
                break;
            case "analyzing":
                _phase = Phase.Analyzing;
                break;
            case "setlist" or "setlist-long":
                ShotSonglists();
                EnterSetlist();
                break;
            case "setlist-sort" or "setlist-middle":
                ShotSonglists();
                EnterSetlist();
                if (_shot == "setlist-sort")
                {
                    OpenSort();
                }
                else
                {
                    Nav(_filtered.Count / 2);
                }

                break;
            case "setlist-favorites" or "setlist-list-empty":
                ShotSonglists();
                EnterSetlist();
                SetSetlistTab(_shot == "setlist-favorites" ? Songlists.FavoritesId : _songlists.Lists.Last().Id);
                break;
            case "setlist-lists" or "setlist-lists-name":
                ShotSonglists();
                EnterSetlist();
                SetSetlistTab(_songlists.Lists[1].Id);
                OpenListsPanel();
                if (_shot == "setlist-lists-name")
                {
                    foreach (var c in "Friday night")
                    {
                        TypeListName(c.ToString());
                    }
                }

                break;
            case "calibrate" or "calibrate-run" or "calibrate-video" or "calibrate-video-run" or "calibrate-done" or "calibrate-none":
                EnterSettings();
                EnterCalibration();
                if (_shot == "calibrate-run")
                {
                    StartAudioCalibration();
                    _calPlayer?.Stop();
                    _calStart = Now - (CalFirst + 6 * CalPeriod);
                    _calHeard = 7;
                }
                else if (_shot == "calibrate-video")
                {
                    ReadyVideoCalibration();
                }
                else if (_shot == "calibrate-video-run")
                {
                    StartVideoCalibration();
                    _calHeard = 3;
                    _calStart = Now - (CalFirst + 3 * CalPeriod - 0.35); // a gem a third of a second from the line
                }
                else if (_shot is "calibrate-done" or "calibrate-none")
                {
                    _calStage = CalStage.AudioDone;
                    _calResult = _shot == "calibrate-done" ? new CalibrationResult(28, 15, 9) : null;
                    _menuSel[Phase.Calibrate] = _shot == "calibrate-done" ? "use" : "again";
                }

                break;
            case "setup" or "setup-controller" or "setup-test" or "setup-tested" or "setup-timing":
                EnterSetup();
                if (_shot is "setup-test" or "setup-tested")
                {
                    ResetPadTest(0);
                    Array.Fill(_padSeen, true, 0, _shot == "setup-tested" ? 6 : 3);
                    GoSetup(_shot == "setup-tested" ? SetupStage.PadDone : SetupStage.PadTest);
                    _menuSel[Phase.Setup] = "next";
                }
                else if (_shot == "setup-controller")
                {
                    GoSetup(SetupStage.Controller);
                }
                else if (_shot == "setup-timing")
                {
                    StartSetupTiming();
                }

                break;
            case "tutorial" or "tutorial-first" or "tutorial-hammer" or "tutorial-surge" or "tutorial-retry" or "tutorial-end" or "tutorial-drums" or "tutorial-play" or "tutorial-pause":
                _controllerDrums = _shot == "tutorial-drums"; // no controller in a shot: the keyboard's wording
                EnterTutorial(offer: _shot == "tutorial");
                if (_shot is "tutorial-hammer" or "tutorial-surge")
                {
                    _controls.LastInputWasGuitar = true;
                    _tutorial!.Index = _shot == "tutorial-hammer" ? 3 : 4;
                    _tutorial.LastPct = 92;
                }
                else if (_shot == "tutorial-retry")
                {
                    _tutorial!.LastPct = 38;
                    GoTutorial(TutorialStage.Retry);
                }
                else if (_shot == "tutorial-end")
                {
                    _tutorial!.LastPct = 87;
                    GoTutorial(TutorialStage.End);
                }
                else if (_shot is "tutorial-play" or "tutorial-pause")
                {
                    _tutorial!.Audio.Wait();
                    _tutorial.Index = 2;
                    StartLesson();
                    _practice = Practice.At(SectionBreakdown.SectionsOf(_chart!), _chart!.DurationSec, TutorialLessonNow.Start);
                    _clock.Set(TutorialLessonNow.Start - 1.2, Now, running: _shot == "tutorial-play");
                    LoadPractice();
                    _phase = _shot == "tutorial-play" ? Phase.Playing : Phase.Paused;
                }

                break;
            case "patch-notes":
                OpenNotes();
                break;
            case "whats-new":
                OpenNotes(OwnNotes.Value[0].Build);
                break;
            case "update-offer" or "update-download" or "update-start" or "update-failed":
                _updater.Pretend(_shot switch
                {
                    "update-download" => Update.UpdateState.Downloading,
                    "update-start" => Update.UpdateState.Installing,
                    "update-failed" => Update.UpdateState.Failed,
                    _ => Update.UpdateState.Available,
                });
                OpenNotes();
                _notes!.Updating = _shot != "update-offer";
                _notes.OnPrimary = _shot is "update-offer" or "update-failed";
                break;
            case "report" or "report-note":
                EnterReport(fromMenu: false);
                if (_shot == "report-note")
                {
                    AskReport(ReportKinds[0].Label, ReportKinds[0].Ask);
                    _ask!.Question.Paste("Both of my guitars join as two players each. They're USB Guitar Hero guitars, plugged straight into the PC, and it happens as soon as I press green on the PLAY screen.");
                }

                break;
            case "setlist-empty":
                _shotEmptySetlist = true;
                EnterSetlist();
                break;
            case "explore":
                EnterExplore();
                break;
            case "explore-search":
                EnterExplore();
                _shotQuery = "armygedon"; // typed once the sources have answered, typo and all
                break;
            case "settings-sources":
                EnterSourcesPage();
                break;
            case "settings-source":
                EnterSourcesPage();
                OpenSource(Explore.SourceList.OfficialUrl);
                break;
            case "settings-graphics" or "settings-graphics-end" or "settings-graphics-sync":
                EnterGraphicsPage();
                if (_shot == "settings-graphics-end")
                {
                    _menuSel[Phase.Settings] = "back"; // the last row, so the list has scrolled
                }

                if (_shot == "settings-graphics-sync")
                {
                    _graphics = _graphics with { VSync = true, Vrr = true }; // the SYNC row on VARIABLE REFRESH, with its hint
                    _menuSel[Phase.Settings] = "vsync";
                }

                break;
            case "settings-account":
                // A sample code (never a real one): the page, the code and its QR code.
                EnterAccountPage();
                ShowSignInCode(new Online.DeviceAuthorization("shot", "WDJB-MJHT", "https://riffover.com/link",
                    "https://riffover.com/link?code=WDJB-MJHT", DateTime.UtcNow.AddMinutes(10), 5), openBrowser: false);
                break;
            case "settings-account-signed-in":
                ShotSignIn();
                EnterAccountPage();
                break;
            case "settings-sharing":
                // SHARE MY SONGS on, with a sample code (in memory only: nothing runs, nothing is saved).
                ShotSignIn();
                _settings.ShareSongs = true;
                _songServer.ShowSample("3DCHMPMW", "Sample Player's songs", 86);
                EnterSettings();
                _settingsSection = "songs";
                _menuSel[Phase.Settings] = "share";
                break;
            case "settings-sources-following":
                // People you follow who share: one on, one away (never-online codes don't show). Sample names only.
                ShotSignIn();
                _following = new[]
                {
                    new Explore.FollowedShare("sample-drummer", "Sample Drummer", true, "Sample Drummer's songs", "https://rooms.riffover.com/shares/K7Q2MXW4", "K7Q2MXW4"),
                    new Explore.FollowedShare("sample-bassist", "Sample Bassist", false, "Basement tapes", "https://rooms.riffover.com/shares/H3RT9PQW", "H3RT9PQW"),
                    new Explore.FollowedShare("sample-unused", "Sample Unused", false, "Never on", "https://rooms.riffover.com/shares/ABCDEFGH", "ABCDEFGH"),
                };
                _followingStatus = new()
                {
                    ["K7Q2MXW4"] = new Explore.ShareStatus("K7Q2MXW4", true, "Sample Drummer's songs", 86, DateTime.UtcNow),
                    ["H3RT9PQW"] = new Explore.ShareStatus("H3RT9PQW", false, "Basement tapes", 12, DateTime.UtcNow.AddHours(-3)),
                    ["ABCDEFGH"] = new Explore.ShareStatus("ABCDEFGH", false, null, 0, null),
                };
                _followingLoaded = true;
                EnterSourcesPage();
                _menuSel[Phase.Settings] = "follow:H3RT9PQW";
                break;
            case "studio":
                _phase = Phase.Studio;
                break;
            case "studio-learn":
                _phase = Phase.Studio;
                OpenLearnPage();
                break;
            case "studio-charts":
                _phase = Phase.Studio;
                OpenChartsList();
                break;
            case "studio-versions" or "studio-version":
                _phase = Phase.Studio;
                OpenChartsList();
                OpenVersions(_songKey);
                if (_shot is "studio-version" && SongByKey(_songKey) is { } shotSong && VersionInUse(shotSong) is { } shotVersion)
                {
                    OpenVersion(shotVersion);
                }

                break;
            case "confirm-delete-song" or "confirm-delete-song-action" or "confirm-delete-version" or "confirm-forget" or "confirm-delete-list" or "confirm-onpc":
                ShotConfirm(); // the confirmation dialog, over a made-up song (Main.ConfirmShots.cs)
                break;
            case "studio-publish" or "studio-publish-update" or "studio-publish-signed-out" or "studio-versions-published":
                // PUBLISH for a song you charted (the first with a version people made): signed out, not published yet,
                // or published at its oldest such version (so a newer one reads UPDATE PUBLISHED · V… → V…).
                _phase = Phase.Studio;
                var publishSong = _library.Where(CanVersion).FirstOrDefault(x => ChartVersions.List(x.Path).Any(v => Online.PublishRequest.WhyNot(v).Length == 0))
                    ?? _library.FirstOrDefault(CanVersion);
                if (publishSong == null)
                {
                    break;
                }

                if (_shot != "studio-publish-signed-out")
                {
                    ShotSignIn();
                    PublishedCharts.Replace(_account.Username, new System.Collections.Generic.List<Online.PublishedChart>()); // nothing left from an earlier shot
                }

                if (_shot is "studio-publish-update" or "studio-versions-published"
                    && ChartVersions.List(publishSong.Path).Where(v => Online.PublishRequest.WhyNot(v).Length == 0).MinBy(v => v.Number) is { } oldest)
                {
                    PublishedCharts.Put(_account.Username, new Online.PublishedChart
                    {
                        Id = "00000000-0000-4000-8000-000000000000", TrackKey = publishSong.TrackKey, Title = publishSong.Title, Artist = publishSong.Artist,
                        Status = "approved", Version = oldest.Number, VersionSha256 = oldest.Sha256, How = oldest.How, Revision = 1, Url = "https://riffover.com/explore",
                    });
                }

                OpenChartsList();
                OpenVersions(publishSong.TrackKey);
                if (_shot != "studio-versions-published")
                {
                    OpenPublish(publishSong.TrackKey);
                }

                break;
            case "studio-made":
                _phase = Phase.Studio;
                OpenLearnPage();
                _studioMade = (_songKey, _songSnap.Title);
                break;
            case "studio-getchart":
                _phase = Phase.Studio;
                OpenLearnPage();
                _shotMatchPending = true;
                break;
            case "explore-onpc" or "explore-onpc-focus":
                // ON THIS PC: everything Riffover keeps, biggest first (confirm-onpc: asking to delete one).
                EnterExplore();
                ExploreSetTab(TabYours);

                if (_shot == "explore-onpc-focus")
                {
                    _exploreFocus = 2; // the buttons, on DELETE
                }

                break;
            case "explore-installed":
                // FREE SONGS with the first downloaded song selected (download one first).
                EnterExplore();
                ExploreNav(Math.Max(0, FreeSongs.FindIndex(s => _catalog.Installed.ContainsKey(s.Id))));
                break;
            case "part" or "part-difficulty" or "part-soon" or "part-mods" when song != null:
                EnterPartSelect(song, Phase.Setlist);
                P1.Step = _shot == "part-difficulty" ? 1 : 0;
                P1.Instrument = _shot == "part-soon" ? 1 : 0;
                if (_shot == "part-mods")
                {
                    OpenMods();
                }

                break;
            case "part-expert-plus" when song != null:
                // Drums with a 2x kick: five difficulties, Expert+ in its own color.
                var withPlus = new System.Collections.Generic.Dictionary<Instrument, int[]>(song.Parts) { [Instrument.Drums] = new[] { 120, 240, 360, 480, 530 } };
                EnterPartSelect(song with { Parts = withPlus }, Phase.Setlist);
                P1.Instrument = Math.Max(0, _partChoices.FindIndex(i => i.Instrument == Instrument.Drums));
                P1.Step = 1;
                P1.Difficulty = 4;
                break;
            case "part-six" or "part-six-difficulty" when song != null:
                // A song whose chart has every part: six columns (bass picked, for the difficulty shot).
                var every = Enum.GetValues<Instrument>().Where(i => i != Instrument.Vocals).ToDictionary(i => i, _ => new[] { 120, 240, 360, 480 });
                EnterPartSelect(song with { Parts = every }, Phase.Setlist);
                P1.Instrument = 1;
                P1.Step = _shot == "part-six-difficulty" ? 1 : 0;
                break;
            case "settings" or "settings-sound" or "settings-sync" or "settings-play" or "settings-controllers" or "settings-display" or "settings-songs" or "settings-privacy" or "settings-help" or "settings-highway" or "settings-feel" or "settings-show":
                _phase = Phase.Settings;
                if (_shot != "settings")
                {
                    _settingsSection = _shot["settings-".Length..];
                }

                break;
            case "tour" or "tour-gigs" or "tour-boosts" or "tour-set" or "tour-over":
                TourShot(_shot); // Main.TourShots.cs
                break;
            case "bind-drums":
                _phase = Phase.Binding;
                _controls.BeginBinding(drums: true);
                break;
            case "cue":
                if (song != null)
                {
                    _cueSong = song;
                }

                _phase = Phase.Cue;
                break;
            case "editor":
                if (song != null)
                {
                    // The editor on the shot song, cursor mid-song, one gem just toggled.
                    P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
                    OpenEditor(song, _songSnap);
                    if (_edit != null)
                    {
                        _edit.Edit.MoveTo(40);
                        _edit.Edit.Toggle(2);
                        ParkEditorClock();
                    }
                }

                break;
            case "record-take":
                _chart = song == null ? null : ChartLibrary.TryLoad(song.Path, out _);
                if (song != null)
                {
                    // Two takes of a song with a chart, the second one picked, lined up gently.
                    P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
                    _rec = new RecordSession { Key = song.TrackKey, Title = song.Title, Artist = song.Artist, Guide = _chart, Source = _songSnap, PartBefore = MyPart, ShowGuide = true, Reviewing = true, LineUp = 1 };
                    _rec.Takes.Add(new RecordedTake { Number = 1, Notes = new(), Count = 112, Length = 64, Instrument = Instrument.Guitar });
                    _rec.Takes.Add(new RecordedTake { Number = 2, Notes = new(), Count = 388, Length = 211, Instrument = Instrument.Guitar });
                    _rec.Current = 1;
                }

                _phase = Phase.Studio;
                _menuSel[Phase.Studio] = "save";
                break;
            case "intro" or "playing" or "surge" or "paused" or "paused-difficulty" or "paused-highway" or "paused-practice" or "paused-players" or "paused-join" or "results" or "results-combo" or "results-timing" or "results-rate" or "results-tour" or "drums" or "drums-pro" or "extras" or "lanes" or "recording" or "vocals":
                _chart = song == null ? null : ChartLibrary.TryLoad(song.Path, out _);
                if (_chart != null && !_chart.Has(P1.Part.Instrument))
                {
                    // The saved part (bass, say) isn't in this chart: guitar, so the highway has notes.
                    P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
                }

                if (_shot == "extras" && _chart != null)
                {
                    // Open notes, taps and a 3/4 time signature, to check how they're drawn.
                    P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
                    var notes = _chart.NotesFor(Instrument.Guitar, Difficulty.Expert);
                    for (var i = 0; i < notes.Count; i++)
                    {
                        if (notes[i].T is > 40 and < 45)
                        {
                            notes[i].Open = i % 5 == 0;
                            notes[i].Tap = i % 5 == 2;
                            notes[i].Len = notes[i].Open && i % 10 == 0 ? 0.6 : notes[i].Len;
                        }
                    }

                    _chart.Parts[Chart.Key(Instrument.Guitar)][Chart.Key(Difficulty.Expert)] = notes;
                    _chart.TimeSignatures = new() { new TimeSignature { T = _chart.Beats.FirstOrDefault(), Num = 3, Den = 4 } };
                }

                if (_shot == "drums-pro" && _chart != null)
                {
                    // A pro kit: cymbals, accents, ghosts, a roll, and a fill with Surge ready.
                    P1.Part = new Part(Instrument.Drums, Difficulty.Expert);
                    var drums = FakeDrums(_chart);
                    foreach (var n in drums)
                    {
                        n.Cymbal = n.Lane is 2 or 4 && n.T % 1 < 0.6;
                        n.Accent = n.Lane == 1 && n.T % 4 < 1;
                        n.Ghost = n.Lane == 3;
                    }

                    _chart.Parts[Chart.Key(Instrument.Drums)] = new() { ["expert"] = drums };
                    _chart.Lanes = new() { ["drums"] = new() { ["expert"] = new() { new LaneMarker { T = 41.5, Len = 1.2, Kind = LaneKind.Single } } } };
                    _chart.Fills = new() { ["drums"] = new() { ["expert"] = new() { new Phrase { T = 42.4, Len = 0.8 } } } };
                }

                if (_shot == "lanes" && _chart != null)
                {
                    // Guitar: a trill, a solo and the big rock ending.
                    P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
                    _chart.Lanes = new() { ["guitar"] = new() { ["expert"] = new() { new LaneMarker { T = 40.5, Len = 1.5, Kind = LaneKind.Double } } } };
                    _chart.Solos = new() { ["guitar"] = new() { ["expert"] = new() { new Phrase { T = 39, Len = 3.5 } } } };
                    _chart.BigRockEndings = new() { ["guitar"] = new() { new Phrase { T = 42.6, Len = 1.6 } } };
                }

                if (_shot == "drums" && _chart != null)
                {
                    P1.Part = new Part(Instrument.Drums, Difficulty.Expert);
                    if (!_chart.Has(Instrument.Drums))
                    {
                        _chart.Parts[Chart.Key(Instrument.Drums)] = new() { ["expert"] = FakeDrums(_chart) };
                    }
                }

                if (_shot == "vocals" && _chart != null)
                {
                    // Player 1 sings (a made-up line on charts without one); in a band shot the others play.
                    P1.Part = new Part(Instrument.Vocals, Difficulty.Expert);
                    if (_chart.LeadVocalPart == null)
                    {
                        _chart.Vocals = new() { [Chart.LeadVocals] = FakeVocals(_chart) };
                    }
                }

                if (_shot == "recording" && _chart != null && song != null)
                {
                    // A take underway, guide on: the song's chart coming down, what's been played rising behind the strike line.
                    P1.Part = new Part(Instrument.Guitar, Difficulty.Expert);
                    _rec = new RecordSession { Key = song.TrackKey, Title = song.Title, Artist = song.Artist, Guide = _chart, Source = _songSnap, PartBefore = MyPart, ShowGuide = true };
                }

                if (_chart != null)
                {
                    LoadJudge(0);
                    if (_rec?.Live is { } live)
                    {
                        static bool[] F(params int[] lanes) => Enumerable.Range(0, 5).Select(lanes.Contains).ToArray();
                        live.Frets(37.9, F(0)); live.Strum(38.0, F(0)); live.Frets(38.2, F());
                        live.Frets(38.4, F(1, 3)); live.Strum(38.45, F(1, 3)); live.Frets(39.0, F());
                        live.Frets(39.1, F(2)); live.Strum(39.15, F(2)); live.Frets(39.3, F(2, 4)); live.Advance(39.4);
                        live.Frets(39.5, F()); live.Strum(39.6, F());
                        live.Frets(39.7, F(1)); live.Strum(39.75, F(1));
                        _rec.Takes.Add(new RecordedTake { Number = 1, Notes = new(), Count = 1, Length = 1, Instrument = Instrument.Guitar });
                    }

                    if (_shot == "drums-pro")
                    {
                        P1.Judge.DebugSetSurge(0.6f, active: false); // fills show while Surge is ready
                    }

                    // The Surge shot looks at the first Surge phrase as it comes in.
                    var phrase = P1.Judge.Notes.FirstOrDefault(n => n.SurgePhrase >= 0);
                    var at = _shot == "surge" && phrase != null ? phrase.T - 0.6 : 40;
                    if (_shot == "vocals" && _chart.LeadVocalPart is { } part)
                    {
                        // The vocal track mid-line: the virtual singer a little sharp, missing a note here and there,
                        // into player 1's own judge (as a microphone would be).
                        if (part.Notes.FirstOrDefault(n => n.T >= at && !n.Spoken && n.Len > 0.2) is { } sungNote)
                        {
                            at = sungNote.T + sungNote.Len * 0.6; // partway into a sung note, so the pitch cursor shows
                        }

                        var judge = P1.Vocal;
                        var singer = new Game.Vocals.VirtualSinger(part, 16000) { OffBy = 0.35, Skip = 0.08 };
                        var tracker = new Game.Vocals.PitchTracker(16000);
                        var from = Math.Max(0, at - 12);
                        tracker.Push(singer.Render(from, at + 0.02), r => judge.Sing(r with { T = r.T + from }));
                        judge.Advance(at);
                        judge.DebugSetSurge(0.5f);
                    }

                    _clock.Set(at, Now, running: _shot is not ("paused" or "paused-difficulty" or "paused-highway" or "paused-practice" or "paused-players" or "paused-join" or "vocals"));
                }

                _phase = _shot switch { "intro" => Phase.Intro, "paused" or "paused-difficulty" or "paused-highway" or "paused-practice" or "paused-players" or "paused-join" => Phase.Paused, _ => Phase.Playing };
                if (_shot == "paused-players")
                {
                    ShowPlayers(Guests.Count > 0 ? DropStep.List : DropStep.Wait);
                }
                else if (_shot == "paused-join")
                {
                    ShowPlayers(DropStep.Wait);
                    TakeNewPlayer(InputDevices.FirstXboxOne + 5);
                }
                else if (_shot == "paused-difficulty")
                {
                    OpenDifficulty();
                }
                else if (_shot == "paused-practice" && _chart != null)
                {
                    _practice = Practice.At(SectionBreakdown.SectionsOf(_chart), _chart.DurationSec, 20);
                }
                else if (_shot == "paused-highway")
                {
                    OpenLook();
                }

                _clicksPlayed = 3;
                if (_shot is "results" or "results-combo" or "results-timing" or "results-rate" or "results-tour")
                {
                    _phase = Phase.Results;
                    _timingFixMs = 35;
                    _results = new ResultsInfo(_songSnap.Title, _songSnap.Artist, "Encore!", 4, 184_250, 91, 412, 452, 87, 301,
                        "New best! (was 160,900)", true, false, "YOU HIT 34 MS LATE ON AVERAGE", new List<SectionResult>
                        {
                            new("Intro", 0, 14, 22, 22), new("Verse 1", 14, 44, 70, 74), new("Chorus", 44, 66, 61, 64),
                            new("Verse 2", 66, 96, 66, 72), new("Solo", 96, 128, 58, 86), new("Chorus", 128, 150, 63, 64),
                            new("Outro", 150, 170, 72, 72),
                        })
                        {
                            Goals = SongGoals.All.Select((g, i) => new GoalHud(SongGoals.Text(g, 452), i < 2, i == 1)).ToList(),
                        };
                    if (_shot == "results-tour")
                    {
                        TourShot(_shot); // Main.TourShots.cs
                    }

                    if (_shot == "results-timing")
                    {
                        // A steady player a little late, with a few flubs.
                        var j = new Judge();
                        j.SetLeniency(Leniency.Standard);
                        j.Load(Enumerable.Range(0, 400).Select(i => new Note { T = i + 1, Lane = 0 }), 0);
                        var rng = new Random(4);
                        for (var i = 0; i < 400; i++)
                        {
                            j.Strum(i + 1 + 0.034 + (rng.NextDouble() + rng.NextDouble() + rng.NextDouble() - 1.5) * 0.045, new[] { true, false, false, false, false });
                            if (i % 40 == 7)
                            {
                                j.Strum(i + 1.5, new[] { true, false, false, false, false });
                            }
                        }

                        _timings.Add((0, TimingReport.Of(j, "Guitar Expert")!));
                        OpenTiming();
                    }

                    if (_shot == "results-combo")
                    {
                        _results = _results with { Banner = "Full combo!", Stars = 5, AccuracyPct = 100, Hits = 452, MaxStreak = 452, Sections = _results.Sections!.Select(x => x with { Hits = x.Total }).ToList() };
                    }

                    if (_shot == "results-rate")
                    {
                        // A finished run of a free song, signed in, rated good.
                        _rateRef = "official:shot-song";
                        _myVotes[_rateRef] = Online.Vote.Up;
                        _menuSel[Phase.Results] = "rate-up";
                    }
                }

                break;
            default:
                _phase = Phase.Menu;
                Toast($"Charted “{_songSnap.Title}”!", "It's in your setlist on all four difficulties. PLAY IT now, or AUTO CHART AGAIN for another version.");
                break;
        }
    }

    /// <summary>
    /// A sung part on the chart's beat grid, for the vocals shot on charts without one: lines of a beat a syllable from
    /// 28 s, two beats' rest between, with a slide and a spoken word.
    /// </summary>
    private static VocalPart FakeVocals(Chart chart)
    {
        var part = new VocalPart();
        string[][] lines =
        {
            new[] { "Turn", "the", "lights", "down", "+", "low" },
            new[] { "We're", "run-", "ning", "out", "of", "night" },
            new[] { "Hey!#", "sing", "it", "back", "to", "me" },
            new[] { "Ev-", "'ry", "word", "+", "a-", "live" },
        };
        int[][] pitches = { new[] { 60, 62, 64, 67, 69, 67 }, new[] { 64, 64, 62, 60, 62, 64 }, new[] { 0, 67, 69, 71, 69, 67 }, new[] { 60, 64, 67, 72, 71, 69 } };
        var beat = chart.Beats.FindIndex(b => b >= 28);
        for (var round = 0; round < 6 && beat >= 0; round++)
        {
            for (var l = 0; l < lines.Length && beat + 8 < chart.Beats.Count; l++)
            {
                var start = chart.Beats[beat];
                for (var k = 0; k < lines[l].Length; k++)
                {
                    var t = chart.Beats[beat + k];
                    var len = (chart.Beats[beat + k + 1] - t) * 0.85;
                    part.Notes.Add(new VocalNote { T = t, Len = len, Pitch = pitches[l][k], Lyric = lines[l][k] });
                }

                part.Phrases.Add(new Phrase { T = start, Len = chart.Beats[beat + lines[l].Length] - start });
                beat += lines[l].Length + 2;
            }
        }

        return part;
    }

    /// <summary>A plain rock beat on the chart's beat grid, for screenshots of charts learned before drums.</summary>
    /// <remarks>Also used for player 2's drums in the 2p- shots.</remarks>
    private static System.Collections.Generic.List<Note> FakeDrums(Chart chart)
    {
        var notes = new System.Collections.Generic.List<Note>();
        for (var i = 0; i + 1 < chart.Beats.Count; i++)
        {
            var t = chart.Beats[i];
            var half = (chart.Beats[i + 1] - t) / 2;
            notes.Add(new Note { T = t, Lane = i % 2 == 0 ? 0 : 1 });
            notes.Add(new Note { T = t, Lane = i % 8 == 0 ? 4 : 2 });
            notes.Add(new Note { T = t + half, Lane = i % 4 == 3 ? 3 : 2 });
        }

        return notes;
    }

    private string _shotQuery = "";
    private bool _shotMatchPending;
    private Task<IReadOnlyList<Explore.Offer>>? _shotMatch;

    /// <summary>Explore shots: whether the sources have answered what the shot shows.</summary>
    private bool ShotReady()
    {
        switch (_shot)
        {
            case "explore" or "settings-sources" or "settings-source":
                return !_hub.Loading && (_shot != "explore" || BrowseRows.Count > 0);
            case "explore-search":
                if (_hub.Loading)
                {
                    return false;
                }

                if (_shotQuery.Length > 0)
                {
                    foreach (var c in _shotQuery)
                    {
                        ExploreSetQuery(_exploreQuery + c);
                    }

                    _shotQuery = "";
                    return false;
                }

                return _hub.SearchResults(_exploreQuery) is { Pending: false } && _hub.Suggestions(_exploreQuery).Count > 0;
            case "studio-getchart":
                if (_hub.Loading)
                {
                    return false;
                }

                if (_shotMatchPending)
                {
                    // A catalog song that isn't in this setlist, as if it were playing in the music app.
                    var song = _catalog.Index?.Songs.FirstOrDefault(s => FindSong(new MediaSnapshot("", s.Title, s.Artist, "", PlaybackState.Playing, 30, s.DurationSec, DateTimeOffset.UtcNow, true)) == null);
                    if (song == null)
                    {
                        return false;
                    }

                    _songSnap = new MediaSnapshot("", song.Title, song.Artist, "", PlaybackState.Playing, 30, song.DurationSec, DateTimeOffset.UtcNow, true);
                    _shotMatch = _hub.MatchAsync(song.Artist, song.Title, song.DurationSec, "", System.Threading.CancellationToken.None);
                    _shotMatchPending = false;
                    return false;
                }

                if (_shotMatch is { IsCompleted: true } m)
                {
                    _matchCache[_songSnap.TrackKey] = new MatchEntry(Now, m.Result);
                    _menuSel[Phase.Studio] = "getchart";
                    _shotMatch = null;
                }

                return _shotMatch == null && MatchesFor(_songSnap).Count > 0;
            default:
                return true;
        }
    }

    /// <summary>True while a screenshot is being taken: skips the real game logic.</summary>
    private bool TickShot()
    {
        if (_shot == null)
        {
            return false;
        }

        if (_shotFrames == 89 && _shotWaited++ < 900)
        {
            // Hold the capture until the sources have answered, then a few frames more for the screen to show it.
            _shotSettled = ShotReady() ? _shotSettled + 1 : 0;
            if (_shotSettled < 10)
            {
                return true;
            }
        }

        if (_shotTiming > 0 && _shotFrames >= 89 && TickTiming())
        {
            return true;
        }

        _shotFrames++;
        if (_shotNoHud)
        {
            _hud.Visible = false;
        }

        if (_shotFrames == 2 && _shotHide.Length > 0)
        {
            // Debug: --hide=a-b hides stage children a..b (by index) to bisect rendering issues.
            var hidden = new System.Collections.Generic.HashSet<int>();
            foreach (var range in _shotHide.Split(','))
            {
                var parts = range.Split('-');
                for (var k = int.Parse(parts[0]); k <= int.Parse(parts[^1]); k++)
                {
                    hidden.Add(k);
                }
            }

            var kids = _stage.GetChildren();
            for (var i = 0; i < kids.Count; i++)
            {
                if (kids[i] is Node3D n3)
                {
                    GD.Print($"[shot] child {i}: {n3.GetType().Name} {n3.Position} {(hidden.Contains(i) ? "HIDDEN" : "")}");
                    if (hidden.Contains(i))
                    {
                        n3.Visible = false;
                    }
                }
            }
        }
        if (_shot == "surge" && _shotFrames == 5)
        {
            P1.Judge.DebugSetSurge(0.4f, false);
        }

        if (_shotSurge is { } surge && _shotFrames == 5)
        {
            P1.Judge.DebugSetSurge(_shotEarn ? Math.Max(0, surge - 0.25f) : surge, _shotSurgeOn);
        }

        if (_shotSurge is { } earned && _shotEarn && _shotFrames == 82)
        {
            P1.Judge.DebugSetSurge(earned, _shotSurgeOn); // a phrase completes: the rail flashes what it earned
        }

        if (_shotFrames == 70)
        {
            ShotTwoPlayerMoment();
        }

        ShotSurgeFrame();

        if (_shot is "playing" or "surge" or "drums" && _shotFrames == 70)
        {
            // Fake a hot streak so the HUD and stage show it.
            for (var i = 0; i < 3; i++)
            {
                _stage.Hit(i * 2);
            }

            ShowJudgement(P1, "PERFECT", "", Riffover.UI.Brand.AmberHot);
            Banner(P1, "SURGE READY!");
        }

        if (_shot == "vocals" && _shotFrames == 70)
        {
            ShowJudgement(P1, "GREAT", "+300", Riffover.UI.Brand.Green);
            Banner(P1, "SURGE READY! SING OUT");
        }

        if (_shot is "playing" or "drums" && _shotFrames == 84)
        {
            // A streak milestone a few frames before the shot: every STREAK box mid-pop.
            foreach (var p in OnStage)
            {
                p.StreakMilestone = 50;
                p.StreakSerial++;
            }
        }

        if (_shotMeasure > 0 && _shotFrames >= 30)
        {
            // Time frames after a warm-up: CPU frame time, GPU time, and what the stage drew.
            var vp = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(vp, true);
            _shotTimes.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp));
            if (_shotTimes.Count >= _shotMeasure)
            {
                var gpu = _shotTimes.Skip(5).OrderBy(t => t).ToList();
                var draws = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
                var prims = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
                GD.Print($"[perf] {_graphics.Preset} {DisplayServer.WindowGetSize()} on {RenderingServer.GetVideoAdapterName()}, scale {_graphics.RenderScale}% crowd {_stage.CrowdCount} people, "
                    + $"{_stage.CrowdFigureTriangles} tris/figure, band {_stage.BandTriangles.Member} tris/member + {_stage.BandTriangles.Props} gear; GPU median {gpu[gpu.Count / 2]:0.00} ms, p95 {gpu[(int)(gpu.Count * 0.95)]:0.00} ms; "
                    + $"fps {Engine.GetFramesPerSecond():0}; draws {draws}, primitives {prims}");
                GetTree().Quit();
            }

            return true;
        }

        if (_shotBurst && _shotFrames == 88)
        {
            _stage.CrowdBurst(1);
        }

        if (_shotFrames >= 90 && (_shotFrames - 90) % _shotStep == 0)
        {
            var img = GetViewport().GetTexture().GetImage();
            var k = (_shotFrames - 90) / _shotStep;
            var path = _shotOut.Length > 0 ? _shotOut : "user://shot.png";
            if (_shotStrip > 0)
            {
                path = path.Replace(".png", $"_{k:00}.png");
            }

            img.SavePng(path);
            if (k + 1 >= Math.Max(1, _shotStrip))
            {
                GetTree().Quit();
            }
        }

        return true;
    }

    /// <summary>
    /// --timing: with the frame rate capped at 30 (during a song), how often the main loop runs (and
    /// so how often input is read and stamped) and how often a frame is drawn.
    /// </summary>
    private bool TickTiming()
    {
        var now = Time.GetTicksUsec() / 1e6;
        if (_timingFrom == 0)
        {
            _pacer.Configure(30, vsync: false);
            _timingFrom = _timingLast = now + 1; // settle for a second
            return true;
        }

        if (now < _timingFrom)
        {
            _timingLast = now;
            return true;
        }

        _timingMaxGap = Math.Max(_timingMaxGap, now - _timingLast);
        (_timingPrevDrew ? _timingDrawGaps : _timingGaps).Add((now - _timingLast) * 1000);
        _timingPrevDrew = FramePacer.DrawThisFrame;
        _timingLast = now;
        _timingLoops++;
        _timingDrawn += FramePacer.DrawThisFrame ? 1 : 0;
        var span = now - _timingFrom;
        if (span >= _shotTiming)
        {
            GD.Print($"[timing] phase {_phase}, cap 30: loop {_timingLoops / span:0} Hz (longest gap {_timingMaxGap * 1000:0.0} ms), "
                + $"drawn {_timingDrawn / span:0.0} fps. Input is stamped once per loop, so at most {_timingMaxGap * 1000:0.0} ms late.");
            static string Stats(List<double> g)
            {
                g.Sort();
                return g.Count == 0 ? "-" : $"median {g[g.Count / 2]:0.0} ms, p99 {g[(int)(g.Count * 0.99)]:0.0} ms, max {g[^1]:0.0} ms";
            }

            GD.Print($"[timing] gaps between loops: plain {Stats(_timingGaps)}; after a drawn frame {Stats(_timingDrawGaps)}");
            GetTree().Quit();
        }

        return true;
    }

    private void ShotOverrides(HudModel m)
    {
        if (_shot == null)
        {
            return;
        }

        ShotConfirmKeep();
        m.HasTrack = true;
        m.Title = _songSnap.Title;
        m.Artist = _songSnap.Artist;
        m.PlayerPlaying = true;
        if (_shot is "title" or "menu" or "studio" or "studio-learn" or "studio-made" or "studio-charts" or "studio-versions" or "studio-version" or "confirm-delete-song" or "confirm-delete-song-action" or "confirm-delete-version")
        {
            m.Learned = _learnedKeys.Contains(_songKey);
        }

        m.LearnThrough = 64;
        m.LearnDuration = _songSnap.DurationSec;
        m.Level = 0.3f + 0.5f * MathF.Abs(MathF.Sin(_shotFrames * 0.4f));
        m.Score = 48_350;
        m.Streak = 27;
        m.Multiplier = 3;
        m.AccuracyPct = 94;
        m.SongProgress = 0.32;
        if (_shotCrowd is { } crowd)
        {
            m.Health = crowd;
            m.NoFail = !_shotFail;
            _stage.SetCrowd(crowd, !_shotFail);
        }
        if (_shot == "setlist-long")
        {
            // Long names from streams and live bootlegs: they must cut or scroll, never resize anything.
            const string longTitle = "The Extremely Long Live Bootleg Version Of This Song (Remastered Deluxe Edition)";
            const string longArtist = "An Artist With A Very Long Name And Several Featured Guests Besides";
            m.Setlist = m.Setlist.Select((r, i) => i % 2 == 0 ? r with { Title = longTitle, Artist = longArtist } : r).ToList();
            if (m.Detail != null)
            {
                m.Detail = m.Detail with { Title = longTitle, Artist = longArtist };
            }
        }
    }

    /// <summary>Shots: a few favorites and two lists, made from whatever songs this PC has (never the player's file).</summary>
    private void ShotSonglists()
    {
        var songs = _library.OrderByDescending(x => x.LearnedAt).ToList();
        for (var i = 0; i < songs.Count; i += 3)
        {
            _songlists.ToggleFavorite(RefOf(songs[i]));
        }

        var road = _songlists.CreateList("Road trip");
        foreach (var x in songs.Take(4))
        {
            _songlists.Add(road, RefOf(x));
        }

        _songlists.Add(road, new SongRef("someone|not here|200", "Not Here", "Someone"));
        _songlists.CreateList("Warm-ups");
    }
}
