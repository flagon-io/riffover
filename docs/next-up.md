# Next up

Where Riffover's development stands and what comes next, in order, so work can pick up from here. This doc stays in the repository and isn't published on the site. Update it when something here is done or the order changes.

Last updated 2027-01-02, with dev build #48.

## Where things stand

- **Dev builds.** Pre-alpha builds for Windows, macOS and Linux come from the [Dev build workflow](../.github/workflows/dev-build.yml) (see [Development](development.md)). The latest is build #48 (2027-01-02; #22 brought STUDIO to macOS and Linux, #20 was the macOS drum-kit fix); #14–17, #29, #30, #34–39, #41, #42 and #44 were dry runs or failed attempts, so they were never published. Builds have online rooms, invites, head to head and joining a song under way, the in-game update prompt (BUILD #N IS OUT, with the build's notes) and the old-build notices (riffover.com tells builds older than `RIFFOVER_GAME_MIN_BUILD` which build to get to; see [REST API](api.md#old-game-builds)). Builds are unsigned: Windows SmartScreen warns about them.
- **Room relay.** Live on Cloudflare at `wss://rooms.riffover.com/rooms`. Deploys by itself when a push to `main` changes `services/rooms`, once its tests pass ([Deploy room relay](../.github/workflows/deploy-rooms.yml); see [its README](../services/rooms/README.md)). Last deployed 2026-12-09 by that workflow, with eight PCs to a room. The workflow's `CLOUDFLARE_API_TOKEN` secret is a token scoped to the relay's Cloudflare account and the riffover.com zone.
- **Multiplayer in build #18.** New since build #13:
  - PLAY opens the band lobby: up to four players on one PC.
  - Rooms hold eight PCs, and the host's PC grants the four places.
  - The other PCs watch and can swap in (WATCH INSTEAD and PLAY).
  - Rooms on this network need no account and no internet, work over IPv4 and IPv6, can be rejoined after a crash (REJOIN), and tell a host who's been alone for 20 seconds what to check (same network, the firewall).
  - The stage makes room for a full band: bigger highways, a closer camera, and the crowd kept off the outer tracks.
  - Other PCs' highways are slightly faded and tinted (blue online, green on this network), and each player's name says where they are (THIS PC, ONLINE · NAME, ON THIS NETWORK · NAME).
  - The host removes a PC from the room's page (REMOVE A PC).

  Checked on one PC with four game windows in one room on this network, and again through the relay (the Node host, with 120 ms of simulated round trip and 30 ms of jitter on every window), using the dev flags in [Development](development.md) (`--bot`, `--guests`, `--watch`, `--start-when`). The host had two players, two windows had one each, and the fourth watched. The song started in every window, every window scored all four players, and the watching window followed along.
