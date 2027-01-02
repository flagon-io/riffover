---
title: Architecture
description: "How the game is put together: the show runner, the media bridge, charts, timing, controllers, free songs and updates."
section: Developers
order: 2
---

# Architecture

## The show runner (`game/src/Main.cs`)

```mermaid
flowchart TD
    Menu["Main menu"]
    Studio["Studio"]
    Learning["Learning: rewind, then listen"]
    Analyzing["Analyzing: chart the audio"]
    Setlist["Setlist"]
    Part["Part: instrument, then difficulty"]
    Cue["Cue: wait for the app to play the song"]
    Intro["Intro: pause, count in, play"]
    Playing["Playing"]
    Paused["Paused"]
    Results["Results"]
    Other["Explore, Settings, Binding"]

    Menu -- PLAY --> Setlist
    Menu -- STUDIO --> Studio
    Studio -- "LEARN / RE-LEARN" --> Learning
    Studio -- BACK --> Menu
    Learning --> Analyzing
    Learning -- "cancelled" --> Studio
    Analyzing -- "charted" --> Menu
    Analyzing -- "failed" --> Studio
    Setlist -- "pick a song" --> Part
    Setlist -- "RE-LEARN" --> Cue
    Part -- "song already playing" --> Intro
    Part -- "anything else" --> Cue
    Cue -- "to play" --> Intro
    Cue -- "to re-learn" --> Learning
    Intro --> Playing
    Playing <--> Paused
    Playing --> Results
    Results -- "PLAY AGAIN" --> Intro
    Results -- "CHANGE PART" --> Part
    Menu -- "EXPLORE, SETTINGS" --> Other
    Studio -- "GET CHART, several charts" --> Other
```

Nothing happens to the music app unless the player picks something from a menu.

- **Three modes:** the main menu is PLAY (the setlist: songs Riffover knows, opened on the song playing now if it's there), EXPLORE (charts other people made) and STUDIO (charts for songs it doesn't know yet), in that order. Only STUDIO shows and acts on what the music app is playing: its CREATE page holds AUTO CHART (AUTO CHART AGAIN for a song already in the setlist), RECORD and, when a source has a chart for that exact recording, GET CHART, which installs a single match right away and opens EXPLORE to pick between several. An auto chart that's cancelled or fails goes back to CREATE with the reason; a finished one opens its "what next" page: PLAY IT, AUTO CHART AGAIN, RECORD OVER IT, EDIT IT, VERSIONS and PUBLISH (signed in, a take or an edit goes on Explore; see [creating content](creating-content.md#publish)). STUDIO's own menu lists CREATE, YOUR CHARTS and EDIT A CHART (which opens YOUR CHARTS to pick the song).
- **RECORD** (`Main.Record.cs`, `Charts/TakeRecorder.cs`, `Charts/ChartReducer.cs`): a take runs through the same cue and count-in as a song, but the judge gets no notes; `DrainPlayInputs` hands every input to `TakeRecorder` (a strum is a note on each held fret or an open note, a held fret is a sustain once it's 0.3 s long, a fret change within 0.3 s of a note with no strum after it is a hammer-on or pull-off, and taps or drum hits within 35 ms are one chord). The stage draws the take mirrored behind the strike line and the song's own chart, if it has one, as dimmed guide gems. When the song ends or STOP TAKE is chosen, STUDIO shows the TAKE page. SAVE AS A VERSION optionally lines notes up to the song's beat grid (`ChartReducer.LineUp`), makes Hard, Medium and Easy from Expert (`ChartReducer.Difficulties`: each from the one above, keeping on-beat and held notes, with 1/2, 1 and 2 beat padding, fewer chords and fewer lanes; drums keep the snare over the kick), replaces that part in the song's chart (or writes a new song on a 120 BPM grid) and keeps it as a version whose provenance names `riffover-take`, so VERSIONS labels it RECORDED TAKE.
- **The chart editor** (`Main.Editor.cs`, `Charts/ChartEdit.cs`): `Phase.Editor` draws one part on the highway with the strike line as the cursor. `ChartEdit` is the Godot-free model: a cursor on the song's beat grid at a snap (1/4 to 1/32), gem toggles, open notes, sustains, hammer-ons and deletes, each undoable (200 levels). It edits the chart only: a song with its own audio (imported or from Explore) plays that, anything else plays in the music app, which the editor seeks and pauses, and EDIT IT is disabled when neither can be played from a spot. TEST FROM HERE runs the judge from four beats before the cursor without failing or uploading a replay. The menu also halves or doubles the beat grid and nudges it. SAVE AS A VERSION keeps the lower difficulties or makes them from Expert (`ChartReducer`), and the provenance names `riffover-edit`, so VERSIONS labels it EDIT.
- **Versions** (`Charts/ChartVersions.cs`, `Main.Versions.cs`): each of the library's own song folders keeps every version of its chart in `versions/<n>/` (copies of `song.ini` and `notes.mid` or `notes.chart`, plus a `version.json` with how it was made, when, the charter version and a sha256 of the note files). The song folder itself always holds the version in use, so nothing that reads songs changed; which version is in use is worked out by comparing note files, never stored. Charting again first keeps the current chart (if it isn't kept yet), then keeps the new one. USE THIS ONE copies a version's files back; DELETE asks first, then removes one; deleting the one in use switches PLAY to the newest other version first, and deleting the only version deletes the song (the same path as EXPLORE → ON THIS PC). Audio stays in the song folder, shared by every version. Scores (`Game/Scores.cs`) keep a best per version (`versions` in scores.json) besides the song's best on any version, which records the version it was set on.

- **Which app:** the media bridge follows one session at a time (see below). From the moment a song is picked until the game is back at the menu, the bridge is locked to the app playing it, so another app starting up can't take over mid-song.
- **Unusable timelines:** if the session reports no usable song position (`MediaSnapshot.TimelineOk` is false), AUTO CHART and PLAY are disabled with an explanation, and a learn pass in progress is cancelled.
- **Learning:** first rewinds to 0:00 if the song is more than ~3.5s in (see `RestartAsync` below) and presses play if needed. It aborts if the app pauses for more than a second, because WASAPI loopback stops delivering buffers while nothing renders, which would make the audio's timeline wrong. The end of the song, a track change or a stop finish learning, as long as at least 90% of the song was heard.
- **Cue:** SMTC can't choose a track, so the player starts the picked song in their app, and the show begins as soon as any app reports it.
- **Part:** each local player picks an instrument, then a difficulty (more players join here; see Seats below); the last pick is offered first. A part that can't be played says why instead of starting (`PartState`): the chart predates that part (re-learning adds it), or nothing was heard for it.
- **Intro** stages:

  ```mermaid
  sequenceDiagram
      participant G as Riffover
      participant A as Music app (SMTC)
      G->>A: restart if underway, then pause
      A-->>G: Paused, held for 350 ms
      Note over G: crowd roar, four clicks at the song's tempo, notes already scrolling
      G->>A: play, sent the app's start delay before the downbeat
      A-->>G: Playing
      Note over G: Playing: SMTC readings correct the song clock
  ```

  1. *Pausing*: restart the track if it's underway, send pause, and wait until the snapshot shows Paused for 350ms. If it never pauses, the game jumps into Playing live, with no count-in.
  2. *Counting*: crowd roar, then four clicks at the chart's local beat length. The song clock runs from `resumePos - countInLength`, so notes scroll in before the song starts.
  3. *Starting*: play is sent the app's start delay (`Settings.PlayLatencyFor(app)`) before the downbeat. Once the app reports Playing, control goes to Playing, and SMTC readings start correcting the clock.
