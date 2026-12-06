# Riffover

Play along to any song on your PC.

Riffover is a rhythm game that plays along with whatever music is playing on your computer (Windows, macOS and Linux; following your music app is Windows-only for now). Whatever app you play it in is the song picker and the sound: start any track like you normally would, open **STUDIO** and choose **CREATE**, then **AUTO CHART**, and Riffover listens to it once and charts it for guitar and drums at four difficulties. Choose **PLAY**, pick the song and your part (instrument, then difficulty), and it pauses your app, counts you in, and resumes on the beat with the note highway rolling.

Already have community charts (song folders with `song.ini` and `notes.chart` or `notes.mid`, or `.sng` files)? Point **Settings → Songs folder** at them and they join your setlist; play the same song in your music app to play along. Only the charts are read, never the audio. See [importing charts](docs/importing-charts.md).

No music app? **EXPLORE** has free, openly licensed songs with hand-made charts: download one and it plays inside Riffover.

On stage, a low-poly crowd and a band (guitar, vocals, bass, drums) play along and react to your streaks, Surge and finish. Accounts are optional: sign the game in with a code and your runs upload as replays the server judges again, for verified scores on the leaderboards, with a profile and friends on riffover.com. Nothing about playing needs one.

No music-service APIs and no music-service logins. On Windows, Riffover reads the "now playing" state that apps publish to the system media controls (SMTC), the same thing the media flyout shows, and listens to that app's audio locally for analysis. The audio is deleted as soon as the chart is built.