- **Build #19.** One PLAY on the main menu: its page is the band (PICK A SONG, guests) with a PLAY ONLINE row that opens the room rows beside the same band (the main menu's PLAY ONLINE opened the same page, so it's gone). Settings → TIMING & SYNC has RESET OFFSETS (the arrows step 5 ms, so an offset CALIBRATE set to +1 ms couldn't get back to 0). Sign-in no longer refreshes twice when two background checks find the token stale together, which cancelled the first refresh's token and got a 401 (Sentry RIFFOVER-GAME-1). The website keeps the stage's poster when a phone can't make a WebGL context, no longer crashes when the database drops an idle connection, and lets a supporter type any amount up to $5,000.
- **Build #21.** A room outlives its host: when the host leaves, or its game closes and isn't back within 30 seconds, the room passes to the first signed-in PC that joined, the song under way plays on, and everyone is told who hosts now. The host can hand it over with MAKE HOST on the room's page. Only a room with nobody signed in left to take over closes, and rooms on this network still end with their host's game.
- **Build #22.** STUDIO on macOS and Linux: AUTO CHART, playing along with your music app, MUSIC APP, START DELAY and SONG AUDIO work there. Linux follows MPRIS players over D-Bus and hears them through libpulse (PulseAudio or PipeWire); checked in a container on both sound servers with a real player. macOS asks scriptable players with Apple events (a JavaScript for Automation monitor) and hears them with a ScreenCaptureKit helper (`tools/macos-listen`, macOS 13+); CI builds the helper and runs the monitor on a Mac, but nobody has played it on a Mac yet (see 1).
- **Build #23.** Songlists played as a room: PLAY A SONGLIST on the room's page, song after song, parts kept, each song after the first starting by itself ([design](online-multiplayer.md#songlists)). Checked live with three copies on the local relay.
- **Build #28** (2026-12-25). First-time setup (screen, controller test, calibration), calibration that waits for START, Settings → DISPLAY with a monitor choice, settings regrouped, REPORT A PROBLEM, and one guitar that shows up as two devices joining once. Still to try with people: two old USB guitars on one PC, a TV as the screen, and whether first-time players finish calibration on their own.
- **Build #48** (2027-01-02). [Started from Steam](architecture.md#started-from-steam-gamesrcmainsteamcs-gamesrcplatformsteamcs), Xbox One guitars are read again and the overlay pauses the song; the menus are quiet except for the song being looked at. Still to try: a real guitar and the overlay, in a game Steam started.
- **Build #47** (2026-12-31). [Usage counts](../services/usage/README.md) with no ID and a switch to turn them off. Checked in the published Windows build: opening it and playing a song to the end were both counted, and with every server hanging a new profile still started, played a song and kept its score.
- **Build #46** (2026-12-29). Idle games and signed-out visitors stop waking the database.
- **Build #45** (2026-12-29). The same for a crash on a background thread; the crash check now tries one on macOS.
- **Build #43** (2026-12-29). On Apple silicon, a crash in the engine closes the game and is reported, instead of hanging it (`MacTraps.cs`).
- **Build #40** (2026-12-28). Crash reports without the player's username, folders or memory, checked on every build (`tools/crash-check`).
- **Build #33** (2026-12-27). A loading screen, with the game built and the stage's shaders compiled a piece at a time behind it, for the first-start freeze on an Intel Mac (Sentry RIFFOVER-GAME-5). Still to try: a first start on an Intel Mac; close the Sentry issue once one goes through without a report.
- **Build #32** (2026-12-26). Updating shows its progress the whole way, and WHAT'S NEW is a popover. Still to try: a real update from #32 to the build after it, the first to use the new screen.
- **Build #31** (2026-12-26). `game/patch_notes.json` has the whole list, in players' words. The big parts:
  - TOUR (alone, a band on one PC, or a room), five venues, and highway designs to earn.
  - Menu music, song previews, goals on every song, THIS WEEK'S SONG, album art, and SORT SONGS.
  - LEARN TO PLAY, a forgiving Easy, bigger small text, and the Mobile renderer (the same picture for about half the GPU time or less, see [graphics](graphics.md)).
  - Each player's own highway (speed, left-handed, colors, shapes), MODIFIERS, FREESTYLE SOLOS, races, watching runs back, MY TIMING and HIT FEEL.
  - PLAYERS on the pause menu (join or leave mid-song), and instruments for PlayStation 3, Wii and Santroller.
  - AUTO CHART writes bass, and patch notes show in the game and on the site.

  Still to try with people:
  - The tutorial, sorting and HIT FEEL on a real guitar, and the tutorial on a real drum kit.
  - The PlayStation 3, Wii and Santroller instruments: they're mapped from their published layouts, and none has been plugged in.
  - Reading the menus from a couch, and how often newcomers fail on Medium and up.
  - How the tour is balanced, and a tour in a room of real people, including the host leaving in the middle of it.
  - How freestyle solos and previews sound.