- **Playing:** a pause from the app itself (or a headset button) opens the pause menu; so does the window losing focus.
- **Results:** the game pauses the app at the end, so autoplay doesn't roll into the next track behind the score screen. If your hits were consistently early or late, **FIX MY TIMING** shifts the audio offset by that much. `SectionBreakdown` (Godot-free) splits the run by section: the chart's named sections, or stretches of about 20 s cut on bar lines when it has none. Each section's accuracy counts only the notes the run reached. The results strip draws a bar per section and names the weakest one with at least 8 notes.
- **Practice** (`Main.Practice.cs`, `Game/Practice.cs`): a section, looped or played on to the end, from pause → PRACTICE or the weakest section on the results. Each pass loads the judge from the section's start, skips notes outside it, and counts back in from a 2 s run-up through the same path as resume (`BeginResume`). Slowing down works only on the song's own audio: `LocalAudioBridge.Rate` sets the player's pitch scale and turns on a pitch shifter on its `Song` bus to keep the pitch. `SongClock.Rate` runs the clock at the same speed, and the count-in clicks and the audio and video offsets scale with it. Practice is unranked (`RunRules.Practicing`: no replay, no best) and never fails.

## Media bridge (`game/src/Bridge/`)

`WindowsMediaBridge` reads Windows' System Media Transport Controls. Session choice:

```mermaid
flowchart TD
    Locked{"Locked to an app for this song? (LockedAppId)"}
    Pinned{"App pinned in Settings? (PinnedPlayerAppId)"}
    Current{"Windows has a current session?"}
    Any{"Any session playing?"}
    UseLocked["That app's session, or none"]
    UsePinned["That app's session, or none"]
    UseCurrent["Windows' current session"]
    UsePlaying["The first playing session"]
    UseAny["Any session, or none"]

    Locked -- yes --> UseLocked
    Locked -- no --> Pinned
    Pinned -- yes --> UsePinned
    Pinned -- no --> Current
    Current -- yes --> UseCurrent
    Current -- no --> Any
    Any -- yes --> UsePlaying
    Any -- no --> UseAny
```

A locked or pinned app that isn't open means no session, not a fallback to another app. When the pinned app is missing, the main menu and STUDIO offer **USE ANY APP** to go back to following whatever's playing.

The session list refreshes on `SessionsChanged` / `CurrentSessionChanged`, with a slow poll as a safety net.

- **Timeline check** (`TimelineCheck`): flags a session when it reports no length, when its position stamp isn't refreshed after playback starts, when it restamps but the position barely moves, or when extrapolating runs far past the end. Browser players often do one of these.
- **App names** (`PlayerApps`): turns `SourceAppUserModelId` into the name Windows gives the app (`WindowsAppNames`: a packaged app's display name via `AppInfo`, or an exe's product name from its version resource; else a cleaned-up id) and a stable key for per-app settings (the exe or package name, lowercased). Riffover keeps no list of apps or brands.
- **Restart** (`RestartAsync`, shared by every bridge in `MediaRestart`): seek to 0 if the app allows it and check that it landed; otherwise send Previous. Most apps restart the song once it's a few seconds in; if the title changes instead (it went back a track), send Next to get back to the song from the top. True only when the same track ends up near 0:00.