> **Status:** development builds only, earlier than early access, for Windows, macOS and Linux. On macOS and Linux, following your music app (AUTO CHART, playing along with it) is coming soon; songs with their own audio, RECORD, EDIT and the rest work (see [docs/getting-started.md](docs/getting-started.md#whats-coming-to-macos-and-linux)). On Windows, Riffover works with apps that report to Windows' media controls with a song position; desktop players work best, browser players are hit or miss. See [First-run checklist](#first-run-checklist).

Riffover is an independent game by Flagon, Inc. It isn't affiliated with or endorsed by any music service or app.

## Playing

1. **Check Windows' sound output.** Play the music through the speakers or headphones you'll use (Settings → System → Sound → Output). Riffover listens to the app that's playing, or to that output if it can't single the app out.
2. **Play a song in any app** that shows up in Windows' media controls (the panel that pops up when you press a media or volume key).
3. **Open Riffover, choose STUDIO, then LEARN.** Let the song play to the end; Riffover charts it and pauses your app.
4. **Choose PLAY**, then the song, your part and difficulty. Riffover rewinds the song, counts you in, and you play along.

## Download

Pre-alpha dev builds for Windows, macOS and Linux are cut by hand from `main` when there's something worth trying: [riffover.com/download](https://www.riffover.com/download), or straight from the [dev release](https://github.com/flagon-io/riffover/releases/tag/dev). The download is free and it's the whole MIT-licensed game; the download page takes an optional tip to support development, which unlocks nothing in the game.

- **RiffoverSetup.exe** installs for your user (no admin) to `%LOCALAPPDATA%\Programs\Riffover` and updates itself: when a newer build is out, the main menu shows **UPDATE**.
- **Riffover-windows-portable.zip**: unzip and run. It tells you when there's a newer build but doesn't install it.
- **Riffover-macos.zip**: the app for macOS 11 or newer (Apple silicon and Intel). Right-click it and choose Open the first time.
- **Riffover-linux-x86_64.tar.gz**: extract and run `Riffover/Riffover.x86_64`.

Riffover's stage runs on ordinary laptop graphics: on the LOW preset it holds 60 fps at 1080p on Intel UHD-class integrated graphics, and GRAPHICS starts on AUTO, which picks a preset for your PC. Timing never depends on the frame rate. The measured numbers and every setting are in [Graphics and requirements](docs/graphics.md).

They're not signed by a developer and untested by hand, so expect SmartScreen to warn you (More info, then Run anyway), macOS to ask before opening it, and bugs. Learned songs, scores and settings live in your user folder (`%APPDATA%\Riffover`, `~/Library/Application Support/Riffover`, `~/.local/share/Riffover`) and survive updates and uninstalls. The update check is one request to GitHub for the release's `latest.json`, at launch and every four hours; nothing is sent.

## Repo layout

```
game/            Godot 4 (.NET / C#) game
  src/Bridge/    Media bridge: picks a media session, reads it, sends play/pause/skip (Windows SMTC); the in-game player for downloaded songs
  src/Catalog/   The free song catalog: fetch, download (SHA-256 checked), install, decode for charting
  src/Audio/     Learn-pass audio capture (per-app WASAPI loopback), crowd audio, placeholder sounds
  src/Charts/    Chart model, track keys, song library, the learn pass (Charts/Learn: audio -> chart), community chart import (Charts/Import)
  src/Game/      Song clock, input (keyboard + guitar), judging/scoring, settings, scores
  src/Stage/     The 3D stage (highway, gems, crowd, band, lights)
  src/Online/    Accounts: sign-in with a code, replays and their background upload
  src/UI/        HUD and menus
  src/Update/    Build info and the dev-build updater
  src/Main*.cs   The show runner (state machine), menus, part select, Explore, downloaded songs, HUD model
  tests/         xUnit tests: chart loading, the charter (with golden listening results), Surge, session helpers
tools/installer/ Inno Setup script for RiffoverSetup.exe
tools/eval/      Scores the charter against hand-made charts (see tools/eval/README.md)
tools/catalog/   The free song catalog on cdn.riffover.com and its publish script
tools/chartexport/ Converts songs between notes.chart, notes.mid and .sng with the game's own readers and exporter
web/             Marketing site (Next.js App Router), deploys to Vercel
docs/            Guides and reference (also published at riffover.com/docs)
```

## Prerequisites

| Tool | Version | Notes |
| --- | --- | --- |
| Windows, macOS or Linux | Windows 10 (2004+) or 11; macOS 11+; Linux x86_64 | The media bridge and audio capture are Windows-only for now (`game/src/Platform/Capabilities.cs`); the game builds and runs everywhere |
| Music playing on your PC | | Any app that shows up in Windows' media controls with a song position |
| [Godot .NET](https://godotengine.org/download) | **4.7.x** | Must be the **.NET** build. See [Godot version](#godot-version) |
| [.NET SDK](https://dotnet.microsoft.com/download/dotnet/11.0) | 11.0 | `winget install Microsoft.DotNet.SDK.11` |
| [Python](https://www.python.org/downloads/) | 3.x | Optional: only to publish the song catalog (`tools/catalog`) |
| [VS Code](https://code.visualstudio.com/) | | Optional, but the repo is set up for it |

## Getting it running

### 1. Clone and build

```powershell
git clone https://github.com/flagon-io/riffover
cd riffover
dotnet build game/Riffover.csproj
dotnet test game/tests/Riffover.Tests
```

The game charts songs itself, in C# (`game/src/Charts/Learn/`). That code is the one and only charter: improve it there, and measure it against hand-made charts with [`tools/eval`](tools/eval/README.md).

### 2. Open in VS Code

```powershell
code .
```

Install the recommended extensions when prompted (C#, C# Dev Kit, godot-tools).

To launch the game from VS Code, point the `GODOT4` environment variable at your Godot .NET executable, then restart VS Code so it picks it up:

```powershell
setx GODOT4 "C:\Tools\Godot\Godot_v4.7.2-stable_mono_win64.exe"
```

Then:

- **F5 → "Play (Godot .NET)"** builds the C# project and runs the game with the debugger attached. Breakpoints work.
- **"Open Godot editor"** opens the project in the editor.
- **Ctrl+Shift+B** runs `dotnet build` only.

### 3. Or open it in the Godot editor

Run Godot (.NET), click **Import**, select `game/project.godot`, then press **Build** (hammer icon, top right) and **Run** (F5).

### 4. Play

The main menu has three modes: **PLAY** (your setlist: songs Riffover knows, charted, downloaded or imported), **EXPLORE** (charts other people made) and **STUDIO** (charts for songs it doesn't know yet, starting with AUTO CHART). Only STUDIO shows what your music app is playing. In STUDIO, **CREATE** shows what's playing and nothing listens until you choose **AUTO CHART**; when it's done you can **PLAY IT** or **AUTO CHART AGAIN**. Charting a song again makes a new version and keeps the old one: **YOUR CHARTS** lists every version of each song, so you can pick the one PLAY uses, delete the ones you don't need, and see the space they take. Scores are kept per version, and a song's best says which version it was on. **RECORD** (on CREATE, and RECORD OVER IT on a song's pages) riffs over a song from the top and writes down everything you play: strums, chords, holds, hammer-ons and pull-offs, or every drum hit. Nothing is judged; what you play rises up the highway behind the strike line, and a song's own chart can scroll by as a guide. Each take opens the TAKE page: **SAVE AS A VERSION** (Expert as you played it, Hard, Medium and Easy made from it, notes lined up to the beat only if you ask), **TRY AGAIN**, and every take of the sitting to pick from. **EDIT IT** (on a song's pages, or EDIT A CHART in STUDIO) opens the chart editor on the highway: the strike line is the cursor, Up and Down (or the strum bar) step along the beat grid at the snap, the frets (A S D F G) toggle gems, Shift+Up/Down sets a sustain, H makes a hammer-on, O an open note, Space plays the song from there, T tests from the cursor, and Ctrl+Z undoes. It edits the chart, never the music: songs with their own audio play it, and anything else plays in your music app, which the editor seeks and pauses. Saving keeps the edit as a version, with Hard, Medium and Easy kept or made from your Expert. Marked COMING SOON: publishing a version to EXPLORE when you're signed in.

1. Start a song in your music app, open Riffover and choose **STUDIO**. It shows the song, with the app's name, under **Now playing**.
2. Choose **LEARN**. Riffover rewinds the song to the top and listens to it once; let it play to the end without pausing. A few seconds later it's in your setlist, charted for guitar and drums on all four difficulties, and you're back on the main menu. A cancelled or failed learn returns to STUDIO with the reason.
3. Choose **PLAY**: the setlist opens on the song that's playing now. Pick it, then your part: an instrument (guitar, bass or drums; vocals are coming), then a difficulty. Your last pick is offered first. Riffover pauses the app, rewinds the song to the top, the count-in clicks, and the song resumes with notes on the highway.
4. After the song, **PLAY AGAIN** keeps your part and **CHANGE PART** picks another. If your hits ran consistently early or late, **FIX MY TIMING** adjusts the audio offset to match. Songs charted by an older version of the charter are marked in the setlist: **AUTO CHART AGAIN** (or `F5`) charts them again, keeping your scores.

**Explore:** **EXPLORE** opens on rows (New, Free songs, Hand-made, Generated, by instrument) from your sources: Riffover's own listings at `api.riffover.com/explore`, plus any [source](docs/search-protocol.md) you add in Settings → EXPLORE SOURCES (or press `F4` in EXPLORE) or with a `riffover://add-source?url=…` link. Typing searches every source at once, with suggestions after two letters; `Tab` (orange) filters to songs with music, charts only, Creative Commons, guitar or drums. Each result shows its source and license, and the same song from several sources appears once (`F5` picks the source). When a song playing in your music app isn't in your setlist and a source has a chart for that exact recording, STUDIO's CREATE page shows **GET CHART** next to AUTO CHART. Explore never connects to local or private addresses, so a source can't reach devices on your network; that also blocks a proxy on your local network (office networks, VPN tools). If Explore can't reach anything there, turn on **Settings → EXPLORE SOURCES → LOCAL PROXY** to let it use the system proxy; source links pointing at local addresses stay blocked. Catalog downloads, updates and accounts aren't affected.

**Free songs:** the **Free songs** row and the **CATALOG** tab list free, openly licensed songs with hand-made charts. `Enter` downloads one (a few MB); once it's done it's in your setlist, and picking it plays it in Riffover's own player, no music app involved.

**Ratings:** finish a run of a chart from Riffover's own listings, signed in, and the results screen offers **▲ GOOD CHART** and **▼ BAD CHART** (press again to take it back). The vote goes up after your run has uploaded, and waits if you're offline. EXPLORE shows each listing's rating (`94% ▲ · 210`), and GET CHART lists a song's charts best rated first, ranked so that a couple of votes can't beat hundreds.

**On this PC:** EXPLORE's **ON THIS PC** tab lists everything Riffover keeps (free songs, downloads from your sources, songs you charted with all their versions), biggest first, with what each takes on disk and the total. EXPLORE is for finding and managing songs, so `Enter` (Green, or clicking the selected row) opens a song's buttons rather than playing it: ◀▶ to choose **PLAY**, **VERSIONS** or **DELETE** (press twice), `Enter` to press one, `Esc` (Red) back to the list. `Del` (Select) deletes from the list too; the footer only offers Delete when the selected item can be deleted. Songs in your own songs folders are never deleted from Riffover. The guitar stem drops out while you miss. `F5` swaps its hand-made chart for one Riffover's charter makes from the song's audio (and back), `Delete` twice removes it. Each song's credit line and license are on its listing and on the intro and results screens.

**Open in Riffover:** every listing at [riffover.com/explore](https://www.riffover.com/explore) has an **Open in Riffover** button (`riffover://song/<id>` or `riffover://community/<id>`). It opens the song in EXPLORE, or starts Riffover first, and asks before downloading anything. The installer registers the link type; a running copy takes links from new ones and comes to the front.

By default Riffover follows whatever session Windows considers current. To stick to one app, set **Settings → Music app** to it; if that app isn't open, the main menu and STUDIO offer **USE ANY APP**. If an app doesn't report a usable song position (common with browser players), Riffover says so and won't learn or play from it.

## Controls

Menus work with the mouse, the keyboard or a guitar.

| Action | Keyboard | Guitar |
| --- | --- | --- |
| Frets | `A` `S` `D` `F` `G` | Green, red, yellow, blue, orange |
| Strum | `Enter` / `Space` / `↑` / `↓` | Strum bar |
| Drums: pads / kick | `D` `F` `J` `K` / `Space` | A drum kit's pads / kick pedal |
| Surge | `Shift` | Tilt the neck up, or Select |
| Whammy (Surge sustains) | | Whammy bar |
| Menu: move / select / back | `↑` `↓` / `Enter` / `Esc` | Strum / green / red |
| Part select: instrument | `◀` `▶` | Strum or yellow / blue |
| Setlist: search / sort / re-learn / forget | Type / `Tab` / `F5` / `Delete` twice | — / orange / Start / Select |
| Explore: search / row / filter / source / scroll | Type / `◀` `▶` / `Tab` / `F5` / mouse wheel | — / yellow, blue / orange / Start / strum |
| Free songs: download or play / switch chart / delete | `Enter` / `F5` / `Delete` twice | Green / Start / Select |
| Bind a guitar | `B` (main menu), or Settings → Bind guitar | Follow the prompts |
| Audio offset | `[` / `]` (hold `Shift` for ±25ms) | |
| Pause | `Esc` | Start |
| Local players: join / leave (part select) | `Enter` / `Esc` (when player 1 is on a guitar) | Green or Start / red, on another guitar |
| Paused: DIFFICULTY down / up | `◀` / `▶` | Yellow / Blue |
| Fullscreen / debug line | `F11` / `F3` | |

By default the keyboard uses **tap mode**: pressing the right fret as the note crosses the line counts as a hit (switch in Settings). Guitars always need a strum, with Guitar Hero rules: hold the note's fret and nothing higher (holding lower frets is fine).

The menus show a controller pill: what's connected (`NO CONTROLLER · KEYBOARD READY` when nothing is), lit up while it's sending input, so you can tell a guitar that's connected from one that's working. Plugging in or pulling out a controller shows a toast.

Guitar defaults match Xbox 360 guitars (XInput). Xbox One and Series guitars (tested: PDP Riffmaster, Xbox & PC edition, through its dongle) are read through Windows.Gaming.Input with no setup, and their tilt and whammy through GameInput. Windows only sends those to the focused window, so click into the game first. For anything else, bind each fret plus strum. Axis-based strum bars and frets work too.

**Local multiplayer:** up to four players on one PC. Another guitar (or the keyboard, when player 1 is on a guitar) joins on part select with Green, Start or `Enter`, as the next free player. Each player picks any part and plays it on their own highway, side by side, with their own score, streak, Surge and crowd meter; each controller then plays only its own player. A player leaves with red or `Esc` on their controller, or everyone but player 1 by going back to the main menu; only player 1's score goes to the account, the others' stay on this PC. Settings → LOCAL PLAYERS turns joining off. With one player, every controller plays as player 1. Paused, DIFFICULTY switches a player's difficulty mid-song; that run isn't saved or uploaded.

**Drums** are a tap part: every pad press is a hit, no strum, no sustains. **Drum kits** (untested on real kits so far): USB-MIDI kits are opened at startup and on the main menu (Settings → DRUM KITS looks again), and their General MIDI notes map to the kick and four pads (kick; snare red; hi-hat and high tom yellow; ride and mid tom blue; crashes and floor tom green), with a 25 ms debounce per pad. Joypad drum kits (those that call themselves drums, like the Rock Band and Guitar Hero kits for Xbox 360) play with the pedal on the left bumper and pads on B, Y, X and A. Settings → BIND DRUMS remaps either kind by hitting each drum. A kit starts part select on drums, can play any part, and drives menus with green (pick), red (back), and yellow and blue (up and down).

**Surge:** some phrases glow blue. Hit every note in one to charge a quarter of the meter (the whammy on their sustains adds more). With half a meter or more, tilt up, press Select or `Shift` to double your multiplier until it drains.

## How it works

```mermaid
flowchart LR
    App["Music app"]
    Bridge["WindowsMediaBridge"]
    Main["Main (state machine)"]
    Clock["SongClock: smoothed position"]
    Judge["Judge: hit windows, score"]
    Stage["StageScene: rendering"]
    Crowd["Crowd: audience, count-in"]
    Rec["WasapiLoopbackRecorder: in memory"]
    Gen["ChartGenerator (C#)"]
    Chart[("song folder in user://charts: song.ini + notes.mid")]

    App <-->|"SMTC: now playing, play / pause / skip / seek"| Bridge
    Bridge -->|snapshots| Main
    Main --> Clock
    Main --> Judge
    Main --> Stage
    Main --> Crowd
    App -->|"app audio, WASAPI process loopback"| Rec
    Rec --> Gen
    Gen -->|"audio discarded"| Chart
    Chart --> Main
```

- **Media bridge:** picks one media session: the app the game is locked onto mid-song, else the app pinned in Settings, else Windows' current session, else the first playing session, else any. It flags sessions whose timeline can't be followed (no length, or a position that doesn't move) and asks Windows what each app is called (a packaged app's display name, or an exe's product name).
- **Learn pass:** choosing LEARN rewinds the song and starts `WasapiLoopbackRecorder`, which captures only the now-playing app's process tree into memory (falling back to the whole system mix if that fails). When the song ends, `LearnRunner` hands the audio to `ChartGenerator`, the charter: beat tracking, onset detection and contour-based lane assignment for guitar, plus `DrumCharter` (kick, snare, hi-hat, tom and cymbal hits from band-filtered energy) for drums, all four difficulties in a second or two. The chart records which charter version and game build made it, so older charts can be offered a re-learn. Nothing but the chart is written to disk.
- **Play pass:** choosing PLAY pauses the app through SMTC, reads the paused position, plays the crowd and a four-beat count-in at the song's tempo, then sends play, early by the app's start delay (`PlayLatencyMs`, adjustable per app). The song clock runs before the app resumes, so notes are already scrolling during the count-in.
- **Sync:** SMTC reports "position P as of time T", and only occasionally. `SongClock` runs a local monotonic clock and slews toward each fresh reading, snapping only on big jumps. `AudioOffsetMs` handles output latency (Bluetooth and so on).
- **Free songs:** `SongCatalog` reads `catalog.json` from cdn.riffover.com (the last good copy is kept for offline use) and downloads a song's files into `user://songs/<id>/`, checking each against its listed size and SHA-256. Its `chart.mid` becomes a normal library chart (`MidiChart`). Playing it switches the media bridge to `LocalAudioBridge`, which plays the backing track and guitar stem in sync inside Godot and reports position like a music app would.
- **Imported charts:** `ImportScanner` finds community song folders and `.sng` files under the songs folders in Settings and reads their `notes.chart` / `notes.mid` where they are, never copying or changing them: `user://imported/` keeps only an index of what the setlist shows (only what changed since the last scan is read again). With **SONG AUDIO** set to the song's own audio, its stems play from the folder too; otherwise you play along to your music app. They show on the setlist next to learned songs, which are saved as song folders too (`song.ini` + `notes.mid`).
- **Songs, not apps:** charts and scores are keyed by normalized artist + title + length, so a song learned from one app plays from another.

Data lives in `%APPDATA%\Riffover\` on Windows, `~/Library/Application Support/Riffover/` on macOS and `~/.local/share/Riffover/` on Linux (Godot's `user://`, set by `config/use_custom_user_dir`) (`charts\` for your song folders, `imported\` for the index of your songs folders, `songs\` for downloaded songs, `catalog\`, `settings.json`, `scores.json`). Learn audio stays in memory while a song is being charted and is thrown away once the chart is built.

Details, including updates and controller detection: [docs/architecture.md](docs/architecture.md) and [docs/chart-format.md](docs/chart-format.md). The site's REST API, including the Explore source at `api.riffover.com/explore`, is described in [docs/api.md](docs/api.md).

## First-run checklist

These are the parts most likely to need adjustment the first time this runs against real hardware or a new music app:

1. **The bridge sees your app.** Press `F3`: the debug line should say `Windows media controls` with no error and show the app id. If nothing shows up, play something once so the app registers a media session.
2. **Pause, skip and play work.** The app must honor `TryPauseAsync` / `TryPlayAsync`. Seek is optional: if it's unsupported or ignored, restarting falls back to Previous (and Next, if Previous went back a track).
3. **The WinRT projection loads inside Godot.** The `.csproj` targets `net11.0-windows10.0.19041.0` on Windows. If the editor complains about `Microsoft.Windows.SDK.NET` or `WinRT.Runtime`, check that both DLLs end up in `game/.godot/mono/temp/bin/Debug/`.
4. **Timing.** Expect to tune the audio offset with `[` `]` and the app's start delay in Settings once. The debug line shows SMTC position, clock position and the last drift correction.
5. **Charts look right.** If chart building fails, the Godot output panel shows why. To debug the chart generator on a real song, set the dev flag `"keepRecordings": true` in `settings.json` (it isn't in the settings menu): each pass's audio is also saved to `%TEMP%\Riffover\recordings\`. To measure a charter change, use [`tools/eval`](tools/eval/README.md) on songs with hand-made charts.

## Godot version

`game/Riffover.csproj` pins `Godot.NET.Sdk/4.7.2`. The SDK version has to match your editor's version exactly. If you're on a different 4.x .NET build, edit that line to match. The game targets .NET 11 (`net11.0`), which Godot 4.7+ loads fine: the engine uses whatever runtime the project's build asks for.

## License

The code is [MIT](LICENSE). The Riffover name, logo and brand art are not covered by the license: forks and modified builds need their own name and logo. See [TRADEMARKS.md](TRADEMARKS.md). The bundled fonts in `game/assets/fonts/` (Anton, Instrument Sans, Geist Mono) are under the SIL Open Font License; each has its `OFL-*.txt` next to it.

## Website

The marketing site is a standard Next.js App Router app in `web/`.

```bash
cd web
npm install
npm run dev     # http://localhost:3000
npm run lint
npm run build
```

- Copy (features, steps, FAQ, requirements) lives in `web/lib/content.ts`, the changelog in `web/lib/changelog.ts`, and the shop's gear list in `web/lib/shop.ts`.
- The download page reads the newest development build's `latest.json` from GitHub (`web/lib/builds.ts`, cached for a minute), so new builds show up without a deploy. Until a build exists it shows "builds on the way".
- **Support:** the download is free. Under it, the download page (and Settings → Support and badges) take an optional tip ($10 suggested) through Stripe Checkout; it unlocks nothing in the game and earns a SUPPORTER badge. With no `STRIPE_SECRET_KEY` the page offers the free download only. The amounts live in `web/lib/support.ts`; setup, including the webhook, is in [docs/payments.md](docs/payments.md).
- The hero and gameplay scenes are a real-time three.js stage in `web/components/stage/`. It loads after the page is interactive, pauses when it's offscreen, and shows a single still frame for visitors who prefer reduced motion.

**Deploys:** the site's Vercel project (team `flagon`) builds `web/` on every push. Pushes to `main` go to production at [www.riffover.com](https://www.riffover.com) (the bare riffover.com and the riftover.com typo domain redirect there; the typo redirect is a Cloudflare rule, not Vercel); other branches get preview URLs, which sit behind Vercel Authentication. DNS is in Cloudflare: keep the records pointing at Vercel DNS-only (grey cloud) so Vercel can issue and renew the certificate.

## CI

`.github/workflows/ci.yml` runs on pushes to `main` and on pull requests:

- **game:** `dotnet build` and the xUnit tests on Windows, and again on Linux (no `WINDOWS` symbol, a case-sensitive file system), both with `-warnaserror`. Godot's SDK restores from NuGet, so the C# compiles without the editor. The tests chart synthesized songs and check the charter's tempo, beats and onset envelope against golden results in `game/tests/Riffover.Tests/Learn/Golden/`. CI also builds `tools/eval`.
- **web:** `npm ci`, ESLint, then `next build`.

`.github/workflows/dev-build.yml` cuts a dev build, only when started by hand (Actions → Dev build → Run workflow, or `gh workflow run dev-build.yml -f notes="what changed"`):

1. Stamps one version, build number (the run number), commit and time for every platform.
2. On `windows-latest`, `macos-latest` and `ubuntu-latest`: downloads Godot .NET and that OS's export templates (cached), writes `game/build_info.json` so the game knows which build it is, and exports with the `Windows Desktop`, `macOS` or `Linux` preset in `game/export_presets.cfg`. Windows also runs the tests and packages a portable zip and an Inno Setup installer (`tools/installer/riffover.iss`); macOS signs the universal app ad hoc (no Apple account, not notarized) and zips it; Linux tars the x86_64 build with its executable bit.
3. A publish job writes `latest.json`: build number, Windows' `installer` and `portable` (where the game's updater reads them), and `downloads`, one entry per file with its `platform` (`windows`, `macos`, `linux`), `kind` (`installer`, `portable`, `app`), name, URL, size and SHA-256. The site reads it through `web/lib/builds.ts`.
4. Updates the `dev` pre-release in place: new title and notes, then every file, then `latest.json` last, so it never points at a file that's still uploading. The links stay the same from build to build. The `dev` release and tag were created once by hand; the workflow fails if they're missing. With `-f publish=false` it skips this step: a dry run that keeps the files as workflow artifacts.

## Roadmap

- [ ] First real-hardware runs: tune timing defaults and verify SMTC behavior across music apps (desktop players and browsers)
- [ ] Capture only the now-playing app's process (per-process WASAPI loopback), so other apps can't pollute the learn audio. Implemented; needs testing with more apps, especially Store apps
- [ ] Use the stored onset envelope to cross-correlate live audio and lock sync without trusting SMTC
- [ ] Better notes: Basic Pitch for transcription, Demucs to isolate guitar
- [x] Surge (the power-up), tilt and whammy on Xbox One/Series guitars
- [x] Drums: charted from the mix, playable on the keyboard
- [x] Drum kit controllers (USB-MIDI and Xbox 360-style kits; untested on real kits)
- [ ] Vocals (microphone, scored on pitch)
- [x] Free songs: download freely licensed songs with hand-made charts in-game, and play them without a music app
- [x] Explore across sources: Riffover's listings plus any source you add, searched together, with GET CHART for the song that's playing
- [x] Shared charts on Explore: share and download reviewed charts for songs you play in your own app (chart-only uploads carry no audio)
- [x] Online: optional accounts, game sign-in with a code, verified scores from re-judged replays, leaderboards, profiles and friends
- [ ] Multiplayer (the game is built around per-player slots for this)
- [ ] Results screen with per-section accuracy
- [x] macOS and Linux builds: everything but following the music app (STUDIO's CREATE shows as coming soon there)
- [ ] macOS bridge (the system now-playing info, plus ScreenCaptureKit to capture the now-playing app's audio), Linux (MPRIS for any player, plus a PipeWire monitor); each turns on in `game/src/Platform/Capabilities.cs`
- [ ] `riffover://` links on macOS (CFBundleURLTypes in the app's Info.plist, and taking the link from the open-URL event)
- [ ] Signed and notarized macOS builds
- [x] Packaged dev builds: an installer that updates itself from the main menu, plus a portable zip (no Python needed)
- [ ] Signed builds and a stable release channel
- [x] Real crowd samples in `game/assets/audio/` (murmur, cheers, roar, applause; freely licensed, credited in `game/assets/audio/CREDITS.txt`)
- [ ] Real count-in sticks and a groan for misses in `game/assets/audio/` (still procedural placeholders)