- **Each build is played before it's published.** The dev-build workflow runs every exported build (Windows, macOS, Linux) headless with `--smoke-play=20`: the game writes a song of its own, seats two players (the second on a guitar that shows up as two devices, which must join once) and plays 20 seconds with a bot hitting every note, then works the pause menu with a gamepad's buttons (DIFFICULTY and its dialog), resumes at the new difficulty and stops playing. After that it plays the tutorial's first lesson and leaves. The build is only published if both players scored, every press did what it should, and the song failed (`game/src/Main.Smoke.cs`). It caught a Linux crash before build #18: opening MIDI drum kits with Godot's Dummy audio driver (no working sound) crashed at startup, so the game now skips MIDI there.
- **Tests.** CI runs every suite on each push to `main`: the game (C#, Windows and Linux), the website, the room relay (both hosts), the song server, and accessibility. All pass.
- **AUTO CHART.** Measured with [`tools/eval`](../tools/eval/README.md) against 84 hand-charted songs: guitar F1 0.625, bass F1 0.625, drum F1 0.672 (kick 0.317, snare 0.414). The README's later sections record what was tried and why it was kept or dropped.

## 1. Play a dev build online, with people

Rooms, invites, head to head and the update prompt are tested in code (unit tests, and the relay over real sockets), but no build has been played online by people on different networks. This is the largest risk left for the release candidate. Play it on at least two PCs on different networks, ideally three or four, with one PC still on the previous build.

- [ ] **Update prompt.** A PC on the previous build sees WHAT'S NEW with the new build's notes on the main menu, once. UPDATE NOW shows the download, the check and the installer starting, with something on screen the whole way (updating from #32 or later), then restarts, and the notes show once more on the new build; NOT NOW leaves it until the next build.
- [ ] **Open and join.** A signed-in player opens a room. A guest (not signed in) joins with the code. A wrong code says so.
- [ ] **Invites.** INVITE TO MY ROOM from a friend's page, INVITE A FRIEND from the room. The friend gets JOIN SAM'S ROOM? in the menus, and NOT NOW dismisses it.
- [ ] **A song together.** The host picks, everyone chooses a part, READY, and the host starts the song with START THE SONG. Check that everyone starts together, that the other players' notes and scores show, and the results.
- [ ] **Head to head.** MODE on the room's page. Results rank the players and name the winner, and ties share a place.
- [ ] **Different charts.** A player with a different chart for the song is told and asked whether to get the host's, and the room sends it.
- [ ] **Joining late.** A PC on another page when the song starts gets JOIN THE SONG and comes in where the song is.
- [ ] **Crash and rejoin.** Kill the game mid-song on one PC and reopen it. It comes back to the room, including when others on the same network have just mistyped codes.
- [ ] **Leaving.** LEAVE ROOM, a removed PC, and the host leaving: the room passes to the first signed-in PC and says so, or closes and says why when only guests are left. MAKE HOST hands it over. Kill the host's game mid-song: after 30 seconds the next host takes over, the song plays on, and RESUME still works.
- [ ] **Two on one PC, two elsewhere.** Two players join the band on one PC (PLAY, then Green on the second guitar), take it online (PLAY ONLINE on the same page), and two more PCs join: all four play one song, every PC shows the same four.
- [ ] **Watching and swapping.** Six PCs in one room: the fifth and sixth watch (WATCHING: under the places), see the song's highways, and Esc only takes them back to the room. WATCH INSTEAD on a player's PC, then PLAY on a watcher's: the place moves. A watching host starts a song from the room's page.
- [ ] **Rooms on this network.** Two or three PCs on one home network with the internet unplugged: OPEN A ROOM ON THIS NETWORK, the others see JOIN …'S ROOM, and a song plays together. Note whether Windows asked about the firewall, what happens if it's declined, and whether the host's notice after 20 seconds alone helps.
- [ ] **A full band on real screens.** Four highways at 16:9, 16:10 (Steam Deck), ultrawide and a portrait window: every highway, its meters and its callouts fit, and nobody in the crowd stands on a highway. Also one player per PC with three or four in the room (the wide view, with the other PCs' highways faded at the sides). The other PCs' highways should read as someone else's (faded and tinted, blue online, green on this network) without being hard to follow.
- [ ] **Real controllers in the band lobby.** Two guitars, a drum kit and a controller on one PC: each joins with Green or Start, a guest leaves with Red or Esc on their own device, and a guest's device can't steer the menus. So far only stand-in devices have been tried. A playtester's two USB guitars each joined as two players (one guitar seen as two devices); `DeviceTwins` should fix it, but it needs trying on those guitars. The log's `[devices]` lines say what each one is.
- [ ] **Bad networks.** A slow or lossy connection (a phone hotspot). Note what timing feels like.
- [ ] **Offline.** With no network, everything but online play works as before ([Riffover keeps working without us](works-without-riffover.md)).
- [ ] **A songlist as a room.** PLAY A SONGLIST: the first song opens part select everywhere; after it, the results count down 15 seconds, the next song opens with everyone ready on their part, and it starts by itself. A guest backs out of READY to change part. NEXT, STOP THE LIST, a guest missing one of the songs, and the host leaving mid-list (the new host's room page offers CONTINUE).
- [ ] **Harmonies across PCs.** Two or three singers, each on their own PC with a microphone, on a song with harmonies: each starts on a different line, a shared one shows TAKEN, the stage shows the others' lines in their colour with their name, and results name each line. Note whether singing against the other singers' lines is readable.
- [ ] **Links on a Mac** (pre-release feedback). Open in Riffover on riffover.com opens the game, both when it's closed and when it's running (the running one comes to the front with the link).
- [ ] **STUDIO on a Mac** (pre-release feedback: we have no Mac). In STUDIO, macOS asks to let Riffover control the player; OK, and CREATE shows the song. AUTO CHART asks for Screen & System Audio Recording; after allowing it and reopening Riffover, a song charts. PLAY IT pauses, rewinds and plays along. Try the system's own player and a third-party desktop player; macOS 12 says AUTO CHART needs 13.
- [ ] **STUDIO on Linux** (pre-release feedback). A desktop player and a browser tab on GNOME or KDE, PipeWire and PulseAudio: CREATE shows the song, AUTO CHART charts it hearing only the player, PLAY IT plays along. A Flatpak player too (its stream may not carry its process id; the name match should find it).

File what breaks as GitHub issues, with the build number and each PC's log (Godot's `user://logs/godot.log`, in the game's user folder).

## 2. AUTO CHART: keep improving it

This one stays open. [AUTO CHART: where it stands and what to do next](auto-chart.md) has the scoreboard, the open problems in order, what's been tried and how to run a round. Start with what players say about build #31, then bass riffs that repeat and the extra notes on expert.

## 3. Sign the Windows builds

Signing names Flagon as the publisher, and SmartScreen's warning goes as the signer builds a reputation. Everything in the game is ready for it: the updater checks signed installers (`InstallerSignature`), and a signed copy only takes signed updates. The certificate will come from Azure Artifact Signing, under Flagon, Inc. Flagon's identity validation passed on 2027-01-01. Signing waits on purpose until the features are done, as it's one-way.

The [Dev build workflow](../.github/workflows/dev-build.yml) is ready too: it signs with Azure Artifact Signing once the repository has the settings in [Windows signing](development.md#windows-signing), and checks each signature's signer, timestamp and root (the one in `InstallerSignature.Roots`).

Once there's a certificate profile:

- [ ] Follow [Windows signing](development.md#windows-signing), then do a dry run on `main`.
- [ ] Publish a signed build and update to it from an unsigned one, then from it to the next signed one.
- [ ] Take "unsigned" and the SmartScreen steps for Windows off the site (`Download.tsx`, `DownloadCard.tsx`, `InstallGuide.tsx`, `install-steps.tsx`, `web/lib/install-guide.ts`, `web/lib/content.ts`) and [Getting started](getting-started.md). A new signer can still get the warning until Windows has seen enough downloads, so wait until it's gone.

## 4. Left to build, in this order

Everything else on the [README](../README.md) roadmap is built, including (2026-12-10) riffover:// links on macOS, the hung Mac player timeout and harmonies with several singers online. What's left that can be built without anything outside our hands:

1. **Xbox One/Series guitars off Windows.** macOS and Linux don't hand their wireless dongle's guitars to Godot as joypads (`Capabilities` `XboxOneGuitars`/`GuitarExtras` are Windows-only). A raw USB/HID reader behind `IXboxOneGuitars` could do it, but needs the hardware to build against; do it only with a tester who has one.

Not building work, and waiting on others: the online playtest with people (1), Mac and Linux STUDIO reports (1), signing (3), Steamworks, moving the relay to Flagon's Cloudflare (Known gaps), tested microphones and drum kits (people with the hardware), guitar frets that follow the guitar (2: a separation model of our own), STUDIO's polish pass and go-live (Later).

### Steam, once there's an App ID

The game's side is built ([Started from Steam](architecture.md#started-from-steam-gamesrcmainsteamcs-gamesrcplatformsteamcs)). Left:

- [ ] Add the game to Steam by hand and play a guitar through it: the overlay opens, and with Steam's controller settings on, the guitar is still a guitar and doesn't count twice (`DeviceTwins`).
- [ ] Started by Steam with `--steam-app-id=480`: the overlay pauses a song, and INVITE FROM STEAM reaches a second Steam account. (Tried 2027-01-01 against the Steam client, started outside it: connecting, what friends see, and joining a room from Steam's join link all work.)
- [ ] Set `RiffoverAppId`, and put Valve's library next to the game in the files Steam gets.

## Known gaps

Found in review and left on purpose for now. None of them blocks play.

- **Browser players can't be followed on a Mac** (they have no scripting dictionary for playback). A hung player is left out for 30 seconds after 3 without an answer, so it no longer stalls the rest.
- **macOS permissions reset with each build.** Builds are signed ad hoc, so macOS may ask again for Automation and Screen & System Audio Recording after an update, until there's a Developer ID.

- **The relay deploys from the syntaqx Cloudflare account.** It lives there because riffover.com's DNS does. When the domain moves to Flagon: deploy the relay there, make a Flagon token for the workflow, and revoke the old one.

## Later

- **STUDIO's own polish pass** waits until the rest is stable.
- **Go-live** dashboard steps (Stripe, Vercel, email) are in the [Go-live checklist](go-live.md). They're not scheduled yet.