On Linux, `MprisMediaBridge` follows players through MPRIS, the D-Bus interface Linux media players share (`Tmds.DBus.Protocol`, managed code, so it's in every build). It polls the followed player's properties every 100 ms and lists the players on the session bus once a second. The engine-free half (`Mpris`) turns bus names into app ids (`org.mpris.MediaPlayer2.firefox.instance_1_23` → `firefox`, so a pin holds across launches) and picks the player: the locked app, then the pinned one (missing means none, as on Windows), then the one that most recently started playing, then the one that played last. Seeking uses `SetPosition` on the track id, or a relative `Seek` when the player gives none. App names come from the player's `Identity`.

On macOS, which has no public now-playing API for other apps, `MacMediaBridge` asks players with Apple events. A monitor (`mac-monitor.js`, JavaScript for Automation under `/usr/bin/osascript`, embedded in the assembly) lists the running players every second and reads the ones Riffover may control every 200 ms, one JSON line per read (`MacPlayers.Parse`). A player is any regular app whose scripting dictionary names a player state, a player position and a current track, so there's no list of apps; the app id is its bundle id. Play, pause, seek and skip each run a short `mac-command.js`. Choosing the player is `Mpris.Choose`, as on Linux. An Apple event to a hung app waits up to two minutes, so the monitor prints `{"asking": id}` before asking each player: one that hasn't answered in 3 seconds is left out of the file of players it may ask for 30 seconds, and the monitor restarts without it, so the others are still followed. Lengths over 36,000 are taken as milliseconds (some players give those).

macOS asks the player before Riffover may control an app (Privacy & Security → Automation). `MacAutomation.Check` asks macOS whether it's allowed without showing anything (`AEDeterminePermissionToAutomateTarget`), so the monitor only ever reads allowed players, and the game never prompts at launch. `IMediaBridge.Engage`, called each frame in STUDIO and on the cue screen, shows macOS's dialog for the rest, once per app. The dev build adds `NSAppleEventsUsageDescription` to the app's Info.plist. Builds are signed ad hoc, so macOS may ask again after an update.

## Songs and charts

Charts and scores are keyed by song, not by app: `TrackKeys.Make` gives normalized artist + title + length in seconds (`"queen|bohemian rhapsody|355"`). Normalization folds case, Unicode forms, curly quotes, dashes and whitespace. `SongLibrary.Find` matches artist and title exactly (after normalization) and lengths within 2s, since apps often disagree by a second; `Main.KeyOf` resolves every snapshot through it. Charts and scores saved under the older `"Artist — Title"` key are migrated when the library is scanned.

`SongLibrary.Scan` lists learned and downloaded songs (song folders in `user://charts`: `song.ini` + `notes.mid`) and community songs from the player's songs folders (read where they are; `user://imported` holds only the import index), keeping one chart per song (`SongLibrary.Dedupe`). Imported charts also match within 10s of length, and on artist and title alone when they don't know their length. The import scanner (`game/src/Charts/Import/ImportScanner.cs`) runs on the thread pool at startup and on Rescan, and `Main.TickImport` refreshes the setlist when it finishes. See [importing charts](importing-charts.md).

## Learn audio

`WasapiLoopbackRecorder` captures the now-playing app's process tree (found by exe name, or by package app id for Store apps), falling back to the whole system mix. It downmixes to mono floats in memory (`MonoAccumulator` → `LearnClip`); no audio is written to disk. When the song ends, `LearnRunner` passes the clip to `ChartGenerator` (`game/src/Charts/Learn/`, engine-free; the only charter, tuned with `tools/eval`) and writes the chart through a temp file and a rename, so a crash never leaves half a chart. Startup sweeps WAVs older builds left in `%TEMP%\Riffover\learn\`, `%TEMP%\Overdub\learn\` (before the rename to Riffover) and `user://recordings`.

On Linux, `PulseRecorder` does the same through libpulse, which speaks to PulseAudio and to PipeWire (through pipewire-pulse) alike. It records only the player's own stream (`pa_stream_set_monitor_stream` on its sink input), found by the process that owns the player's MPRIS name or one of its children (browsers play from a child), else by the stream's app name or binary; failing that, the default output's monitor (the whole system mix). Without libpulse on the system, AUTO CHART says system audio isn't available.

On macOS, `MacAudioRecorder` runs `riffover-listen` (`tools/macos-listen`, Swift, built for macOS 13 or later by the dev build and placed in `Riffover.app/Contents/MacOS`), which captures with ScreenCaptureKit: only the player's app (by process id or bundle id), else everything except Riffover. It writes 48 kHz stereo float32 to its output, with silence where the capture skipped, reports on its error output (`source app …`, `source system`, `started`, `error …`), and stops when its input closes. macOS asks once to allow Riffover under Screen & System Audio Recording; until then AUTO CHART says where to turn it on. On macOS 11 and 12, AUTO CHART says it needs macOS 13. CI builds the helper and runs the monitor on a Mac (`game-macos` in `ci.yml`).

`Settings.KeepRecordings` is a **dev flag**, off by default and not shown in the settings menu: set `"keepRecordings": true` in `settings.json` and each pass's audio is also saved to `%TEMP%\Riffover\recordings\`, for debugging the chart generator.

## Threads

| Thread | What runs there |
| --- | --- |
| Godot main | Everything in `Main`, `Judge`, `StageScene`, `Crowd`, `Hud` |
| Bridge poller | `WindowsMediaBridge` polls SMTC every 50ms (`MprisMediaBridge` polls D-Bus every 100ms; `MacMediaBridge` reads its monitor's lines, every 200ms) and publishes immutable `MediaSnapshot`s |
| WinRT/thread pool | play, pause, skip and seek commands; `RestartAsync` |
| NAudio capture | `WasapiLoopbackRecorder.OnDataAvailable` (libpulse's thread for `PulseRecorder`, a reader thread on the helper's output for `MacAudioRecorder`) appends to the in-memory clip under a lock |
| Learn task | `LearnRunner` runs `ChartGenerator` in a `Task` (it parallelizes the heavy DSP internally); `Main` polls `IsCompleted` each frame |
| Catalog | `SongCatalog` fetches the catalog and downloads songs on the thread pool; finished downloads are queued for `Main`, which registers their charts |
| Import | `ImportScanner` walks the songs folders and reads new or changed songs in a `Task`; `Main` polls it each frame |

## Timing

- Input events are timestamped with `Time.GetTicksUsec()` when they arrive (`Input.UseAccumulatedInput = false`, agile event flushing on), so judging isn't quantized to the frame rate.
- With the song's own audio, the clock reads the heard position (playback position + time since the last mix − output latency) every frame and corrects a slice of the error, halving it every 0.1 s, so it stays on the audio without jitter; with a music app it ignores drift under 30 ms, since those readings are coarse.
- Song time at an input = `SongClock.PositionAt(eventTime) - AudioOffsetMs`.
- The highway is drawn at song time + `VideoOffsetMs` + one screen refresh with fixed VSync on (the frame shows up a refresh later; variable refresh shows it as it's drawn, so adds none), so the picture and the judge agree.
- Count-in clicks are started early by the output latency, so they're heard on the beat.
- Hit windows (`Judge.Windows`) narrow with difficulty: Standard is ±100 ms on Easy, ±90 Medium, ±80 Hard, ±70 Expert (perfect ±50/45/40/38), drums +5 ms; Relaxed adds 30 ms (perfect +10), Strict takes 10 (perfect −5). The site's replay judge (`web/lib/scores/judge.ts`) uses the same numbers.
- Settings → CALIBRATION → CALIBRATE (`Main.Calibrate.cs`, arithmetic in `Game/Calibration.cs`; also the last step of the first-time setup, `Main.Setup.cs`). Each part is a page (what to do, START), a run and a result, and nothing runs until START. A run is 4 beats that don't count, then 16 that do: taps against clicks give the audio offset; taps against a falling gem, sound off, give the video offset. Signed errors to the nearest beat, outliers dropped, median.

## Controllers (`game/src/Main.Controllers.cs`, `game/src/Game/`)

`Controls` turns keyboard and joypad input into timestamped play inputs. Xbox 360 guitars come through Godot as XInput joypads; Xbox One and Series guitars are read through Windows.Gaming.Input (`XboxOneGuitars`), with tilt, whammy and the Share button (Windows keeps it out of Windows.Gaming.Input; it works as Surge) from GameInput (`GuitarExtras`). One guitar can show up as two devices (both readers see it, or its USB adapter shows up twice): `DeviceTwins` pairs devices that press and release the same button within 30 ms, ignores the higher-numbered one from then on, and undoes the pair if that one starts pressing on its own. Pairs are only learned in menus or with one player here, since two people strum together all the time. Anything else is mapped once in the binding wizard.

Drum kits (`Game/DrumPads.cs`, `Main.Drums.cs`): USB-MIDI kits are opened with `OS.OpenMidiInputs()` at startup, on the main menu (unless a guest is playing on one, since reopening renumbers them) and from Settings → CONTROLLERS → DRUM KITS. On macOS only at startup: Godot's CoreMIDI driver can't be reopened once closed (`Main.MidiReopens`), so a kit plugged in later needs a restart. Each MIDI input is its own device, `InputDevices.FirstMidi` (128) plus its index, clear of joypads (0+) and Xbox One guitars (64+). `Controls` reads `InputEventMidi` note-ons with velocity above 0, maps the note to a drum lane (the kit's own map from Settings.DrumKits, else `DrumPads.GmLane`, the General MIDI table, unit tested), drops a repeat on the same lane within 25 ms (`DrumPads.Debounce`), and queues a press and release at the event's time, marked `Pads`. Joypad kits are told apart by name (`DrumPads.LooksLikeDrums`) and read through `Settings.Drums` (default: kick on the left bumper, pads on B, Y, X, A); Xbox One and Series kits only when Windows' name for them says "drum" (`IXboxOneGuitars.IsDrums`, untested). Both advertise pads only, so they start part select on drums, but pads tap any part (`Seat.TapMode`). BIND DRUMS runs `DrumPads.PadWizard` (hit each drum) for a MIDI kit, or binds five buttons for a joypad kit. In menus a kit's pads become the guitar's: green picks, red backs out, yellow and blue strum up and down (`Main.MenuInputOf`).

Every half second the game lists what it can see (those guitars plus every joypad Godot reports) for the controller pill on the menus: `NO CONTROLLER · KEYBOARD READY`, or `GUITAR · <name>` / `CONTROLLER · <name>` with `+N` for extras. The pill lights up while a controller is sending input, so a connected-but-silent controller is easy to spot. Plugging one in or pulling it out shows a toast.

## Seats, the lobby and input kinds (`game/src/Game/Lobby.cs`, `Seat.cs`, `SeatFeed.cs`, `RunRules.cs`, `game/src/Main.Players.cs`)

Every player is a seat, one to four, and player 1 is a seat like the others: single player is a lobby with one seat. There is no separate "main judge" path. `Lobby` (Godot-free, unit tested) holds the seats and who owns each: **open**, **local** (a device id: the keyboard is -1, Godot joypads 0 and up, Xbox One and Series guitars 64 and up) or **remote** (a peer or account id and a display name). It handles joining (the lowest open seat), leaving, readiness, which seat a device's input goes to (`Route`; with one local seat every device plays it), and the **account seat**: one local seat, player 1 by default, the only one that records a replay and uploads. Other local seats keep their scores on this PC; a remote seat's account is never uploaded from here.

`Main.Players.cs` gives each seat a `SeatPlay`: its own `Judge` (every judge gets `Judge.SetLeniency(leniency, its difficulty, its drums flag)`), `Health`, highway, gems, banners and results. `StageScene.Highways.cs` lays out one to four highways, each scaled about its strike line, and all of them draw at `RenderTimeAt(now)`. `StageScene.Look.cs` draws each the way its player set it (`PlayerLook`: note speed, left-handed, colors, shapes), which changes nothing about judging. A seat that fails drops out; the song fails only when every seat has. Surge and whammy/tilt go to the seat whose device sent them. The account seat's replay gets exactly the calls a solo run gets, in the same order.

**Input kinds.** Each instrument says what drives it (`InstrumentInfo.Input`: frets for guitar, bass, rhythm and keys; pads for drums; voice for vocals), and each device says what it drives (`InputDevices.Drives`: the keyboard does frets and pads, a guitar frets, a joypad named like a drum kit pads; a microphone id range is reserved for voice). This never locks anyone out of a part: frets tap drums and pads play five lanes (`Lobby.CanPlay` only rules out voice parts when the PC has no voice: `Lobby.VoiceAvailable`, a microphone input or the virtual singer). It decides defaults: `Lobby.Suits` picks where a seat's part select starts, so a drum kit starts on drums; a voice is the PC's, not a seat's device, so nobody starts on vocals.

**Vocals.** One seat a song sings (`Main.Vocals.cs`), since the PC has one voice: part select refuses a second. A seat on vocals is scored by its `Seat.Vocal` judge (`Game/Vocals/VocalJudge.cs`) instead of `Seat.Judge`, and every `ISeatState` member, the results, snapshots and note marks dispatch to it. Each frame of play the voice (`Main.Voice.cs`: the microphone through a silent capture bus, or `VirtualSinger`) is polled into `PitchTracker`/`PitchDetector` (YIN), each reading moved into song time (less `MicDelayMs`), fed to `VocalJudge.Sing`, and `Advance` settles phrases as they end: a phrase's fill (in-tune time over the difficulty's share of its notes' length) rates it, scores it, keeps or breaks the streak, moves the crowd meter and fills Surge. The singer has no highway (`StageScene.Highways` counts the others; 0 hides the board and the camera takes in the band). `VocalTrack` lays out the strip and `Hud.Vocals.cs` draws it with the singer's meters and feedback. Vocal runs never record a replay (`StartReplay`); RECORD and the editor never sing. **Harmonies:** `Chart.VocalLines` lists the lead (0) and each harmony with notes (1-3), and a singer picks one on part select with ◀ ▶ (part select reads the song's chart to know which lines it has). `SeatPlay.VocalLine` loads that line into the judge, the strip draws the other lines faintly as guides, and a harmony's bests are kept under `<song>#harmN` so they never mix with the lead's. In a room, singers on different PCs sing different lines: each seat's line travels with its part (`RoomSeat.Line`, applied by `RoomSeating.Lines`), a singer starts on a line nobody else has (`SingerLines.Free`), and the strip draws the other singers' lines in their seat colour with their name (`HudModel.VocalGuideSingers`, by `VocalTrackView.GuideOf`).

**The remote seam.** Each PC judges only its own players. A seat's state (part, ready, score, streak, multiplier, health, Surge, accuracy, out, and a hit/miss mark per note) is the `ISeatState` interface; a local `Seat` is one, and so is a `SeatSnapshot`. `ISeatFeed` carries snapshots: `Publish` and `TryLatest`, which never waits. `InMemorySeatFeed` keeps the newest snapshot per seat (by sequence number) and is what's wired today; when the lobby has a remote seat, local seats publish to it each frame. A remote seat's judge only holds its notes for drawing, and its gems are marked from the snapshot. A network layer would implement `ISeatFeed` (sending local snapshots and filling in remote ones) and call `Lobby.SeatRemote` / `Release` as peers come and go. Offline play never touches the feed. There is no networking, server or protocol for it yet.

**Run rules.** `RunRules` decides what a run may save. Changing difficulty mid-song (the pause menu's DIFFICULTY row and its dialog, `Main.Difficulty.cs`; per local seat, routed by the pressing device; applied on resume) reloads that seat's chart at the current song time and keeps its score, streak and Surge (`Judge.Tally` / `Resume`). It marks the run unranked: the replay recorder is dropped, `FinishReplay` refuses to send (`RunRules.Uploads`), and no local best is saved (`RunRules.SavesBest`). The results cards say DIFFICULTY CHANGED · NOT SAVED, or PRACTICE · NOT SAVED for practice.

## Explore (`game/src/Main.Explore.cs`, `game/src/Main.ExploreSources.cs`, `game/src/Explore/`)

EXPLORE browses the songs and charts from the player's sources (Riffover's own, and any added in Settings → SONGS & MUSIC → EXPLORE SOURCES), browse first, since players often hold a guitar and can't type. In code it's `Phase.Explore`. The tabs, left to right: **FOR THIS SONG** (from GET CHART in STUDIO: every chart the sources have for what's playing), **SEARCH** (while there's a search: suggestions after two letters, then results from every source), the sources' browse rows merged (NEW, FREE, HAND-MADE, GUITAR…), **CATALOG** (Riffover's free song catalog, with switch chart and delete) and **ON THIS PC** (your own charts, as they'd be listed if shared). Orange (Tab) cycles a filter: all, songs with music, charts only, Creative Commons, guitar, drums. Every result shows its source and license; the same song from several sources shows once, and F5 (Start) switches between them. Nothing downloads before Enter.

## Links from the website (`game/src/Platform/`, `game/src/Main.DeepLink.cs`)

The website's **Open in Riffover** buttons are `riffover://song/<catalog id>` and `riffover://community/<submission id>` links. `DeepLink.TryParse` accepts only those two shapes (lowercase ids, no query, fragment, port or escapes). The installer registers the protocol for the user (`HKCU\Software\Classes\riffover`, removed on uninstall), and exported builds re-register at startup when the keys are missing or point at another exe (`UrlProtocol`). Windows starts a second copy with the link; `SingleInstance` hands it to the running copy over a per-user named pipe and quits, and the running copy comes to the front.

A link opens the song in EXPLORE's CATALOG tab with a confirm on its card (title, artist, size, license, and "Creative Commons: free to download and keep" for CC, CC0 and public-domain licenses, judged from the license id only). Nothing downloads until the player presses Enter. A community song is fetched from the website's `/explore/<id>/entry`, a [source-protocol](search-protocol.md) Song with short-lived signed file URLs (`SourceSong.Parse`), then installed like a catalog song with the same size and SHA-256 checks; the URLs are refetched if they're over 3 minutes old when the download starts, and never saved.

To try it against a local site, start the game with `-- --site=http://localhost:3101` (development builds only; exported builds always use riffover.com).

## Started from Steam (`game/src/Main.Steam.cs`, `game/src/Platform/Steam*.cs`)

The game is one build that works the same with Steam or without. Anybody can add it to their Steam library by hand (ADD A NON-STEAM GAME). It never needs Steam, never starts itself again through it, and every piece below is left out quietly when something is missing. The log's `[steam]` lines say what it found.

`SteamLaunch` reads how the game was started from the environment Steam gives it:

| Started | What's different |
| --- | --- |
| Any other way, or by another program on Steam | Nothing |
| From a library it was added to by hand | Steam's own overlay, which pauses the song (`SteamOverlay`), and its controller settings. The game updates itself as always |
| As its own app on Steam (`RiffoverAppId`, 0 until there is one) | Steam updates it, so the game doesn't, and everything under it is on |

Programs inherit Steam's environment from whatever started them, so only Riffover's own App ID counts as its app.

With an App ID and Valve's library next to the game, `SteamApi` connects and:

- **Friends see what the player is doing** (`SteamPresence`): in the menus, playing a song, in a room. SHOW FRIENDS I'M ONLINE turns it off. JOIN GAME shows under the same rule as on riffover.com: only while the host lets friends join and there's a place.
- **INVITE FROM STEAM** on a room's page opens Steam's list of friends. Invites and JOIN GAME carry a `riffover://room/CODE` link, over the same relay, so players with and without Steam share rooms. Only room links are taken from a friend.
- **The overlay pauses the song**, except in a room.

Steam's overlay also stands in for Windows.Gaming.Input, with a controller list that can be read by index but not with `foreach` (`XboxOneGuitars.cs`).

The library (`steam_api64.dll`, `libsteam_api.so`, `libsteam_api.dylib`) is Valve's and isn't in the repository or the downloads. To try all of this before there's an App ID, take it from the Steamworks SDK (1.65, or another with `SteamFriends018` and `SteamUtils011`), put it in `game/steam/` (run from source) or next to the game's executable, and start the game with `-- --steam-app-id=480`, Valve's sample app. Steam then shows you playing *Spacewar*, to your friends too.

## Free songs (`game/src/Catalog/`, `game/src/Main.Local.cs`)

The catalog only lists free, openly licensed songs (CC0, CC BY, CC BY-SA, MIT; see [catalog sources](catalog-sources.md)), so the audio can ship with the chart. It's served from R2 at cdn.riffover.com (see [`tools/catalog`](../tools/catalog/README.md) for the layout and publishing).

```mermaid
sequenceDiagram
    participant G as Riffover
    participant C as cdn.riffover.com
    G->>C: GET catalog.json (on opening EXPLORE, at most every 5 min)
    C-->>G: songs: title, artist, license, credit, files with size and SHA-256
    Note over G: saved to user://catalog/catalog.json for offline use
    G->>C: GET each file of the picked song
    Note over G: .part file, check size and SHA-256, move into user://songs/<id>/
    Note over G: installed.json written last, the song saved as a song folder in user://charts
```

- **Install** (`SongCatalog`): one download at a time, others queue; cancellable; progress shows on the listing. `CatalogIndex.Parse` drops entries with unsafe ids or file names, missing song or chart files, or bad sizes and hashes. A song counts as installed only when its `installed.json` is there and every file it lists exists.
- **Chart** (`MidiChart`): the song's `notes.mid` (notes 60-64 Easy, 72-76 Medium, 84-88 Hard, 96-100 Expert) becomes a chart with a guitar part, saved in the library as a song folder (`song.ini` with Riffover's `riffover_*` keys, and `notes.mid`), the beat grid from the MIDI tempo map, and provenance `authored`, author "Frets on Fire pack", `source.app` "Riffover catalog", `listingId` the song id. Notes held a third of a beat or less are plain notes. Only the difficulties the file has are written; a missing one plays the nearest (`Chart.NotesFor`). It's keyed like any song (artist + title + length), so setlist, part select and scores need nothing special.
- **Other sources** (`ExploreInstaller`): a result with a `notes.mid` and Ogg audio goes through the same installer. Everything else becomes a song folder in `user://explore/packages/` that the importer reads: chart-only results and full songs the catalog path can't take (a `notes.chart`, other audio, or a `song.ini` of their own) download their chart, `song.ini`, stems and cover under their community names; `.sng` and `.zip` packages are checked by `PackageArchive` (the archive rules in [the source protocol](search-protocol.md)) and unpacked there. Every file is checked against its size and SHA-256 first.
- **Generate** (`OggMix`, NVorbis): `F5` in EXPLORE (or AUTO CHART AGAIN/F5 on the setlist, AUTO CHART on results) decodes the backing track and guitar stem, mixes them to mono and runs the normal `LearnRunner`, replacing the song's own chart with a fresh one (guitar, bass and drums). `F5` again puts the song's own chart back. Scores are kept either way. This doubles as a test bed for the charter against hand-made charts.
- **Play** (`LocalAudioBridge`, `SwitchableBridge`): `Main._bridge` is a `SwitchableBridge` over the Windows bridge and the in-game player. Starting a downloaded song loads it into the player (paused at 0:00), pauses the music app if it's playing, and switches every read and command to the player, so the music app can't change the song underneath. The intro then runs unchanged: pause, seek, count in, play. The play command goes out the audio output latency before the downbeat instead of the app's start delay. Going to the main menu, setlist or EXPLORE unloads it and switches back.
- **Position:** both stems play through one `AudioStreamSynchronized`, so they start, seek and stop on the same audio frame. Position is `GetPlaybackPosition() + GetTimeSinceLastMix() - GetOutputLatency()`, fresh every frame; measured against `SongClock` it stays within about 12 ms, under its 30 ms deadband, so the clock rarely corrects. Commands from worker threads (the intro's restart and pause) are queued for the main thread; Godot's audio nodes belong to it.
- **Misses:** the guitar stem ducks to -30 dB on a miss or overstrum and comes back on the next hit.
- **Credit:** the song's credit line (CC BY-SA asks for attribution) is on its listing, the intro and the results screen; the setlist shows its license.

## Updates (`game/src/Update/`)

Dev builds know which build they are from `res://build_info.json`, which the Dev build workflow writes before exporting (`BuildInfo`). A local or editor build has no such file and never checks for updates.

```mermaid
sequenceDiagram
    participant W as Dev build workflow
    participant R as GitHub dev release
    participant G as Riffover
    participant S as riffover.com/download
    W->>R: upload RiffoverSetup.exe and the portable zip
    W->>R: upload latest.json last
    G->>R: GET latest.json at launch, then every 4 hours
    R-->>G: build number, installer URL, size, SHA-256
    Note over G: newer build: main menu shows UPDATE
    G->>R: download RiffoverSetup.exe, check its SHA-256
    Note over G: run it with /SILENT and quit, the installer starts the new build
    S->>R: GET latest.json, cached about a minute
```

- `Updater` compares the manifest's build number (the workflow's run number) with its own. The check is one GET with nothing sent.
- Only copies installed by the installer update in place (`unins000.exe` next to the game). The portable zip's UPDATE entry opens the download page instead.
- The installer (`tools/installer/riffover.iss`, Inno Setup) installs per user to `%LOCALAPPDATA%\Programs\Riffover`, replaces the old build's data folder on update, and never touches `%APPDATA%\Riffover`, so songs, scores and settings survive updates and uninstalls.
- When a newer build is out, the main menu opens **WHAT'S NEW** once per build: that build's patch notes from `latest.json` (`whatsNew`), in a popover with UPDATE NOW and NOT NOW. After an update the same popover shows once with this build's own notes (`Main.PatchNotes.cs`, `Update/PatchNotes.cs`; see [Patch notes](development.md#patch-notes)). The main menu's UPDATE entry stays either way.
- **Something always shows while it updates.** UPDATE turns the popover's foot into progress: the download (CANCEL stops it, and a connection silent for 30 seconds gives up), the check, then the installer starting. Windows scans a new installer before it shows anything, so the game quits only once the installer's window is up (`InstallerWindow`); the installer's window in turn stays, saying *Starting Riffover...*, until the new build's own window is up (`WaitForGame` in `riffover.iss`, at most 30 seconds). A song starting underneath (a room's) stops the download, so an update never closes the game mid-song.
- The download is checked against its SHA-256 before it runs. Signing switches on, for builds from `main`, once the `SIGNING_PROFILE` variable is set (see [Windows signing](development.md#windows-signing)). The workflow then uses Azure Artifact Signing to sign `Riffover.exe`, its crash handler and `RiffoverSetup.exe`, checks the signatures, and writes `installer.signer` (`Flagon, Inc.`) into `latest.json`. From then on the updater runs an installer only if Windows trusts its signature (`WinVerifyTrust`) and the certificate names Flagon, Inc. and chains to Microsoft's identity-verified code-signing root, which Azure Artifact Signing issues under (`InstallerSignature`, `Roots`), so a same-named company's certificate from another authority can't sign an update. The manifest's `signer` only switches the check on: whatever name it gives, the updater checks for Flagon, so a tampered manifest can't vouch for someone else's certificate. A copy that is itself signed demands a signed update, even if a manifest leaves `signer` out.
- Old builds are told which build to get to, from riffover.com's `Deprecation`, `Sunset` and `Riffover-Minimum-Build` headers or from the manifest's `minimumBuild`. Nothing stops working. See [Old game builds](api.md#old-game-builds).

## First-time setup and settings

- `Main.Setup.cs` (`Phase.Setup`): screen, controller (with a test), calibration. `MaybeFirstSetup` opens it when `Settings.SetupDone` is false and the game wasn't started with flags or a link; `--setup` forces it, and Settings → HELP → RUN SETUP AGAIN reopens it. Settings that already have offsets count as set up.
- `Main.Tutorial.cs` (`Phase.Tutorial`): LEARN TO PLAY, offered after setup. Its song is generated, chart and sound (`Charts/TutorialSong.cs`, no Godot in it), and each lesson is a practice run over one section of it with live coaching. 60% passes a lesson; the Surge lesson passes when Surge is used. No scores are saved. `UI/Hud.Lesson.cs` draws the moving picture beside the instructions.
- `Main.HitFeel.cs`: HIT FEEL, a page under GAMEPLAY. `Game/HitFeel.cs` holds its numbers, presets and share code; `Judge.SetLeniency` takes it, and `RunMods.Feel` keeps those runs apart and off the leaderboards, since the server judges with the standard feel.
- `Main.Tour.cs`: TOUR, `Phase.Tour`, drawn by `UI/Hud.Tour.cs`. `Game/Tour.cs` holds the rules and the save (`user://tour.json`): gigs drawn from the library by how hard and long songs are, goals, boosts, chances, fans and ranks. Boosts that change playing go through `RunMods` (`SurgeStart`, `ExtraMs`), so those runs are kept apart. `Main.RoomTour.cs` takes a room along on the host's tour. `--smoke-play=N --smoke-tour` plays two gigs.
- `Main.DropIn.cs`: PLAYERS on the pause menu, joining and leaving mid-song on this PC. `--smoke-play=N --smoke-drop` tries it by controller.
- `Game/SetlistSort.cs`: the setlist's order, groups, search and scrolling window (engine-free, unit tested); `Main.Sort.cs` feeds it and has the SORT SONGS dialog. A song's extra facts (`SongFacts`: genre, year, track) come from the listing in `user://imported`.
- `Stage/StageScene.Venues.cs`: the five venues round the same stage, their walls drawn by `venue.gdshader`; `Main.Show.cs` picks which (the tour's, or Settings → YOUR SHOW). The website's stage is the arena.
- `Main.Art.cs`: covers and backgrounds from song folders (`Charts/Import/SongArt.cs`), on the setlist and, through `Stage/StageScene.Art.cs` and `led.gdshader`, on the big screens.
- `Game/BoardDesigns.cs`: HIGHWAY DESIGN, drawn by `board.gdshader`, with the tour rank that opens each. Keep new ones dark: notes have to read the same on all of them.
- `Main.Preview.cs`: what the menus sound like. Only the song being looked at in the setlist and part select, and the one just played on its results (`Audio/SongPreview.cs`); every other menu is quiet.
- `Main.Weekly.cs`: THIS WEEK'S SONG on the PLAY page. `Game/WeeklySong.cs` picks it from the date and the catalog, and the website picks the same one in `web/lib/weekly.ts`; tests on both sides hold the same answers.
- `Game/SongGoals.cs`: the four goals on every part, kept in `scores.json` with the best score.
- `Main.Mods.cs`: MODIFIERS over part select. `Game/RunMods.cs` holds what's on, makes the notes the judge loads (`LoadSeat`; the chart isn't touched) and gives each combination its own key in `scores.json` (`ScoreKeyFor`). `RunRules.Modified` keeps those runs from uploading. At another speed every judge window scales, so a player has the same real time, and `LocalAudioBridge.DelaySec` counts the pitch shifter's delay.
- `Main.Freestyle.cs`: FREESTYLE SOLOS. `Game/Freestyle.cs` finds a part's solos (the chart's markers, or sections named after them), picks the note each fret plays and scores the solo; the judge skips the notes inside and hands it every press. `Charts/Learn/ScaleFinder.cs` finds the minor pentatonic that fits from the song's stems, in the background, and `Audio/LeadPlayer.cs` plays the tones `Audio/LeadTones.cs` makes. `--smoke-play=16 --smoke-watch --smoke-freestyle` plays one; `--bot --song=TITLE --look=freestyle` plays one on a real song from source.
- `Main.Replays.cs`: runs played again. Watching feeds a replay's inputs to player 1's judge at their own times (`ReplayRunner.Apply`, the step the re-judge uses too); racing compares the score with `Online/GhostRun.cs`, the best run judged again off the main thread. `Online/BestReplays.cs` keeps one replay per part in `replays/best`, apart from the upload queue. `--smoke-play=8 --smoke-watch` checks the whole path.
- `Main.Timing.cs`: the results' MY TIMING (`Game/TimingReport.cs`, from the judge's offsets, in real milliseconds) and SHOW MY INPUTS, both drawn by `UI/Hud.Inputs.cs`.
- `Main.Preview.cs`: resting on a song in the setlist plays a bit of it (`Audio/SongPreview.cs`; `Charts/Import/PreviewPlan.cs` picks the files and the start). Reading and stream-making happen off the main thread, and `Audio/OpusCut.cs` decodes only the stretch it needs.
- `Main.SettingsSections.cs` lists the settings sections and each one's rows, in order. A new row must be added to a section: an unlisted one lands in GAMEPLAY and logs a warning.
- `Boot.cs` is the main scene: it draws `UI/LoadingScreen.cs`, then starts `Main`. `Main.Startup.cs` builds the game a piece a frame behind it (`StageScene.Build`, `Hud.Build`), drawing in between, so nothing blocks the window for long and the engine gets the shaders a few at a time; new startup work goes there, with a `yield` after anything slow. `Main.Warmup.cs` keeps that screen up while the stage's shaders compile. The camera first sees an empty layer (`Stage/StageScene.Warmup.cs`), so Godot compiles everything in the background and no frame waits for it; then the stage comes in one or two new kinds of piece a frame, since the first of a kind can make the drawing wait for its shader (`Game/WarmupPace.cs`). A graphics setting that needs new shaders (`ShaderNeeds`) does the same behind the menu. The log says how long it took (`[warmup]`). To see a first start again, run with a throwaway `APPDATA`; your graphics driver may keep a cache of its own.
- `Main.Graphics.cs` applies the window (`ApplyWindow`): a mode, a monitor (1-based; 0 lets the system choose) and a size. It leaves fullscreen before moving to another monitor.

## Problem reports (`game/src/Main.Report.cs`, `game/src/Platform/ProblemReport.cs`)

REPORT A PROBLEM posts one Sentry envelope (a user feedback item, plus `details.txt` and the last two logs as attachments) to the same project as crash reports, without the SDK, so the game knows whether it arrived. It works with crash reports off and in builds made from source, because it's only ever sent by pressing SEND; `RIFFOVER_SENTRY=0` blocks it. The files go through `CrashScrub`, and songs folders become `<songs folder>`. Because the log is sent, don't print account names, friends' names or tokens to it.

## Crash reports (`game/src/Platform/CrashReports.cs`, `CrashScrub.cs`)

Crashes and errors go to Sentry (project `flagon-io/riffover-game`; the website reports to `flagon-io/riffover-web`) through Sentry's SDK for Godot in `game/addons/sentry`. It catches engine crashes, C# exceptions, including the ones Godot catches inside a callback and carries on from, and engine errors.

- Auto-init is off (`[sentry] options/auto_init=false` in `project.godot`). `Main._Ready` calls `CrashReports.Apply` right after loading settings, so the setting decides: on by default, and **Settings → PRIVACY → CRASH REPORTS** starts or stops Sentry at once.
- Only CI builds send (`BuildInfo.IsDev`), tagged `release=riffover-game@<version>-dev.<build>` and `environment=dev`. Local and editor builds send nothing unless `RIFFOVER_SENTRY=1` is set (they're tagged `environment=local`), and `--shot` runs never send. `SENTRY_DSN` and `SENTRY_ENVIRONMENT` override the defaults.
- Every event, breadcrumb and log line passes through `CrashScrub`, which turns home folders in paths into `~` and blanks the signed-in username. The game's log isn't attached, the user is anonymous (no PII, and the projects don't store IP addresses), and only warnings and errors become breadcrumbs. Each report is tagged with the screen (`Phase`) the game was on.
- **Engine crashes** never send a memory dump, which would hold the PC's environment variables and the player's name. The exports use the SDK's native backend (`sentry/crash_backend=1` in `export_presets.cfg`): its helper, `sentry-crash`, reads the stacks on the PC. It's set to leave its report on disk (`sentry/external` in the user folder) instead of uploading it, because the report lists every loaded library with its full path. The next start scrubs it, moves it to `crashes` and sends it (`CrashOutbox.cs`), or deletes it if crash reports are off. On macOS, Sentry keeps the report itself (`~/Library/Caches/SentryCrash`), and the game scrubs it there before starting Sentry.
- **Engine errors** go out as C# events, not the SDK's own, for the same reason: those carry the library paths too. The SDK's structured logs are off, since nothing can scrub them.
- **Linux:** a segmentation fault inside the engine isn't reported. .NET uses that signal for null references, and Sentry's handler took every one, even caught, for a crash (`RuntimeSignals.cs`). Other engine crashes are reported.
- **macOS:** the SDK's app hang reports are off (`EnableAppHangTracking`). They skip every hook, like a crash, and carry the full library paths. On Apple silicon the engine stops itself with a breakpoint instruction, which .NET takes for its debugger and restarts forever, hanging the game with reports on or off; `PAL_MachExceptionMode=2` in the app's Info.plist (`LSEnvironment`, set by the dev build) tells .NET to leave them alone on every thread. macOS only applies that to an app it opens (Finder, the Dock, links), so `MacTraps.cs` also takes them away on the main thread; started by its path from a terminal, a trap on another thread that runs C# still hangs. The check crashes both.
- **Windows:** an engine crash inside a call from C# isn't reported. .NET ends the process itself (`Fatal error. 0xC000001D` in the test) before Sentry's handler runs, with either of the SDK's backends. Crashes in the engine's own loop are reported.
- **The check:** `tools/crash-check` crashes a build on purpose and fails if the game hangs, or the report has no stack, or has the home folder, the computer's name, anything from the environment or a memory dump. The dev build runs it on all three systems before publishing.
- Offline, reports wait on disk (`%APPDATA%\Riffover\sentry` and `crashes`) and go later; nothing waits on the network.
- The SDK's native libraries aren't in git: the first `dotnet build` downloads the release (`FetchSentryGodot` in `Riffover.csproj`), checks its SHA-256 and keeps the three desktop platforms in `addons/sentry/bin`. Godot registers the extension on its next import (open the editor once, or `godot --headless --path game --import`). Without the libraries the game plays on and says `[crash] crash reports unavailable`.

## Usage counts (`game/src/Platform/UsageCounts.cs`, `Main.Usage.cs`, `services/usage`)

How many copies are opened and play a song, with no ID. At most twice a day the game POSTs `{ event, build, os, first }` to `https://counts.riffover.com/`, a Worker that checks it and adds it to Cloudflare Analytics Engine (kept three months). It never reaches the website or its database.

- `first` lists what the ping is the first of on that PC: `day`, `week` (from Monday), `month`, all UTC. The game works it out from the last day that arrived (`usageOpenedDay`, `usagePlayedDay` in the settings), so adding them up gives copies per day, week and month.
- **Settings → PRIVACY → USAGE COUNTS**, on by default. The main menu says so once, and nothing is sent before it has.
- One try, five seconds at most, off the main thread. A failed ping is dropped, and the next launch or song tries again.
- Only published builds send. `RIFFOVER_USAGE` sets another address, for any build, or `0` to stop. Screenshots, CI's runs, demos and headless runs never send.
- Sentry's sessions and performance traces are off: they said the game was opened, under the crash reports' switch.
- Reading the counts, running it locally and deploying: [services/usage](../services/usage/README.md).

## Platform seams

`IMediaBridge` and `IAudioRecorder` are the main OS-specific pieces, with the Xbox One guitar readers (`IXboxOneGuitars`, `IGuitarExtras`), the token store and the link registration. Everything else is plain Godot and C#. Non-Windows builds compile without the Windows parts (no `WINDOWS` symbol); the macOS and Linux parts are managed code (osascript and a helper process on macOS, D-Bus and P/Invoke into libpulse on Linux) and are in every build.

### Capabilities (`game/src/Platform/Capabilities.cs`)

One static class says what this OS can do, so nothing else checks the OS itself:

| Capability | What it means | Windows | macOS | Linux |
| --- | --- | --- | --- | --- |
| `MusicApp` | Follow and control the music app: now playing, position, play/pause/seek | yes (SMTC) | yes (Apple events) | yes (MPRIS over D-Bus) |
| `SystemAudio` | Hear the music app, for AUTO CHART | yes (WASAPI loopback) | yes (ScreenCaptureKit, macOS 13+) | yes (libpulse: PulseAudio or PipeWire) |
| `XboxOneGuitars` | Read Xbox One and Series guitars Godot doesn't see | yes (Windows.Gaming.Input) | no | no |
| `GuitarExtras` | Their tilt, whammy and Share button | yes (GameInput) | no | no |

`Capabilities.For(os)` is the table; a feature is on when the OS supports it **and** the build has the code (`Capabilities.Built`: everything in the Windows build, the music app and system audio in the others). Every OS Riffover ships for has both now; the rest of this section is for an OS that doesn't (`OsKind.Other`, or a debug run pretending). `MediaBridgeFactory`, `AudioRecorderFactory`, `XboxOneGuitarsFactory` and `GuitarExtrasFactory` pick the real implementation or the null one from it. Turning a feature on for an OS is its implementation behind the same interface plus one line in `For`.

Where `MusicApp` is off, the menus (`Main.Platform.cs`) show everything that needs it as a disabled row with a **COMING SOON** badge (`Capabilities.Soon`) and one line (`Capabilities.MusicAppSoon`): STUDIO's CREATE (AUTO CHART, RECORD over what's playing, GET CHART for it), AUTO CHART AGAIN (except a free song, which charts again from its own audio), RECORD and EDIT on songs without their own audio, Settings → MUSIC APP, START DELAY and SONG AUDIO. Songs with their own audio always play it there (`ImportedStemsFor` ignores SONG AUDIO), a song without any can't be picked (part select and `BeginCue` say why instead of waiting on a cue screen), and STUDIO adds RECORD A CHART. A pinned music app in Settings is kept but ignored. PLAY, EXPLORE, RECORD, EDIT, versions, PUBLISH, local multiplayer, drum kits and accounts work the same everywhere.

Debug runs (never an exported build) take `--pretend-os=macos` or `--pretend-os=linux`: the game behaves like it does there, Windows parts left out, so its menus can be shot on Windows (`-- --shot=studio --pretend-os=macos`).

### Other OS seams

- **Sign-in tokens** (`Online/TokenStore.cs`): DPAPI on Windows (`account.bin`); on macOS and Linux a file only the user can read (`account.json`, created 0600 and tightened again on load). The keychain would be better and fits behind `ITokenStore`, but from .NET it means native interop, or the `security` CLI, which takes the secret as an argument visible to other processes.
- **One running copy** (`Platform/SingleInstance.cs`): .NET's named pipes are Unix domain sockets on macOS and Linux, with `CurrentUserOnly` checking the peer, so the same code hands links over there; the tests run on Linux in CI.
- **`riffover://` links** (`Platform/UrlProtocol.cs`): registry keys on Windows; on Linux a hidden desktop entry (`~/.local/share/applications/riffover-links.desktop`, `MimeType=x-scheme-handler/riffover`) made the default with `xdg-mime`, written at startup by exported builds. On macOS the dev build puts `CFBundleURLTypes` for `riffover` in the app's Info.plist, and Godot passes the open-URL Apple event on as an argument, `--uri="riffover://…"` (quotes included), which `DeepLink.FindIn` reads. When the game is already running, Godot starts a second copy with that argument, which hands the link over through `SingleInstance` like on the others.
- **Files:** community song folders are matched ignoring case (`ChartImporter.FindFile`, `SongStems`), so `Song.ini` or `GUITAR.ogg` work on case-sensitive file systems. Media session app ids are Windows paths and split on `\` everywhere.
- **Updates:** only the Windows installer updates in place; elsewhere UPDATE opens the download page.

### What's still to build

- **macOS:** the system now-playing info for position and control, and ScreenCaptureKit to capture the now-playing app's audio. Since macOS 15.4 reading other apps' now-playing info needs an entitlement, so this needs research.
- **Linux:** MPRIS over D-Bus for position and control (already player-agnostic), and a PipeWire monitor of the player's stream for capture.
