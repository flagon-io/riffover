using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Bridge;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;
using Riffover.Platform;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Menus: main, setlist, settings, waiting for the music app, pause and results.
///
/// The same actions from every input: keyboard (arrows, Enter, Esc), guitar (strum up/down to
/// move, green to pick, red to go back, yellow/blue to change a value) and mouse (hover, click,
/// wheel). Selection is kept per screen by entry id, so it survives the list changing.
/// </summary>
public partial class Main
{
    private sealed record MenuEntry(string Id, MenuItem Item, Action? Activate = null, Action<int>? Adjust = null);

    private readonly Dictionary<Phase, string> _menuSel = new();
    private List<MenuEntry> _entries = new();
    private bool _showDebug;
    private int _timingFixMs;

    // Setlist
    private enum SortMode
    {
        Recent,
        Title,
        Artist,
        Album,
        Pack,
    }

    /// <summary>The songs folder a song sits in under its pack (Guitar Hero World Tour/Song → "Guitar Hero World Tour"), or "".</summary>
    private static string PackOf(SongEntry s) =>
        s.Provenance?.ImportedFrom is { } from ? System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(System.IO.Path.TrimEndingDirectorySeparator(from))) ?? "" : "";

    private static string AlbumOf(SongEntry s) => s.Provenance?.Source.Album ?? "";

    /// <summary>What the setlist is sorted on, for jumping a group at a time (Recent has none).</summary>
    private string SortKey(SongEntry s) => _sort switch
    {
        SortMode.Title => s.Title,
        SortMode.Artist => s.Artist,
        SortMode.Album => AlbumOf(s),
        SortMode.Pack => PackOf(s),
        _ => "",
    };

    /// <summary>
    /// The group a song is in when jumping: the first letter (digits and symbols together as #), or the whole pack name
    /// when sorted by pack (a pack is a group of its own).
    /// </summary>
    private string SortGroup(SongEntry s)
    {
        var key = SortKey(s).TrimStart();
        if (_sort == SortMode.Pack)
        {
            return key;
        }

        var lead = key.TrimStart('(', '[', '"', '\'', '.').FirstOrDefault();
        return char.IsLetter(lead) ? char.ToUpperInvariant(lead).ToString() : "#";
    }

    private List<SongEntry> _filtered = new();
    private int _setIndex;
    private int _setTop;
    private string _query = "";
    private SortMode _sort = SortMode.Recent;
    private const int SetlistVisible = 7;

    // Cue (waiting for the music app to play the picked song)
    private SongEntry? _cueSong;
    private bool _cueRelearn;
    private string _cueApp = "";

    /// <summary>A song or artist name cut to fit in a sentence: streams and bootlegs can have very long ones.</summary>
    private static string Short(string s, int max = 30) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";

    // --- Entries -------------------------------------------------------------

    private List<MenuEntry> BuildEntries(MediaSnapshot snap) => _phase switch
    {
        Phase.Menu => MainMenu(snap),
        Phase.Room => RoomMenu(),
        Phase.Studio => StudioMenu(snap),
        Phase.Settings => _settingsPage switch
        {
            SettingsPage.Sources => SourcesMenu(),
            SettingsPage.Account => AccountMenu(),
            SettingsPage.Graphics => GraphicsMenu(),
            SettingsPage.Friends => FriendsMenu(),
            SettingsPage.Report => ReportMenu(),
            SettingsPage.PatchNotes => PatchNotesMenu(),
            _ => Sectioned(WithAccountEntry(WithSourcesEntry(WithImportEntries(SettingsMenu())))),
        },
        Phase.Setlist when _listsOpen => ListsMenu(),
        Phase.Part when ModsOpen => ModsMenu(), // Main.Mods.cs, over part select
        Phase.Setlist when SetlistEmpty => EmptySetlistMenu(snap),
        Phase.Paused when DroppingIn => PlayersMenu(), // Main.DropIn.cs, over the pause menu
        Phase.Paused when PickingDifficulty != null => DifficultyMenu(), // Main.Difficulty.cs, over the pause menu
        Phase.Paused when SettingLook != null => LookMenu(), // Main.Look.cs, over the pause menu
        Phase.Paused => PauseMenu(),
        Phase.Calibrate when !CalibrationRunning => CalibrationMenu(),
        Phase.Setup when !PadTestRunning => SetupMenu(), // Main.Setup.cs
        Phase.Tour => TourMenu(), // Main.Tour.cs
        Phase.Tutorial => TutorialMenu(), // Main.Tutorial.cs
        Phase.Results when TimingShown != null => TimingMenu(), // Main.Timing.cs, over the results
        Phase.Results => ResultsMenu(),
        _ => new List<MenuEntry>(),
    };

    /// <summary>PLAY with nothing in it: the page is three ways to get a first song instead of a list.</summary>
    private bool SetlistEmpty => _phase == Phase.Setlist && (_library.Count == 0 || _shotEmptySetlist);

    /// <summary>Shots only: "setlist-empty" shows the empty page whatever's on this PC.</summary>
    private bool _shotEmptySetlist;

    /// <summary>
    /// The empty setlist's ways in, drawn as three cards (Label: the card's title, Badge: where it goes, Value: its
    /// button): free songs in EXPLORE, chart what's playing in STUDIO, or charts already on this PC. Each opens the
    /// place it names, so the first song is one press away. ◀ ▶ and ▲ ▼ both move between them.
    /// </summary>
    private List<MenuEntry> EmptySetlistMenu(MediaSnapshot snap)
    {
        var playing = snap.HasTrack && snap.Title.Length > 0;
        var free = _catalog.AllSongs().Count;
        var folders = _settings.SongFolders.Count;
        return new List<MenuEntry>
        {
            new("free", new MenuItem("PLAY FREE SONGS", "BROWSE EXPLORE",
                (free > 0 ? $"{free} openly licensed songs, " : "Openly licensed songs, ") +
                "each with a hand-made chart. They play right here, no music app needed: download one and it's on your setlist.",
                Badge: "EXPLORE"),
                EnterExplore),
            !HasMusicApp
                ? new("chart", new MenuItem("RECORD A CHART", "OPEN STUDIO",
                    $"Get a free song from EXPLORE, then RECORD or EDIT its chart in STUDIO → YOUR CHARTS. Charting songs from your music app is coming to {Capabilities.OsName}.",
                    Badge: "STUDIO"),
                    EnterStudioMenu)
                : new("chart", new MenuItem("CHART ANY SONG", "OPEN CREATE",
                playing
                    ? $"“{Short(snap.Title)}” is playing in {AppLabel(snap)}. AUTO CHART listens once and charts it for guitar and drums, or RECORD writes down what you play over it."
                    : "Play any song in your music app. AUTO CHART listens once and charts it for guitar and drums, or RECORD writes down what you play over it.",
                Badge: "STUDIO"),
                () =>
                {
                    EnterStudioMenu();
                    OpenLearnPage();
                }),
            new("folder", new MenuItem("BRING YOUR CHARTS", folders == 0 ? "CHOOSE A FOLDER" : "OPEN SETTINGS",
                folders == 0
                    ? "Community charts on this PC (song.ini with notes.chart or notes.mid, or .sng)? Pick their folder and they join your setlist."
                    : "Your songs folder has no charts Riffover can play yet. Rescan it or add another folder in Settings.",
                Badge: "THIS PC"),
                () =>
                {
                    if (folders == 0)
                    {
                        OpenSongsFolderDialog();
                        return;
                    }

                    EnterSettings();
                    _settingsSection = "songs";
                    _menuSel[Phase.Settings] = "songs";
                }),
        };
    }

    private List<MenuEntry> MainMenu(MediaSnapshot snap)
    {
        var list = new List<MenuEntry>();
        if (PinnedMissing)
        {
            // First entry, so it's selected: one press of Enter (or green, or a click) un-pins.
            list.Add(new MenuEntry("auto", new MenuItem("USE ANY APP", "",
                $"{PinnedName} isn't open. Choose this to follow whatever's playing instead (Settings → SONGS & MUSIC → MUSIC APP: AUTO)."), UseAnyApp));
        }

        // PLAY (with PLAY ONLINE inside it), EXPLORE, STUDIO: songs Riffover knows, charts other people made, and songs it doesn't know yet.
        // The main menu never shows what the music app is playing: that's STUDIO's business, entered on purpose.
        var count = _library.Count;
        // In a room, PLAY goes back to the room too, so nobody starts a song on their own by accident.
        list.Add(new MenuEntry("setlist", new MenuItem("PLAY",
            Badge: InRoom ? RoomOnLan ? "IN A ROOM" : $"ROOM {RoomClient.Pretty(_room!.Code)}" : count == 0 ? "NO SONGS YET" : $"{count} SONG{(count == 1 ? "" : "S")}",
            Hint: InRoom
                ? "You're in a room, so this goes back to it: songs are played with the room. LEAVE ROOM there to play on your own."
                : count == 0
                ? "No songs yet. Grab free songs from EXPLORE, or chart one in STUDIO."
                : RoomsOffered
                ? "Your band, then your setlist. Up to four players on this PC, each on their own controller; PLAY ONLINE in there brings friends on other PCs."
                : "Your band, then your setlist. Up to four players on this PC: each joins with Green, Start or Enter on their own controller."),
            () => EnterRoomScreen(online: false)));

        if (NewPlayer && !InRoom)
        {
            // Until something's been played: first in line when there's nothing to play yet, right under PLAY when there is.
            list.Insert(count == 0 ? list.Count - 1 : list.Count, TutorialEntry());
        }

        if (_account.SignedIn)
        {
            list.Add(FriendsMenuEntry());
        }

        list.Add(new MenuEntry("explore", new MenuItem("EXPLORE", "",
            HasMusicApp
                ? "Browse songs and charts from your sources: Riffover's own (free, openly licensed songs and reviewed community charts) and any you add in Settings. Songs with music play right here; charts play along with your music app."
                : $"Browse songs and charts from your sources: Riffover's own (free, openly licensed songs and reviewed community charts) and any you add in Settings. Songs with music play right here; playing charts along with your music app is coming to {Capabilities.OsName}."),
            EnterExplore));
        list.Add(new MenuEntry("studio", new MenuItem("STUDIO", "",
            HasMusicApp
                ? "Chart songs Riffover doesn't know yet: play one in your music app and Riffover listens once and charts it."
                : $"Make your own charts: RECORD over a song with its own audio, EDIT it, keep versions and publish them. Charting songs from your music app is coming to {Capabilities.OsName}."),
            EnterStudioMenu));

        if (UpdateEntry() is { } update)
        {
            // The main menu keeps its rows to labels: the build number or progress rides in the badge.
            list.Add(update with { Item = update.Item with { Value = "", Badge = update.Item.Value } });
        }

        if (!_account.SignedIn)
        {
            // Signed out: one press away from the leaderboards. Signed in, the name sits in the top right instead.
            list.Add(new MenuEntry("signin", new MenuItem("SIGN IN", Badge: _signInTask != null ? "SIGNING IN…" : "LEADERBOARDS",
                Hint: "Link this game to your riffover.com account: your scores go on the leaderboards and you can rate charts. Opens riffover.com/link with a code to confirm; no password is typed here. Playing never needs it."),
                SignInFromMenu));
        }

        list.Add(new MenuEntry("settings", new MenuItem("SETTINGS", "", "Calibration, controllers, fullscreen, graphics, sound, your songs and more."), EnterSettings));
        list.Add(new MenuEntry("quit", new MenuItem("QUIT", "", "See you at the next show."), () => GetTree().Quit()));
        return list;
    }

    private void EnterStudioMenu()
    {
        _phase = Phase.Studio;
        _studioLearn = false;
        _studioMade = null;
        _chartsList = false;
        _versionsKey = null;
        _versionOpen = null;
        _publishOpen = false;
        _menuSel.Remove(Phase.Studio);
    }

    /// <summary>
    /// STUDIO: making charts for songs Riffover doesn't know. CREATE: AUTO CHART what's playing in the music app, or GET
    /// CHART when a source already has one. Only here does Riffover show and act on what the music app is playing.
    /// </summary>
    private List<MenuEntry> StudioMenu(MediaSnapshot snap)
    {
        if (_rec is { Reviewing: true })
        {
            return TakeMenu();
        }

        if (_versionsKey is { } versionsOf)
        {
            return _versionOpen is { } number ? VersionMenu(versionsOf, number) : VersionsMenu(versionsOf, snap);
        }

        if (_chartsList)
        {
            return ChartsListMenu();
        }

        if (_studioMade is { } made)
        {
            return MadeMenu(made.Key, made.Title, snap);
        }

        if (_studioLearn)
        {
            return LearnMenu(snap);
        }

        // CREATE opens its page: what's playing, and AUTO CHART when you're ready. Nothing is listened to from here.
        var list = new List<MenuEntry>
        {
            HasMusicApp
                ? new("new", new MenuItem("CREATE", Hint: LearnOverview), OpenLearnPage)
                : SoonEntry("new", "CREATE", $"CREATE charts what your music app plays. {Capabilities.MusicAppSoon}"),
            new("charts", new MenuItem("YOUR CHARTS", Hint: "Every song you've charted, with every version of its chart: pick the one PLAY uses, delete the ones you don't need, and see the space they take."),
                OpenChartsList),
        };

        if (!HasMusicApp)
        {
            // CREATE records over what the music app plays; here RECORD starts from a song with its own audio.
            list.Add(new MenuEntry("record", new MenuItem("RECORD A CHART",
                Hint: "Riff over a song with its own audio (a free song from EXPLORE, say) and Riffover writes down everything you play: your own chart. Pick the song in YOUR CHARTS, then RECORD OVER IT."),
                () =>
                {
                    OpenChartsList();
                    Toast("Pick a song to record over", "Then choose RECORD OVER IT on its page.");
                }));
        }

        list.Add(new MenuEntry("edit", new MenuItem("EDIT A CHART",
            Hint: "Fix any chart you've made on the highway: step through the song, toggle gems with your frets, play it from any spot and TEST FROM HERE. Pick the song in YOUR CHARTS, then EDIT."),
            () =>
            {
                OpenChartsList();
                Toast("Pick a song to edit", "Then choose EDIT on its page.");
            }));
        list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
        return list;
    }

    /// <summary>What CREATE does, for STUDIO's side card while its row is selected.</summary>
    public const string LearnOverview =
        "Play any song in your music app, then open CREATE: it shows what's playing, and nothing happens until you choose. AUTO CHART rewinds the song, listens once and charts it for guitar and drums; run it again whenever you like for another version. RECORD writes down what you play over it: your own chart.";

    /// <summary>STUDIO's LEARN page is open: the song the music app is playing, START, and GET CHART when a source has one.</summary>
    private bool _studioLearn;

    private void OpenLearnPage()
    {
        _studioLearn = true;
        _menuSel.Remove(Phase.Studio);
    }

    /// <summary>The chart just made in STUDIO (its song key and title): its "what next" page is open.</summary>
    private (string Key, string Title)? _studioMade;

    /// <summary>What next for a chart just made: play it, chart it again, record over it, edit it, manage its versions, publish it.</summary>
    private List<MenuEntry> MadeMenu(string key, string title, MediaSnapshot snap)
    {
        var list = new List<MenuEntry>();
        if (_library.FirstOrDefault(s => s.TrackKey == key) is { } own && !HasMusicApp)
        {
            list.Add(CanPlayHere(own)
                ? new MenuEntry("play", new MenuItem("PLAY IT", Hint: $"Pick your part and difficulty, and play “{Short(title)}” right here, from its own audio."),
                    () => EnterPartSelect(own, Phase.Studio))
                : SoonEntry("play", "PLAY IT", $"“{Short(title)}” plays along with your music app, which is coming to {Capabilities.OsName}."));
        }
        else if (_library.FirstOrDefault(s => s.TrackKey == key) is { } song)
        {
            list.Add(new MenuEntry("play", new MenuItem("PLAY IT", Hint: $"Pick your part and difficulty, and play “{Short(title)}” along with your music app."),
                () => EnterPartSelect(song, Phase.Studio)));
        }
        else
        {
            list.Add(new MenuEntry("play", new MenuItem("PLAY IT", Hint: "Adding it to your setlist…", Enabled: false)));
        }

        if (!HasMusicApp)
        {
            list.Add(OwnAudioAutoChartEntry(SongByKey(key)));
        }
        else if (snap.HasTrack && snap.TimelineOk && KeyOf(snap) == key)
        {
            list.Add(RelearnEntry(snap) with { Id = "again" });
        }
        else
        {
            list.Add(new MenuEntry("again", new MenuItem("AUTO CHART AGAIN", Hint: $"Play “{Short(title)}” in your music app to chart it again.", Enabled: false)));
        }

        list.Add(RecordEntry(snap, SongByKey(key), "over", "RECORD OVER IT"));
        list.Add(EditEntry(SongByKey(key), snap));
        var versions = SongByKey(key) is { } made && CanVersion(made) ? VersionsOf(made.Path).List.Count : 0;
        list.Add(new MenuEntry("versions", new MenuItem("VERSIONS", Badge: versions > 1 ? $"{versions} VERSIONS" : "",
            Hint: "Every version of this song's chart: pick the one PLAY uses, delete the ones you don't need, and see the space they take."), () => OpenVersions(key)));
        list.Add(PublishEntry(key));
        list.Add(new MenuEntry("done", new MenuItem("DONE"), () => Back()));
        return list;
    }

    /// <summary>LEARN's page. Learning starts only from START here, so it's always on purpose.</summary>
    private List<MenuEntry> LearnMenu(MediaSnapshot snap)
    {
        var list = new List<MenuEntry>();
        if (!HasMusicApp)
        {
            // Nothing on this page works without the music app; it's only reached by a stray path.
            list.Add(SoonEntry("autochart", "AUTO CHART"));
            list.Add(RecordEntry(snap, null));
            list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
            return list;
        }

        if (PinnedMissing)
        {
            list.Add(new MenuEntry("auto", new MenuItem("USE ANY APP",
                Hint: $"{PinnedName} isn't open. Choose this to follow whatever's playing instead (Settings → SONGS & MUSIC → MUSIC APP: AUTO)."), UseAnyApp));
        }

        if (!snap.HasTrack)
        {
            list.Add(new MenuEntry("autochart", new MenuItem("AUTO CHART", Hint: "Play any song in your music app and it shows up here, ready to chart.", Enabled: false)));
        }
        else if (!snap.TimelineOk)
        {
            list.Add(new MenuEntry("autochart", new MenuItem("AUTO CHART", Hint: $"{NoTimelineTitle(snap)}. {NoTimelineHint}", Enabled: false)));
        }
        else if (_learnedKeys.Contains(KeyOf(snap)))
        {
            list.Add(RelearnEntry(snap) with { Id = "autochart" });
        }
        else
        {
            list.Add(new MenuEntry("autochart", new MenuItem("AUTO CHART",
                Hint: $"Riffover rewinds “{Short(snap.Title)}” and listens once (only {AppLabel(snap)}'s audio), then charts it for guitar and drums."), () => LearnCurrent(snap)));
        }

        list.Add(RecordEntry(snap, null));

        // Charts on Explore for what's playing, when it isn't in the setlist yet (Main.Explore.cs). Never waits for the sources.
        if (snap.HasTrack && FindSong(snap) == null && MatchesFor(snap) is { Count: > 0 } matches)
        {
            list.Add(new MenuEntry("getchart", new MenuItem("GET CHART", Badge: $"{matches.Count} ON EXPLORE",
                Hint: matches.Count == 1
                    ? $"{matches[0].SourceName} has a chart for “{Short(snap.Title)}”{(matches[0].Result.Song.Charter is { } by ? $" by {by}" : "")}. Get it, then PLAY along with {AppLabel(snap)}."
                    : $"Your sources have {matches.Count} charts for “{Short(snap.Title)}”. Pick one, then PLAY along with {AppLabel(snap)}."),
                () => GetChartForPlaying(snap)));
        }

        list.Add(new MenuEntry("back", new MenuItem("BACK"), () => Back()));
        return list;
    }

    private static readonly (string Label, float Db)[] CrowdLevels =
    {
        ("OFF", -80f), ("25%", -16f), ("50%", -10f), ("75%", -6f), ("100%", -2f),
    };

    private int CrowdLevel()
    {
        var best = 0;
        for (var i = 1; i < CrowdLevels.Length; i++)
        {
            if (Math.Abs(CrowdLevels[i].Db - _settings.CrowdVolumeDb) < Math.Abs(CrowdLevels[best].Db - _settings.CrowdVolumeDb))
            {
                best = i;
            }
        }

        return best;
    }

    private List<MenuEntry> SettingsMenu()
    {
        var s = _settings;
        void Save() => s.Save();
        return new List<MenuEntry>
        {
            new("timing", new MenuItem("TIMING WINDOW", s.Leniency.ToString().ToUpperInvariant(),
                    s.Leniency switch
                    {
                        Leniency.Relaxed => "30 ms wider than Standard on every difficulty (±100 ms on Expert). Forgiving: great for learning a song or laggy setups.",
                        Leniency.Strict => "10 ms tighter than Standard (±60 ms on Expert). For when you want every note to count.",
                        _ => "±70 ms on Expert, up to ±100 ms on Easy (drums 5 ms more), like the classic guitar games.",
                    }, Adjustable: true),
                Adjust: d =>
                {
                    s.Leniency = (Leniency)Wrap((int)s.Leniency + d, 3);
                    P1.Judge.SetLeniency(s.Leniency);
                    Save();
                }),
            new("calibrate", new MenuItem("CALIBRATE", "", "Lines the notes up with your speakers, your TV or monitor and your controller. Two short steps, about a minute. It explains each one first, and nothing starts until you're ready."),
                EnterCalibration),
            new("offset", new MenuItem("AUDIO OFFSET", $"{s.AudioOffsetMs:+0;-0;0} MS",
                    "When hits count. Your hits judged late? Raise it. Early? Lower it. Bluetooth headphones usually need 150 to 250 ms. After a song, results offer an automatic fix.", Adjustable: true),
                Adjust: d =>
                {
                    s.AudioOffsetMs += d * 5;
                    s.Calibrated = true;
                    Save();
                }),
            new("video", new MenuItem("VIDEO OFFSET", $"{s.VideoOffsetMs:+0;-0;0} MS",
                    "Where the gems are drawn. Gems reach the line after the beat you hear? Raise it. Before? Lower it. TVs often need 30 to 100 ms. Judging isn't changed.", Adjustable: true),
                Adjust: d =>
                {
                    s.VideoOffsetMs += d * 5;
                    s.Calibrated = true;
                    Save();
                }),
            new("resetoffsets", new MenuItem("RESET OFFSETS", "",
                    s.AudioOffsetMs == 0 && s.VideoOffsetMs == 0
                        ? "Both offsets are at 0 MS, where a new install starts."
                        : "Puts the audio and video offsets back to 0 MS, where a new install starts. CALIBRATE again any time.",
                    Enabled: s.AudioOffsetMs != 0 || s.VideoOffsetMs != 0),
                () => AskFirst(new ConfirmQuestion("RESET BOTH OFFSETS?",
                        $"Audio {s.AudioOffsetMs:+0;-0;0} MS and video {s.VideoOffsetMs:+0;-0;0} MS go back to 0 MS.",
                        "RESET", "CALIBRATE sets them again for your setup.", "Timing & sync"),
                    () =>
                    {
                        s.AudioOffsetMs = 0;
                        s.VideoOffsetMs = 0;
                        s.Calibrated = false;
                        Save();
                        Toast("Offsets reset", "Audio and video are both at 0 MS.");
                    })),
            !HasMusicApp
                ? SoonEntry("player", "MUSIC APP", $"Following your music app is coming to {Capabilities.OsName}. Songs with their own audio play right here.")
                : new("player", new MenuItem("MUSIC APP", PlayerLabel(),
                    "AUTO follows whatever Windows' media controls show. Pick an app to follow only that one (apps appear here once they've played something).", Adjustable: true),
                () => CyclePlayer(1), CyclePlayer),
            !HasMusicApp
                ? SoonEntry("latency", "START DELAY", $"How long your music app takes to start after the count-in. Following your music app is coming to {Capabilities.OsName}.")
                : new("latency", new MenuItem(LatencyApp().Length > 0 ? $"START DELAY · {LatencyAppName().ToUpperInvariant()}" : "START DELAY",
                    $"{s.PlayLatencyFor(LatencyApp()):0} MS",
                    "How long your music app takes to start playing after the count-in. Raise it if the song comes in late after \"4\". Each app keeps its own value.", Adjustable: true),
                Adjust: d =>
                {
                    var app = LatencyApp();
                    s.SetPlayLatency(app, Math.Clamp(s.PlayLatencyFor(app) + d * 10, 0, 1000));
                    Save();
                }),
            !HasMusicApp
                ? SoonEntry("songaudio", "SONG AUDIO",
                    $"Songs that come with their audio always play it right here, and your part drops out when you miss. Playing along with your music app instead is coming to {Capabilities.OsName}.",
                    "SONG'S OWN")
                : new("songaudio", new MenuItem("SONG AUDIO", s.PreferSongAudio ? "SONG'S OWN" : "MUSIC APP",
                    s.PreferSongAudio
                        ? "Imported songs that come with their audio play it right here, and your part drops out when you miss. Your music app is used for everything else."
                        : "Always play along with your music app, even for imported songs that come with their own audio.", Adjustable: true),
                () => ToggleSongAudio(), _ => ToggleSongAudio()),
            new("keyboard", new MenuItem("KEYBOARD PLAY", s.KeyboardTapMode ? "TAP FRETS" : "FRETS + STRUM",
                    s.KeyboardTapMode ? "Keyboard: press A S D F G as notes arrive. Guitars always strum." : "Keyboard: hold A S D F G and strum with Enter, Space or the arrow keys, like a guitar.", Adjustable: true),
                () => ToggleTap(), _ => ToggleTap()),
            new("localplayers", new MenuItem("LOCAL PLAYERS", s.LocalPlayers ? "ON" : "OFF",
                    s.LocalPlayers
                        ? "Up to four players on this PC. On part select another guitar joins with Green or Start, or the keyboard with Enter when it's free. Each plays their own part."
                        : "Every guitar and the keyboard play as one player. Nobody is asked to join.", Adjustable: true),
                () => ToggleLocalPlayers(), _ => ToggleLocalPlayers()),
            GraphicsEntry(),
            new("crowd", new MenuItem("CROWD", CrowdLevels[CrowdLevel()].Label, "How loud the audience is. During songs it always sits well under the music.", Adjustable: true),
                Adjust: d =>
                {
                    var i = Math.Clamp(CrowdLevel() + d, 0, CrowdLevels.Length - 1);
                    s.CrowdVolumeDb = CrowdLevels[i].Db;
                    _crowd.VolumeDb = s.CrowdVolumeDb;
                    Save();
                    _crowd.Cheer();
                }),
            new("nofail", new MenuItem("NO FAIL", NoFail ? "ON" : "OFF",
                    NoFail ? "Play every song to the end, however the crowd meter goes." : "If the crowd meter empties, the song ends: miss too much and you fail.", Adjustable: true),
                () => ToggleNoFail(), _ => ToggleNoFail()),
            new("autosurge", new MenuItem("AUTO SURGE", s.AutoSurge ? "ON" : "OFF",
                    "Turns Surge on for you when it's ready, at a busy part of the song. For when tilting or Select is hard.", Adjustable: true),
                () => ToggleAutoSurge(), _ => ToggleAutoSurge()),
            new("misses", new MenuItem("MISS SOUNDS", s.MissSounds ? "ON" : "OFF", "A soft clunk when you miss or overstrum.", Adjustable: true),
                () => ToggleMiss(), _ => ToggleMiss()),
            new("bind", new MenuItem("BIND GUITAR", _controls.LastInputWasGuitar ? "CONNECTED" : "", "Teach Riffover your guitar's frets and strum bar, one press at a time. Xbox-style guitars work without this."), () => BeginBinding(drums: false)),
            new("drumkits", new MenuItem("DRUM KITS", DrumKitsValue(), DrumKitsHint(), Badge: Platform.Untested.Badge), () => RescanDrumKits()),
            new("binddrums", new MenuItem("BIND DRUMS", "",
                "Hit each pad when asked. A USB-MIDI kit whose pads play the wrong lanes, or a drum controller that isn't laid out like a Rock Band kit.", Badge: Platform.Untested.Badge), () => BeginBinding(drums: true)),
            new("back", new MenuItem("BACK"), () => Back()),
        };

        // Start delay applies to the pinned app, else the one currently showing.
        string LatencyApp() => PlayerApps.Key(s.PinnedPlayerAppId ?? _bridge.Current.AppId);
        string LatencyAppName() => PlayerApps.DisplayName(s.PinnedPlayerAppId ?? _bridge.Current.AppId);

        void ToggleSongAudio()
        {
            s.PreferSongAudio = !s.PreferSongAudio;
            Save();
        }

        void ToggleTap()
        {
            s.KeyboardTapMode = !s.KeyboardTapMode;
            Save();
        }

        void ToggleLocalPlayers()
        {
            s.LocalPlayers = !s.LocalPlayers;
            _lobby.JoiningAllowed = s.LocalPlayers;
            if (!s.LocalPlayers)
            {
                ResetGuests();
            }

            Save();
        }

        void ToggleNoFail()
        {
            s.NoFail = !NoFail;
            Save();
        }

        void ToggleAutoSurge()
        {
            s.AutoSurge = !s.AutoSurge;
            Save();
        }

        void ToggleMiss()
        {
            s.MissSounds = !s.MissSounds;
            Save();
            if (s.MissSounds)
            {
                _crowd.Miss();
            }
        }
    }

    /// <summary>The settings menu with EXPLORE SOURCES right after MUSIC APP, near the top where it's seen without scrolling.</summary>
    private List<MenuEntry> WithSourcesEntry(List<MenuEntry> entries)
    {
        var at = entries.FindIndex(e => e.Id == "player");
        entries.Insert(at >= 0 ? at + 1 : Math.Max(0, entries.Count - 1), SourcesEntry());
        // SHARE MY SONGS after the songs folders it shares (else after EXPLORE SOURCES).
        var after = entries.FindIndex(e => e.Id == "songs") is >= 0 and var songs ? songs : entries.FindIndex(e => e.Id == "sources");
        entries.InsertRange(after + 1, ShareEntries());
        return entries;
    }

    private List<MenuEntry> PauseMenu() => WithLook(PlainPauseMenu());

    private List<MenuEntry> PlainPauseMenu()
    {
        if (_edit != null)
        {
            return EditMenu();
        }

        if (_rec != null)
        {
            return RecordPauseMenu();
        }

        if (_practice != null)
        {
            return _tutorial != null ? TutorialPauseMenu() : PracticePauseMenu(); // Main.Tutorial.cs, Main.Practice.cs
        }

        if (Rewatching)
        {
            return WatchPauseMenu(); // Main.Replays.cs
        }

        if (InRoom)
        {
            // A room's song is the room's: RESUME and LEAVE THE SONG only (no practice, no restart, no switching mid-song).
            return RoomPauseMenu();
        }

        if (_onTour)
        {
            return TourPauseMenu(); // Main.Tour.cs
        }

        var list = SongPauseMenu();
        if (DifficultyEntry() is { } difficulty)
        {
            list.Insert(1, difficulty); // under RESUME: switch and keep playing from here
        }

        if (PlayersEntry() is { } players)
        {
            list.Insert(Math.Max(0, list.FindIndex(e => e.Id == "restart")), players); // Main.DropIn.cs
        }

        if (PracticeEntry() is { } practice)
        {
            list.Insert(Math.Max(0, list.FindIndex(e => e.Id == "restart")), practice);
        }

        return list;
    }

    private List<MenuEntry> SongPauseMenu() => InRoom ? RoomPauseMenu() : new()
    {
        new("resume", new MenuItem("RESUME", "", "Count back in from here."), BeginResume),
        new("restart", new MenuItem("RESTART", "", "From the top."), () => { LogJudge(); FinishReplay("quit", SongTimeAt(Now)); RestartSong(); }),
        new("part", new MenuItem("CHANGE PART", "", "Leave the stage (no score) and pick another instrument or difficulty for this song."), () => LeaveStage(toPart: true)),
        new("songs", new MenuItem("BACK TO SONGS", "", "Leave the stage (no score). The setlist opens on this song."), () => LeaveStage(toPart: false)),
        new("quit", new MenuItem("QUIT TO MENU", "", "Leave the stage (no score)."), () => { LogJudge(); FinishReplay("quit", SongTimeAt(Now)); EnterMenu("Left the stage", ""); }),
    };

    /// <summary>From the pause menu: off the stage and back to this song, on the setlist or its part picker.</summary>
    private void LeaveStage(bool toPart)
    {
        var key = _songKey;
        LogJudge();
        FinishReplay("quit", SongTimeAt(Now));
        EnterMenu("", ""); // ends practice too
        RefreshLibrary();
        EnterSetlist();
        SelectInSetlist(key);
        if (toPart && _library.FirstOrDefault(s => s.TrackKey == key) is { } song)
        {
            EnterPartSelect(song, Phase.Setlist);
        }
    }

    /// <summary>Puts the setlist's selection on a song (clearing a search that hides it).</summary>
    private void SelectInSetlist(string key)
    {
        var i = _filtered.FindIndex(s => s.TrackKey == key);
        if (i < 0 && _query.Length > 0)
        {
            SetQuery("");
            i = _filtered.FindIndex(s => s.TrackKey == key);
        }

        if (i >= 0)
        {
            _setIndex = i;
            KeepSelectionVisible();
        }
    }

    /// <summary>Paused in a take: keep going, stop it (and keep it), or throw it away and start over.</summary>
    private List<MenuEntry> RecordPauseMenu() => new()
    {
        new("resume", new MenuItem("RESUME", "", "Count back in from here and keep recording."), BeginResume),
        new("stop", new MenuItem("STOP TAKE", $"{_rec!.Live?.Count ?? 0} NOTES", "End the take here and keep it: save it, or try again."), () => FinishTake()),
        new("restart", new MenuItem("START OVER", "", "Throw this take away and record from the top."), RestartTake),
    };

    /// <summary>START OVER while paused in a take: asks first when the take has notes in it.</summary>
    private void RestartTake()
    {
        void Restart()
        {
            FinishTake(keep: false);
            BeginTake();
        }

        var notes = _rec?.Live?.Count ?? 0;
        if (notes == 0)
        {
            Restart();
            return;
        }

        AskFirst(new ConfirmQuestion("THROW THIS TAKE AWAY?",
                $"The {notes} note{(notes == 1 ? "" : "s")} you played in it go, and you record again from the top. Takes you've finished stay.",
                "START OVER", "STOP TAKE keeps it instead.", "Record"),
            Restart);
    }

    private List<MenuEntry> ResultsMenu()
    {
        if (InRoom)
        {
            return RoomResultsMenu(); // Main.Room.cs
        }

        var list = new List<MenuEntry>();
        if (_timingFixMs != 0)
        {
            list.Add(new MenuEntry("fix", new MenuItem("FIX MY TIMING", $"{_timingFixMs:+0;-0} MS", ""), () =>
            {
                _settings.AudioOffsetMs += _timingFixMs;
                _settings.Calibrated = true;
                _settings.Save();
                Toast($"Audio offset now {_settings.AudioOffsetMs:+0;-0;0} ms", "Notes are shifted to match how you play.");
                _timingFixMs = 0;
                _menuSel[Phase.Results] = "again";
            }));
        }

        if (TimingEntry() is { } timing)
        {
            list.Add(timing); // Main.Timing.cs
        }

        if (WatchLastEntry() is { } watch)
        {
            list.Add(watch); // Main.Replays.cs
        }

        if (TourResultsEntry() is { } tour)
        {
            // Main.Tour.cs: the gig's been played, so on with the tour (it waits, whatever is chosen).
            list.Insert(0, tour);
            list.AddRange(RatingEntries());
            list.Add(new MenuEntry("menu", new MenuItem("MAIN MENU"), () => EnterMenu("", "")));
            return list;
        }

        if (PracticeWeakestEntry() is { } practice)
        {
            list.Add(practice); // Main.Practice.cs
        }

        list.Add(new MenuEntry("again", new MenuItem("PLAY AGAIN", Multi ? $"{Counted[OnStage.Count - 1]} players".ToUpperInvariant() : $"{MyPart.Instrument} {Chart.DisplayName(MyPart.Difficulty)}".ToUpperInvariant()), RestartSong));
        if (_library.FirstOrDefault(s => s.TrackKey == _songKey) is { } played)
        {
            list.Add(new MenuEntry("part", new MenuItem("CHANGE PART", "", "Same song, another instrument or difficulty."),
                () => EnterPartSelect(played, Phase.Results)));
        }

        list.AddRange(RatingEntries());
        var snap = _bridge.Current;
        if (snap.HasTrack && snap.TimelineOk && KeyOf(snap) == _songKey && AutoCharted(SongByKey(_songKey)))
        {
            list.Add(RelearnEntry(snap)); // only for charts the charter made: never for hand-made, recorded or edited ones
        }

        list.Add(new MenuEntry("setlist", new MenuItem("SETLIST"), () =>
        {
            var key = _songKey;
            EnterSetlist();
            SelectInSetlist(key); // open on the song just played, not the top of the list
        }));
        list.Add(new MenuEntry("menu", new MenuItem("MAIN MENU"), () => EnterMenu("", "")));
        return list;
    }

    private int SelectedIndex(List<MenuEntry> entries)
    {
        if (entries.Count == 0)
        {
            return -1;
        }

        if (_menuSel.TryGetValue(_phase, out var id))
        {
            var i = entries.FindIndex(e => e.Id == id);
            if (i >= 0)
            {
                return i;
            }
        }

        var first = Math.Max(0, entries.FindIndex(e => Selectable(e.Item))); // the top row, even one that only says why it can't be used now
        if (_phase == Phase.Menu && _library.Count == 0)
        {
            // Nothing to play yet: start where songs come from.
            first = Math.Max(first, entries.FindIndex(e => e.Id == "explore"));
        }

        if (_phase == Phase.Results)
        {
            first = Math.Max(0, entries.FindIndex(e => e.Id is "again" or "tour") is >= 0 and var again ? again : entries.FindIndex(e => e.Id == "room")); // a room's guest: back to it
        }

        _menuSel[_phase] = entries[first].Id;
        return first;
    }

    // --- Input ---------------------------------------------------------------

    private bool HandleMenuKey(InputEventKey key)
    {
        if (HandleSourceTyping(key))
        {
            return true;
        }

        var echo = key.Echo;
        switch (key.PhysicalKeycode)
        {
            case Key.Up:
                Nav(-1);
                return true;
            case Key.Down:
                Nav(1);
                return true;
            case Key.Pageup:
                Nav(-SetlistVisible);
                return true;
            case Key.Pagedown:
                Nav(SetlistVisible);
                return true;
            case Key.Home when _phase == Phase.Setlist:
                Nav(-100000);
                return true;
            case Key.End when _phase == Phase.Setlist:
                Nav(100000);
                return true;
            case Key.Left:
                Adjust(-1);
                return true;
            case Key.Right:
                Adjust(1);
                return true;
            case Key.Enter or Key.KpEnter when !echo:
                Confirm();
                return true;
            case Key.Space when !echo && _phase != Phase.Setlist:
                Confirm();
                return true;
            case Key.Escape when !echo:
                Back();
                return true;
            case Key.F3 when !echo && ModsOpen:
                _crowd.MenuBack();
                CloseMods();
                return true;
            case Key.F3 when !echo && _phase == Phase.Part:
                OpenMods();
                return true;
            case Key.F3 when !echo && SongsShown:
                OpenListsPanel();
                return true;
            case Key.F3 when !echo && _listsOpen:
                CloseListsPanel();
                return true;
            case Key.Backspace when _listsOpen && _listName.Length > 0:
                _listName = _listName[..^1];
                return true;
            case Key.Backspace when _phase == Phase.Setlist && !_listsOpen && _query.Length > 0:
                SetQuery(_query[..^1]);
                return true;
            case Key.Backspace when _phase == Phase.Explore && _exploreQuery.Length > 0:
                ExploreSetQuery(_exploreQuery[..^1]);
                return true;
            case Key.Backspace when !echo:
                Back();
                return true;
            case Key.Delete when !echo && SongsShown:
                Forget();
                return true;
            case Key.Delete when !echo && _phase == Phase.Studio && StudioDeleteSelected():
                return true;
            case Key.F5 when !echo && SongsShown:
                RelearnSelected();
                return true;
            case Key.F6 when !echo && SongsShown:
                ExportSelected();
                return true;
            case Key.Tab when !echo && SongsShown:
                CycleSort();
                return true;
            case Key.Tab when !echo && _phase == Phase.Explore:
                CycleExploreFilter();
                return true;
            case Key.Delete when !echo && _phase == Phase.Explore:
                ExploreAction(ExploreActionDelete);
                return true;
            case Key.F5 when !echo && _phase == Phase.Explore:
                ExploreAction(ExploreActionChart);
                return true;
            case Key.F4 when !echo && _phase == Phase.Explore:
                OpenSourcesFromExplore();
                return true;
        }

        // Typing searches the setlist and EXPLORE.
        if (_phase is Phase.Setlist or Phase.Explore && !SetlistEmpty && key.Unicode >= 32 && !key.CtrlPressed && !key.AltPressed)
        {
            var c = char.ConvertFromUtf32((int)key.Unicode);
            if (_listsOpen)
            {
                if (c != " " || _listName.Length > 0)
                {
                    TypeListName(c); // typing in the LISTS panel names a list
                }
            }
            else if (_phase == Phase.Setlist)
            {
                SetQuery(_query + c);
            }
            else
            {
                ExploreSetQuery(_exploreQuery + c);
            }

            return true;
        }

        if (!echo && _phase == Phase.Menu && key.PhysicalKeycode == Key.F1)
        {
            _crowd.MenuConfirm();
            EnterReport(fromMenu: true);
            return true;
        }

        if (!echo && _phase == Phase.Menu && key.PhysicalKeycode == Key.F2)
        {
            OpenPatchNotes(null, fromMenu: true);
            return true;
        }

        if (!echo && _phase == Phase.Menu && key.PhysicalKeycode == Key.B)
        {
            BeginBinding(drums: false);
            return true;
        }

        return false;
    }

    /// <summary>Guitar in menus: strum up/down moves, green picks, red backs out, yellow/blue adjust.</summary>
    private void DrainMenuInputs()
    {
        while (_controls.TryDequeue(out var raw))
        {
            if (MenuInputOf(raw) is not { } input) // a drum kit's pads stand for a guitar's frets and strum here
            {
                continue;
            }

            if (Asking != null)
            {
                AskPad(input); // a confirmation dialog is open: the menu underneath gets nothing
                continue;
            }

            if (input is { FromGuitar: true, Kind: PlayInputKind.FretDown, Lane: 4 } && _phase == Phase.Part && ModsAllowed && _lobby.SeatOf(input.Device) >= 0)
            {
                _menuDevice = input.Device;
                if (ModsOpen)
                {
                    CloseMods();
                }
                else
                {
                    OpenMods(); // anyone playing: they're for the whole band
                }

                continue;
            }

            if (!input.FromGuitar || (!ModsOpen && HandlePlayersPad(input)))
            {
                continue; // keys go through HandleMenuKey; guests on part select through Main.Players.cs
            }

            switch (input.Kind)
            {
                case PlayInputKind.Strum:
                    Nav(input.Lane < 0 ? -1 : 1);
                    break;
                case PlayInputKind.FretDown when input.Lane == 0:
                    Confirm();
                    break;
                case PlayInputKind.FretDown when input.Lane == 1:
                    Back();
                    break;
                case PlayInputKind.FretDown when input.Lane is 2 or 3:
                    Adjust(input.Lane == 2 ? -1 : 1);
                    break;
                case PlayInputKind.FretDown when input.Lane == 4 && SongsShown:
                    OpenListsPanel();
                    break;
                case PlayInputKind.FretDown when input.Lane == 4 && _listsOpen:
                    CloseListsPanel();
                    break;
                case PlayInputKind.FretDown when input.Lane == 4 && _phase == Phase.Explore:
                    CycleExploreFilter();
                    break;
            }
        }

        if (_controls.StrumRepeat(Now) is var held and not 0 && Asking == null)
        {
            StrumRepeatNav(held);
        }
    }

    private void OnUi(UiEvent e)
    {
        if (!IsMenuPhase)
        {
            if (e.Kind == UiKind.Back)
            {
                StopRun(); // the prompt bar's Stop, while calibrating or testing a controller
            }

            return;
        }

        if (Asking != null)
        {
            // The dialog's own buttons report through Hud.ConfirmPointer; the prompt bar's Enter and Esc press it too.
            if (e.Kind == UiKind.Play)
            {
                AskChoose();
            }
            else if (e.Kind == UiKind.Back)
            {
                CloseAsk(false);
            }

            return;
        }

        switch (e.Kind)
        {
            case UiKind.Hover when e.Index < _entries.Count && Selectable(_entries[e.Index].Item):
                if (_menuSel.GetValueOrDefault(_phase) != _entries[e.Index].Id)
                {
                    _menuSel[_phase] = _entries[e.Index].Id;
                    _crowd.MenuMove();
                }

                break;
            case UiKind.Activate when e.Index < _entries.Count:
                _menuSel[_phase] = _entries[e.Index].Id;
                var entry = _entries[e.Index];
                if (entry.Activate == null && entry.Adjust != null)
                {
                    entry.Adjust(1);
                    _crowd.MenuMove();
                }
                else
                {
                    Confirm();
                }

                break;
            case UiKind.Adjust when e.Index < _entries.Count:
                _menuSel[_phase] = _entries[e.Index].Id;
                Adjust(e.Dir);
                break;
            case UiKind.SongHover or UiKind.SongActivate when _listsOpen:
                break; // the LISTS panel is on top
            case UiKind.SetlistTab when SongsShown && e.Index + _setTabFirst < SetlistTabs().Count:
                SetSetlistTab(SetlistTabs()[e.Index + _setTabFirst].Id);
                break;
            case UiKind.SongHover when e.Index < _filtered.Count && e.Index != _setIndex:
                _setIndex = e.Index;
                _crowd.MenuMove();
                break;
            case UiKind.SongActivate when e.Index < _filtered.Count:
                if (e.Index == _setIndex)
                {
                    Confirm();
                }
                else
                {
                    _setIndex = e.Index;
                    _crowd.MenuMove();
                }

                break;
            case UiKind.Scroll when _phase == Phase.Explore:
                ExploreScroll(e.Dir);
                break;
            case UiKind.Scroll when _phase == Phase.Setlist && !_listsOpen:
                _setTop = Math.Clamp(_setTop + e.Dir, 0, Math.Max(0, _filtered.Count - SetlistVisible));
                _setIndex = Math.Clamp(_setIndex, _setTop, Math.Min(_filtered.Count - 1, _setTop + SetlistVisible - 1));
                break;
            case UiKind.Scroll when _phase != Phase.Part:
                Nav(e.Dir); // menus (Settings, STUDIO, results…): the wheel moves the selection, and long lists follow it
                break;
            case UiKind.Back:
                Back();
                break;
            case UiKind.Play:
                Confirm();
                break;
            case UiKind.Sort when !_listsOpen:
                CycleSort();
                break;
            case UiKind.Mods:
                OpenMods();
                break;
            case UiKind.PartHover or UiKind.PartActivate when _phase == Phase.Part && !ModsOpen:
                PartPointer(e);
                break;
            case UiKind.ExploreTab or UiKind.ExploreHover or UiKind.ExploreActivate or UiKind.ExploreAction when _phase == Phase.Explore:
                ExplorePointer(e);
                break;
        }
    }

    private void Nav(int delta)
    {
        if (_phase == Phase.Part && !ModsOpen)
        {
            PartNav(P1, delta);
            return;
        }

        if (_phase == Phase.Explore)
        {
            if (_exploreFocus >= 0)
            {
                ExploreFocusStep(delta);
            }
            else
            {
                ExploreNav(delta);
            }

            return;
        }

        if (SongsShown)
        {
            if (_filtered.Count == 0)
            {
                return;
            }

            var next = Math.Clamp(_setIndex + delta, 0, _filtered.Count - 1);
            if (next != _setIndex)
            {
                _setIndex = next;
                KeepSelectionVisible();
                _crowd.MenuMove();
            }

            return;
        }

        var entries = _entries;
        if (entries.Count == 0)
        {
            return;
        }

        var i = SelectedIndex(entries);
        var step = Math.Sign(delta);
        for (var n = 0; n < entries.Count; n++)
        {
            i = (i + step + entries.Count) % entries.Count;
            if (Selectable(entries[i].Item))
            {
                break;
            }
        }

        if (_menuSel.GetValueOrDefault(_phase) != entries[i].Id)
        {
            _menuSel[_phase] = entries[i].Id;
            _crowd.MenuMove();
        }
    }

    /// <summary>
    /// A row the cursor can land on: enabled ones, and disabled ones that explain themselves (AUTO CHART when the song
    /// playing can't be charted, IN USE…), so mouse, keyboard and controller players can all read why.
    /// </summary>
    private static bool Selectable(MenuItem item) => item.Enabled || item.Hint.Length > 0;

    private void Confirm()
    {
        switch (_phase)
        {
            case Phase.Setlist when SongsShown:
                PlaySelected();
                return;
            case Phase.Part when !ModsOpen:
                PartConfirm(P1);
                return;
            case Phase.Explore:
                ExploreConfirm();
                return;
            case Phase.Cue:
                if (PinnedMissing)
                {
                    _crowd.MenuConfirm();
                    UseAnyApp();
                    _cueApp = "";
                }

                return;
        }

        var i = SelectedIndex(_entries);
        if (i < 0)
        {
            return;
        }

        var entry = _entries[i];
        if (!entry.Item.Enabled)
        {
            _crowd.MenuBack(); // can't do that now; its hint says why
            return;
        }

        if (entry.Activate != null)
        {
            _crowd.MenuConfirm();
            entry.Activate();
        }
        else if (entry.Adjust != null)
        {
            entry.Adjust(1);
            _crowd.MenuMove();
        }
    }

    private void Adjust(int dir)
    {
        if (SetlistEmpty || _phase == Phase.Tour)
        {
            Nav(dir); // the cards sit side by side
            return;
        }

        if (SongsShown)
        {
            StepSetlistTab(dir);
            return;
        }

        if (_phase == Phase.Part && !ModsOpen)
        {
            PartSide(P1, dir); // ◀ ▶: the vocal line on a song with harmonies
            return;
        }

        if (_phase == Phase.Explore)
        {
            if (_exploreFocus >= 0)
            {
                ExploreFocusStep(dir);
            }
            else
            {
                ExploreStepTab(dir);
            }

            return;
        }

        // Every other menu: the selected row's value, if it has one. No list of screens here, so a row drawn with ◀ ▶ always answers them.
        var i = SelectedIndex(_entries);
        if (i >= 0 && _entries[i] is { Item.Enabled: true, Adjust: { } adjust })
        {
            adjust(dir);
            _crowd.MenuMove();
        }
    }

    private void Back()
    {
        switch (_phase)
        {
            case Phase.Calibrate:
                _crowd.MenuBack();
                CalibrationBack();
                break;
            case Phase.Setup:
                _crowd.MenuBack();
                SetupBack();
                break;
            case Phase.Tutorial:
                _crowd.MenuBack();
                TutorialBack();
                break;
            case Phase.Room:
                RoomBack();
                break;
            case Phase.Tour:
                TourBack();
                break;
            case Phase.Setlist when _listsOpen && _listName.Length > 0:
                _listName = "";
                break;
            case Phase.Setlist when _listsOpen:
                CloseListsPanel();
                break;
            case Phase.Setlist when _query.Length > 0:
                SetQuery("");
                break;
            case Phase.Explore when _exploreFocus >= 0:
                ExploreUnfocus();
                break;
            case Phase.Explore when _exploreQuery.Length > 0:
                ExploreSetQuery("");
                break;
            case Phase.Settings when _settingsPage == SettingsPage.Sources:
                SourcesBack();
                break;
            case Phase.Settings when _settingsPage == SettingsPage.Account:
                AccountBack();
                break;
            case Phase.Settings when _settingsPage == SettingsPage.Graphics:
                GraphicsBack();
                break;
            case Phase.Settings when _settingsPage == SettingsPage.Report:
                ReportBack();
                break;
            case Phase.Settings when _settingsPage == SettingsPage.PatchNotes:
                PatchNotesBack();
                break;
            case Phase.Settings when _settingsPage == SettingsPage.Friends:
                FriendsBack();
                break;
            case Phase.Settings when _settingsSection != null:
                CloseSettingsSection();
                break;
            case Phase.Studio when _rec is { Reviewing: true }:
                TakeBack();
                break;
            case Phase.Studio when VersionsBack():
                _crowd.MenuBack();
                break;
            case Phase.Studio when _studioMade != null:
                _crowd.MenuBack();
                _studioMade = null;
                _menuSel[Phase.Studio] = "autochart";
                break;
            case Phase.Studio when _studioLearn:
                _crowd.MenuBack();
                _studioLearn = false;
                _menuSel[Phase.Studio] = "new";
                break;
            case Phase.Studio:
                _crowd.MenuBack();
                _phase = Phase.Menu;
                _menuSel[Phase.Menu] = "studio";
                break;
            case Phase.Explore:
                _crowd.MenuBack();
                _exploreMatch = null;
                _phase = Phase.Menu;
                break;
            case Phase.Part when ModsOpen:
                _crowd.MenuBack();
                CloseMods();
                break;
            case Phase.Part:
                PartBack(P1);
                break;
            case Phase.Setlist when InRoom:
                _crowd.MenuBack();
                EnterRoomScreen(); // the host picking a song goes back to the room's page, not the main menu
                break;
            case Phase.Setlist or Phase.Settings or Phase.Explore:
                _crowd.MenuBack();
                _phase = Phase.Menu;
                break;
            case Phase.Cue when _rec != null:
                // Waiting to record: back to the TAKE page (or where RECORD started, with no takes yet).
                _crowd.MenuBack();
                _cueSong = null;
                _localWait = null;
                FinishTake(keep: false);
                if (_rec.Takes.Count == 0)
                {
                    LeaveRecording();
                }

                break;
            case Phase.Cue:
                _crowd.MenuBack();
                _cueSong = null;
                _phase = Phase.Setlist;
                break;
            case Phase.Paused when SettingLook != null:
                _crowd.MenuBack();
                CloseLook();
                break;
            case Phase.Paused when DroppingIn:
                _crowd.MenuBack();
                PlayersBack();
                break;
            case Phase.Paused when PickingDifficulty != null:
                _crowd.MenuBack();
                CloseDifficulty();
                break;
            case Phase.Paused when _edit != null:
                _crowd.MenuBack();
                ResumeEditor();
                break;
            case Phase.Paused:
                _crowd.MenuConfirm();
                if (InRoom)
                {
                    ResumeRoom(); // the host counts everyone in; a guest asks the host
                }
                else if (_practice != null)
                {
                    ResumePractice(); // a section, speed or loop just changed starts the section, like RESUME
                }
                else
                {
                    BeginResume();
                }

                break;
            case Phase.Results:
                _crowd.MenuBack();
                EnterMenu("", "");
                if (InRoom)
                {
                    EnterRoomScreen(); // between songs, a room's players wait on its page
                }

                break;
        }
    }

    // --- Main menu actions ---------------------------------------------------

    // LEARN / PLAY pressed while the track info was still settling (TrackSettleSec after a
    // change). Rather than drop the press (the player then has to press again) or act on a
    // half-updated title, hold it and run it once the info settles on the same song.
    private Action<MediaSnapshot>? _pendingStart;
    private string _pendingKey = "";

    private bool DeferUntilSettled(MediaSnapshot snap, Action<MediaSnapshot> start)
    {
        if (Settled)
        {
            return false;
        }

        _pendingStart = start;
        _pendingKey = KeyOf(snap);
        return true;
    }

    private void TickPendingStart(MediaSnapshot snap)
    {
        if (_pendingStart == null || !Settled)
        {
            return;
        }

        var start = _pendingStart;
        _pendingStart = null;
        if (_phase is Phase.Menu or Phase.Studio or Phase.Setlist && snap.HasTrack && KeyOf(snap) == _pendingKey)
        {
            start(snap);
        }
    }

    private void PlayCurrent(MediaSnapshot snap)
    {
        if (DeferUntilSettled(snap, PlayCurrent))
        {
            return;
        }

        var song = _library.FirstOrDefault(s => s.TrackKey == KeyOf(snap));
        if (song != null)
        {
            EnterPartSelect(song, Phase.Menu);
        }
        else
        {
            BeginIntro(snap);
        }
    }

    private void LearnCurrent(MediaSnapshot snap)
    {
        if (DeferUntilSettled(snap, LearnCurrent))
        {
            return;
        }

        BeginLearning(snap);
    }

    /// <summary>The pinned app has no media session (not open, or hasn't played anything yet).</summary>
    private bool PinnedMissing =>
        HasMusicApp // where the game can't follow a music app yet, a pinned one (from Settings) is just kept for later
        && _settings.PinnedPlayerAppId is { } pinned
        && !_bridge.SessionAppIds.Any(id => string.Equals(id, pinned, StringComparison.OrdinalIgnoreCase));

    private string PinnedName => PlayerApps.DisplayName(_settings.PinnedPlayerAppId);

    /// <summary>Back to AUTO: follow whatever Windows considers the current session.</summary>
    private void UseAnyApp()
    {
        var was = PinnedName;
        _settings.PinnedPlayerAppId = null;
        _bridge.PinnedAppId = null;
        _settings.Save();
        _menuSel.Remove(Phase.Menu);
        Toast("Following any app", $"No longer waiting for {was}. Settings → SONGS & MUSIC → MUSIC APP is back on AUTO.");
    }

    /// <summary>"AUTO (&lt;APP&gt;)" or the pinned app's name.</summary>
    private string PlayerLabel()
    {
        var pinned = _settings.PinnedPlayerAppId;
        if (pinned != null)
        {
            return PlayerApps.DisplayName(pinned).ToUpperInvariant();
        }

        var current = _bridge.Current.AppName;
        return current.Length > 0 ? $"AUTO ({current.ToUpperInvariant()})" : "AUTO";
    }

    /// <summary>Steps AUTO → each app with a media session → AUTO. A pinned app that closed stays listed.</summary>
    private void CyclePlayer(int dir)
    {
        var options = new List<string?> { null };
        options.AddRange(_bridge.SessionAppIds);
        if (_settings.PinnedPlayerAppId is { } pinned && !options.Contains(pinned))
        {
            options.Add(pinned);
        }

        var i = options.IndexOf(_settings.PinnedPlayerAppId);
        var next = options[((i + dir) % options.Count + options.Count) % options.Count];
        _settings.PinnedPlayerAppId = next;
        _bridge.PinnedAppId = next;
        _settings.Save();
    }

    private void RestartSong()
    {
        var snap = _bridge.Current;
        if (snap.HasTrack && KeyOf(snap) == _songKey)
        {
            BeginIntro(snap);
            return;
        }

        // The app moved on: cue the song again.
        var song = _library.FirstOrDefault(s => s.TrackKey == _songKey);
        if (song != null)
        {
            BeginCue(song);
        }
        else
        {
            EnterMenu($"Song changed in {AppLabel(_songSnap)}", "");
        }
    }

    // --- Settings ------------------------------------------------------------

    // --- Setlist -------------------------------------------------------------

    private void EnterSetlist()
    {
        DeactivateLocal();
        SettleRoomTour(now: true);
        (_tourOutcome, _roomTour) = (null, null);
        _phase = Phase.Setlist;
        _listsOpen = false;
        RefilterSetlist();

        // Start on the song that's playing now, if it's in the list.
        var snap = _bridge.Current;
        var key = KeyOf(snap);
        var i = _filtered.FindIndex(s => s.TrackKey == key);
        if (i >= 0)
        {
            _setIndex = i;
        }

        KeepSelectionVisible();
    }

    private void RefilterSetlist()
    {
        var selectedKey = _setIndex < _filtered.Count ? _filtered[_setIndex].TrackKey : null;
        IEnumerable<SongEntry> songs = _library;
        if (_query.Length > 0)
        {
            var words = _query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            songs = songs.Where(s => words.All(w =>
                s.Title.Contains(w, StringComparison.OrdinalIgnoreCase) || s.Artist.Contains(w, StringComparison.OrdinalIgnoreCase)));
        }

        if (_setTab.Length > 0 && _songlists.Find(_setTab) == null)
        {
            _setTab = ""; // the list was deleted (here, or on another PC)
        }

        if (_setTab.Length > 0)
        {
            var keys = new HashSet<string>(_songlists.Songs(_setTab).Select(x => x.Key), StringComparer.Ordinal);
            songs = songs.Where(s => keys.Contains(s.TrackKey));
        }

        songs = _sort switch
        {
            SortMode.Title => songs.OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase),
            SortMode.Artist => songs.OrderBy(s => s.Artist, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase),
            SortMode.Album => songs.OrderBy(s => AlbumOf(s).Length == 0).ThenBy(AlbumOf, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.Artist, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase),
            SortMode.Pack => songs.OrderBy(s => PackOf(s).Length == 0).ThenBy(PackOf, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.Artist, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase),
            _ => songs.OrderByDescending(s => s.LearnedAt),
        };
        _filtered = songs.ToList();

        var keep = selectedKey == null ? -1 : _filtered.FindIndex(s => s.TrackKey == selectedKey);
        _setIndex = keep >= 0 ? keep : Math.Clamp(_setIndex, 0, Math.Max(0, _filtered.Count - 1));
        KeepSelectionVisible();
    }

    /// <summary>
    /// Moves the setlist selection to the first song of the next (or this, then the previous) group of the sort: the next
    /// letter on A–Z, ARTIST and ALBUM, the next pack on PACK, a page on RECENT.
    /// </summary>
    private void JumpSetlistGroup(int dir)
    {
        if (_filtered.Count == 0)
        {
            return;
        }

        var at = Math.Clamp(_setIndex, 0, _filtered.Count - 1);
        int to;
        if (_sort == SortMode.Recent)
        {
            to = Math.Clamp(at + dir * SetlistVisible, 0, _filtered.Count - 1);
        }
        else if (dir > 0)
        {
            var group = SortGroup(_filtered[at]);
            to = at;
            while (to < _filtered.Count - 1 && SortGroup(_filtered[to]) == group)
            {
                to++;
            }
        }
        else
        {
            // Up: the start of this group, or of the one before when already at its start.
            to = at;
            if (to > 0 && SortGroup(_filtered[to - 1]) == SortGroup(_filtered[to]))
            {
                while (to > 0 && SortGroup(_filtered[to - 1]) == SortGroup(_filtered[at]))
                {
                    to--;
                }
            }
            else if (to > 0)
            {
                to--;
                var group = SortGroup(_filtered[to]);
                while (to > 0 && SortGroup(_filtered[to - 1]) == group)
                {
                    to--;
                }
            }
        }

        if (to != _setIndex)
        {
            _setIndex = to;
            KeepSelectionVisible();
            _crowd.MenuMove();
        }
    }

    private void KeepSelectionVisible()
    {
        if (_setIndex < _setTop)
        {
            _setTop = _setIndex;
        }
        else if (_setIndex >= _setTop + SetlistVisible)
        {
            _setTop = _setIndex - SetlistVisible + 1;
        }

        _setTop = Math.Clamp(_setTop, 0, Math.Max(0, _filtered.Count - SetlistVisible));
    }

    private void SetQuery(string q)
    {
        _query = q;
        _setIndex = 0;
        _setTop = 0;
        RefilterSetlist();
        _setIndex = 0;
        KeepSelectionVisible();
    }

    private void CycleSort(int dir = 1)
    {
        var modes = Enum.GetValues<SortMode>().Length;
        _sort = (SortMode)(((int)_sort + Math.Sign(dir) + modes) % modes);
        RefilterSetlist();
        _crowd.MenuMove();
    }

    private void Forget()
    {
        if (_setIndex >= _filtered.Count)
        {
            return;
        }

        var song = _filtered[_setIndex];
        var plan = DeletePlanFor(song, "FORGET");
        if (!plan.Allowed)
        {
            // In the player's own songs folder: never deleted from here, so it says what to do instead.
            if (!ForgetImported(song))
            {
                _crowd.MenuBack();
                Toast(plan.Title, plan.Body);
            }

            return;
        }

        AskFirst(plan.Question("Forget a song"), () => RemoveLocal(song));
    }

    /// <summary>
    /// Learn the selected song again: the new chart replaces the old one (scores stay). It has to
    /// play in the music app for that, so it's cued like playing it.
    /// </summary>
    private void RelearnSelected()
    {
        if (_setIndex >= _filtered.Count)
        {
            return;
        }

        var song = _filtered[_setIndex];
        if (!AutoCharted(song))
        {
            _crowd.MenuBack();
            var by = song.Provenance?.Author is { Length: > 0 } a ? $"Charted by {Short(a, 30)}" : "A hand-made chart";
            Toast(by, "Made by hand, so there's nothing to re-chart. STUDIO can still AUTO CHART it as a separate version.");
            return;
        }

        _crowd.MenuConfirm();
        if (CatalogSongFor(song.TrackKey) is { } downloaded)
        {
            GenerateLocalChart(downloaded);
            return;
        }

        if (!HasMusicApp)
        {
            Toast($"Auto charting “{Short(song.Title)}” needs your music app", Capabilities.MusicAppSoon);
            return;
        }

        var snap = _bridge.Current;
        if (snap.HasTrack && snap.TimelineOk && KeyOf(snap) == song.TrackKey && Settled)
        {
            BeginLearning(snap);
        }
        else
        {
            BeginCue(song, relearn: true);
        }
    }

    private MenuEntry RelearnEntry(MediaSnapshot snap)
    {
        if (CatalogSongFor(KeyOf(snap)) != null)
        {
            return new MenuEntry("relearn", new MenuItem("AUTO CHART", "",
                $"Chart “{Short(snap.Title)}” with Riffover's own charter, from its audio. It becomes a new version: the hand-made chart it came with is kept in VERSIONS, and you pick which one PLAY uses."),
                () => LearnCurrent(snap));
        }

        var have = _library.FirstOrDefault(s => s.TrackKey == KeyOf(snap));
        if (have != null && !AutoCharted(have))
        {
            var by = have.Provenance?.Author is { Length: > 0 } a ? $" by {Short(a, 30)}" : "";
            var how = HowMade(have.Provenance).How;
            var what = how == VersionHow.Take ? "your recorded take" : how == VersionHow.Edit ? "your edit" : $"a hand-made chart{by}";
            return new MenuEntry("relearn", new MenuItem("AUTO CHART", "",
                $"“{Short(snap.Title)}” already has {what}. AUTO CHART makes a separate, machine-made chart from its audio; {(have.Imported ? "the imported one stays as it is" : "yours is kept in VERSIONS")}."),
                () => LearnCurrent(snap));
        }

        var old = have?.OldChart == true;
        return new MenuEntry("relearn", new MenuItem("AUTO CHART AGAIN", old ? "NEWER CHARTER" : "",
            (old ? "This chart came from an older version of the charter. " : "")
            + $"Listen to “{Short(snap.Title)}” again for a new version of its chart. The one you have is kept in VERSIONS with its scores, so you can switch back."), () => LearnCurrent(snap));
    }

    private void PlaySelected()
    {
        if (_setIndex >= _filtered.Count)
        {
            return;
        }

        _crowd.MenuConfirm();
        EnterPartSelect(_filtered[_setIndex], Phase.Setlist);
    }

    // --- Cue: get the music app onto the picked song --------------------------

    /// <summary>
    /// The media controls can play, pause and skip, but can't choose a track. So ask the player
    /// to start the song in their music app, and begin the show as soon as any app reports it.
    /// </summary>
    private void BeginCue(SongEntry song, bool relearn = false)
    {
        if (!HasMusicApp)
        {
            ToastNeedsMusicApp(song); // nothing to wait for: the game can't see a music app here
            return;
        }

        _cueSong = song;
        _cueRelearn = relearn;
        _phase = Phase.Cue;
        var app = _settings.PinnedPlayerAppId ?? _bridge.Current.AppId;
        _cueApp = PlayerApps.DisplayName(app);
        GD.Print($"[flow] cue {song.TrackKey} in {(_cueApp.Length > 0 ? _cueApp : "any app")}");
    }

    private void TickCue(MediaSnapshot snap, double now)
    {
        if (_localWait != null)
        {
            return; // loading an imported song's own audio (TickLocalAudio starts it)
        }

        if (_cueSong != null && snap.HasTrack && snap.TimelineOk && KeyOf(snap) == _cueSong.TrackKey && Settled)
        {
            _cueSong = null;
            if (_cueRelearn)
            {
                _cueRelearn = false;
                BeginLearning(snap);
            }
            else
            {
                BeginIntro(snap);
            }
        }
    }

    private string CueStatus(MediaSnapshot snap)
    {
        if (_localWait != null)
        {
            return "Loading the song's own audio from your songs folder…";
        }

        if (!_bridge.IsAvailable)
        {
            return $"Can't see your music app: {_bridge.LastError}";
        }

        if (PinnedMissing)
        {
            return $"{PinnedName} isn't open. Open it and play the song, or press Enter to follow any app instead.";
        }

        if (!snap.HasTrack)
        {
            return _bridge.LastError ?? "Nothing is playing yet.";
        }

        if (KeyOf(snap) == _cueSong?.TrackKey)
        {
            return snap.TimelineOk ? "Got it. Starting…" : $"{NoTimelineTitle(snap)}. {NoTimelineHint}";
        }

        return $"{AppLabel(snap, capital: true)} is on “{Short(snap.Title)}” by {Short(snap.Artist, 30)}. Waiting for the right song.";
    }
}
