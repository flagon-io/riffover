---
title: Getting started
description: "What Riffover is, how to install it, your first song, and the basics of playing: parts, difficulties, controls, Surge, the crowd and timing."
section: Guides
order: 1
---

# Getting started

Start here. This page covers what Riffover is and how to play a song. The other docs go deeper into one topic each, and they're linked at the bottom.

## What Riffover is

Riffover is a rhythm game. Notes roll down a highway toward a strike line, and you hit them in time with the music on a keyboard or a guitar controller.

There are two ways to get songs:

- **Your own music.** Play a song in the music app you already use. Riffover listens to it once and charts it for guitar, bass and drums. Then you play along while your app plays the song. Riffover never streams or keeps the audio.
- **Free songs.** EXPLORE lists openly licensed songs with hand-made charts. Download one and it plays inside Riffover, no music app needed.

You can also bring charts the community has made (song folders and `.sng` files). See [Importing community charts](importing-charts.md).

The main menu has three modes: **PLAY** for songs Riffover knows (your setlist), **EXPLORE** for songs and charts other people made, and **STUDIO** for charting songs it doesn't know yet.

Riffover is a pre-alpha development build for Windows 10 (2004 or later) and 11, macOS 11 or later (Apple silicon and Intel) and Linux (x86_64). A few things differ on macOS and Linux: see [On macOS and Linux](#on-macos-and-linux).

## Install

1. Download it from [riffover.com/download](https://www.riffover.com/download). It's free, and it's the whole game. If you'd like to support development, the download page takes an optional tip; it unlocks nothing in the game.
2. Pick the download for your system. The builds aren't signed by a developer yet, so each system asks you to confirm the first time.

### Windows

- **RiffoverSetup.exe** needs no admin rights and updates itself. When a newer build is out, the main menu shows **UPDATE**.
- **Riffover-windows-portable.zip** runs from wherever you unzip it. It tells you about new builds but doesn't install them.

Windows SmartScreen will warn you about an unrecognized app. Choose **More info**, then **Run anyway**.

### macOS

1. Download **Riffover-macos.zip** and open it: you get **Riffover.app**. Drag it to Applications if you like.
2. The first time, right-click (or Control-click) Riffover and choose **Open**, then **Open** again. macOS remembers, so after that it opens like any app. (On newer macOS, if there's no Open button: try to open it once, then go to System Settings → Privacy & Security and choose **Open Anyway**.)
3. The game tells you about new builds; download the new zip to update.

### Linux

1. Download **Riffover-linux-x86_64.tar.gz** and extract it: `tar -xzf Riffover-linux-x86_64.tar.gz`.
2. Run `Riffover/Riffover.x86_64`. If your file manager lost the executable bit, `chmod +x Riffover/Riffover.x86_64` first. Keep the `.pck` file and the `data_Riffover_linuxbsd_x86_64` folder next to it.
3. It needs Vulkan graphics drivers (most current distros have them). The game tells you about new builds; download the new tarball to update.

### On macOS and Linux

Everything works on all three systems, STUDIO with your music app included. What differs:

- **Linux:** Riffover follows any player that shows up in your desktop's media controls (MPRIS: most desktop players, and browsers), and listens to it through PulseAudio or PipeWire.
- **macOS:** Riffover follows desktop players that let other apps control them; browser players can't be followed on a Mac. The first time STUDIO needs your player, macOS asks whether Riffover may control it: choose **OK** (it's under System Settings → Privacy & Security → Automation). The first AUTO CHART asks to let Riffover hear your music app: turn Riffover on under System Settings → Privacy & Security → Screen & System Audio Recording, then open Riffover again. AUTO CHART needs macOS 13 (Ventura) or later; on macOS 11 and 12 everything else works. The builds aren't signed by a developer yet, so macOS may ask again after an update.
- Xbox One and Series guitars read through their wireless dongle are Windows-only.
- `riffover://` links from the website open the game on macOS and Linux too.

## The first start

The first time Riffover opens it walks you through three short steps: your **screen** (fullscreen, borderless or a window, and which monitor or TV), your **controller** (with a test that lights up what you press), and **calibration**, which lines the notes up with your sound and picture. Each step can be skipped, and nothing in calibration starts until you press START. To go through it again, choose **Settings → HELP → RUN SETUP AGAIN**.

When setup is done it offers **LEARN TO PLAY**: about three minutes of short lessons on your guitar, keyboard or drums (notes, long notes, chords, hammer-ons, Surge), each with a tip as you play, then a short song. You can't fail any of it, and you can skip a lesson or leave whenever you like. It's on the main menu until you've done it or played a song, and always in **Settings → HELP**.

Playing on a TV? The menus are the same as on a monitor, made to be read from the couch and worked with the guitar alone. Turn on the TV's game mode first (it cuts the picture's delay), then calibrate with the speakers you'll play through.

## Your first song

### From your music app

1. Play a song in your music app: on Windows, any app that shows up in Windows' media controls (the panel that appears when you press a media or volume key); on Linux, any app in your desktop's media controls; on a Mac, a desktop player (see [On macOS and Linux](#on-macos-and-linux)). Desktop players work best; browser players are hit or miss.
2. Open Riffover, choose **STUDIO**, then **CREATE**. It shows the song under **Now playing**, with the app's name. Nothing listens until you choose.
3. Choose **AUTO CHART** and let the song play to the end without pausing. Riffover rewinds it, listens once, and a few seconds later the song is in your setlist. If it's cancelled or fails, you're back on CREATE with the reason.
4. Choose **PLAY IT**, then your part (or run **AUTO CHART AGAIN** for another take on the chart). Riffover pauses your app, rewinds the song, counts you in, and the notes start.

If STUDIO says the app doesn't report a song position, Riffover can't follow it. Try a different player.

If a source on EXPLORE already has a chart for that exact recording, CREATE also shows **GET CHART**: download a hand-made chart instead of auto charting the song.

**YOUR CHARTS** lists every song you've charted. Charting one again makes a new version and keeps the old one: open a song to see its versions, choose **USE THIS ONE** on the one PLAY should use, or **DELETE** the ones you don't need. Deleting the version in use switches PLAY to the newest other one, and deleting the only version removes the song from your PC. To remove a song with every version in one go, choose **DELETE SONG** on its page, or select it in YOUR CHARTS and press `Del` (Select on a guitar or controller): its chart, every version and, for a free song, its music go from your PC. Your scores and lists stay, and a chart you published stays on Explore until you TAKE IT DOWN. Each version keeps its own scores, and the song's best says which version it was set on.

Anything that can't be undone asks first, in a dialog over the screen: deleting a song or a version, forgetting a song, deleting a list, taking a chart off Explore, removing a source or a songs folder, and leaving RECORD or the editor with unsaved work. It says what goes and what stays. **CANCEL** is selected first, so a double press never deletes: `◀` `▶` (strum, or Yellow and Blue) choose, `Enter` (Green) presses, `Esc` (Red) cancels. Nothing behind it reacts while it's open.

To clear space, open EXPLORE's **ON THIS PC** tab: everything Riffover keeps, biggest first, with its size. Select a song, press **Delete** (`Del`, or Select on a guitar or controller) and confirm. Your scores stay. In the setlist the same key **forgets** the selected song: Riffover deletes what it keeps for it, the same way. Songs from your own songs folder are never deleted: delete them from that folder and rescan.

**RECORD** (on CREATE, and **RECORD OVER IT** on a song's pages) lets you riff over a song from the top. Nothing is judged: everything you play is written down (strums, chords, holds, hammer-ons and pull-offs, or every drum hit) and rises up the highway behind the strike line, with the song's own chart as a dimmed guide if it has one. When the song ends, or you choose **STOP TAKE** from the pause menu, the TAKE page offers **SAVE AS A VERSION** (Hard, Medium and Easy are made from your Expert; **LINE UP NOTES** snaps them to the beat, gently or tightly, if you ask), **TRY AGAIN**, and every take of the sitting to pick from.

**EDIT IT** (on a song's pages, or **EDIT A CHART** in STUDIO) opens the chart editor on the highway. The strike line is the cursor:

| Key | Does |
| --- | --- |
| <kbd>↑</kbd> <kbd>↓</kbd>, or the strum bar | Step along the beat grid at the snap |
| <kbd>←</kbd> <kbd>→</kbd> | Coarser or finer snap (1/4 to 1/32) |
| <kbd>PgUp</kbd> <kbd>PgDn</kbd>, <kbd>Home</kbd> <kbd>End</kbd> | A bar back or forward, the start or the end |
| <kbd>Ctrl</kbd>+<kbd>↑</kbd> <kbd>↓</kbd> | Jump to the next or previous note |
| <kbd>A</kbd> <kbd>S</kbd> <kbd>D</kbd> <kbd>F</kbd> <kbd>G</kbd> (or <kbd>1</kbd>–<kbd>5</kbd>, or the frets) | Toggle a gem at the cursor |
| <kbd>O</kbd> | Open note |
| <kbd>H</kbd> | Hammer-on (no strum needed) |
| <kbd>Shift</kbd>+<kbd>↑</kbd> <kbd>↓</kbd> | Longer or shorter sustain |
| <kbd>Del</kbd> | Delete what's at the cursor |
| <kbd>Space</kbd> | Play from the cursor (frets place notes as it plays) |
| <kbd>T</kbd> | Test from here: play it for real, from four beats back, without failing |
| <kbd>Ctrl</kbd>+<kbd>Z</kbd> / <kbd>Ctrl</kbd>+<kbd>Y</kbd>, <kbd>Ctrl</kbd>+<kbd>S</kbd> | Undo, redo, save |
| <kbd>Esc</kbd> | The editor's menu: save, test, snap, the beat grid (halve, double, nudge), lower difficulties, leave |

The editor edits the chart, never the music. A song with its own audio (from Explore, or imported) plays that; anything else plays in your music app, so play the song there first, and the editor jumps around in it and pauses it. Saving keeps the edit as a new version; the lower difficulties are kept as they are or made from your Expert, as you choose.

**PUBLISH** (on a song's pages, signed in) puts a take you recorded or a chart you edited on Explore with your name on it: the chart only, never audio. The first publish is reviewed; publishing a newer version later updates the same listing, and players who got it see **UPDATE AVAILABLE**. AUTO CHART versions stay private. See [Publish](creating-content.md#publish).

### From EXPLORE

1. Choose **EXPLORE** on the main menu.
2. Pick a song from the **Free songs** row and press `Enter` to download it (a few MB).
3. Press `Enter` again to play.

If EXPLORE can't reach anything at work or behind a VPN tool, your network may send web traffic through a proxy on your own network, which EXPLORE blocks by default. Turn on **Settings → SONGS & MUSIC → EXPLORE SOURCES → LOCAL PROXY** to allow it.

## Parts and difficulties

Before each song you pick a part: an instrument, then a difficulty.

- **Instruments:** guitar, bass, drums or vocals (rhythm and keys too, when a song's chart has them). Bass is always on the list: on a song with no bass chart it says so, and a song AUTO CHART learned before it wrote bass offers to add it. Any part plays on any controller: a guitar's frets tap drums, and the keyboard does both.
- **Vocals:** on songs whose chart has a lead vocal line. Sing into a microphone (microphones are untested with Riffover so far), or pick **Settings → CONTROLLERS → MICROPHONE → SING WITH → VIRTUAL SINGER** to watch the part sung for you. The lyrics scroll across the top with each note at its pitch; your pitch is the dot on the now line, and any octave counts. Each line is rated when it ends, and keeping lines in tune builds your streak. On a Surge line, sing out between lines (or press Select, tilt, or Shift) to unleash Surge. Easy allows three semitones either side, Expert three quarters of one. One player at a time sings. On a song with harmonies, ◀ ▶ on the difficulty picks the line: the lead or a harmony. The other lines show faintly around yours, and each line keeps its own best scores. **CALIBRATE MIC** in the same section measures how late your microphone hears you.
- **Difficulties:** Easy, Medium, Hard and Expert. Drums also have **Expert+**, which adds double kick.

Riffover offers your last pick first. After a song, **PLAY AGAIN** keeps your part and **CHANGE PART** picks a new one. Paused, **CHANGE PART** and **BACK TO SONGS** leave the stage and take you back to the same song.

Paused, **DIFFICULTY** switches difficulty without starting over. Press it to pick from the list, or change it right on the row with `◀` `▶` (the d-pad, or Yellow and Blue on a guitar). You stay on the pause menu until you resume. The new notes pick up from where you paused, after the usual count-in, and your score, streak and Surge carry on. A run with a switch in it isn't saved or uploaded: results say DIFFICULTY CHANGED · NOT SAVED. With several players, each changes their own on their own controller; in the list, `◀` `▶` goes to the next player. DIFFICULTY isn't offered in RECORD, the editor or TEST FROM HERE.

## Song previews

Rest on a song in the setlist and you hear a bit of it, as long as it has its own audio: one from your songs folder, or a free one from EXPLORE. Previews stay quiet while your music app plays. Turn them off with **Settings → SOUND → SONG PREVIEWS**.

The results play the song you just finished. That's **RESULTS MUSIC**, in the same place, along with **MENU VOLUME**, which starts at half. Both stay quiet in a room with other PCs.

## Favorites and songlists

The setlist has tabs along the top: **ALL**, **FAVORITES**, then lists you make. `◀` `▶` (Yellow and Blue on a guitar) switch between them.

On a song, press `F3` (Orange on a guitar) to open its **LISTS** panel:

- **FAVORITES** or any list: `Enter` adds the song, or takes it out. Favorites have a pink heart in the setlist.
- **NEW LIST**: type a name and press `Enter`, or press `Enter` straight away for MY LIST. The song goes in the new list.
- **RENAME THIS LIST** and **DELETE THIS LIST**, when you're on one of your lists. Deleting a list never touches the songs.
- **SORT SONGS**: see below.

### Sorting and finding songs

The setlist is sorted by artist until you pick something else. `Tab` (Start on a guitar) opens **SORT SONGS**: artist, song title, pack, album, difficulty, your best, last played, date added, length, year or genre. `◀` `▶` turn a sort round (hardest first, longest first, not played yet first), and Riffover remembers your choice.

- Songs come in groups with a header each: a letter, a pack, a decade. `Ctrl`+`↑` `↓` jump a group at a time, and so does holding the strum bar.
- The, A and An at the front of a name don't count, so The Black Keys are under B. Numbers and symbols come after Z.
- **Difficulty** goes by how many notes a second your instrument gets at the top difficulty, measured the same way for every song.
- **Pack** is the folder a song sits in inside your songs folder.
- Type to search titles and artists: `acdc` finds AC/DC. If nothing matches, it looks in albums, packs, genres and years.


Lists are kept on your computer, so they work signed out. Signed in, they sync with your account: your other computers and [Settings → Songlists](https://www.riffover.com/settings/songlists) on the website see the same ones. A song on a list that isn't on this computer is counted as NOT ON THIS PC until you get it.

## Controls

Menus work with the mouse, the keyboard or a guitar.

| What | Keyboard | Guitar |
| --- | --- | --- |
| Frets (green, red, yellow, blue, orange) | `A` `S` `D` `F` `G` | The five frets |
| Strum | `Enter`, `Space`, `↑` or `↓` | Strum bar |
| Drum pads, kick | `D` `F` `J` `K`, `Space` | |
| Surge | `Shift` | Tilt the neck up, or Select (on newer Xbox guitars, View ⧉ or Share) |
| Pause | `Esc` | Start (on newer Xbox guitars, Menu ≡) |

On the keyboard, Riffover starts in **tap mode**: holding the right fret as the note crosses the line counts as a hit, with no strum. You can turn it off in Settings.

A guitar always needs a strum. Hold the note's fret and strum; holding lower frets as well is fine, higher ones isn't. These guitars work with no setup:

- **Xbox 360**, and newer **Xbox One and Series** guitars.
- **PlayStation 3** and **Wii** guitars from Guitar Hero and Rock Band, through their own USB dongle, and the Guitar Hero World Tour guitar for PC.
- **PlayStation 4 and 5** guitars, wired or through their dongle, and **Santroller** guitars.

We haven't had the PlayStation, Wii and Santroller ones in our hands yet, so if yours plays the wrong frets, press `B` on the main menu to bind it, and tell us with [REPORT A PROBLEM](#report-a-problem). Any other guitar can be bound the same way. The tilt on some of them can't be read: use Select for Surge.

Drums are tapped: every pad press is a hit.

### Drum kits

Riffover reads two kinds of drum kit. Neither has been tested on a real kit yet, so tell us how yours does (see below).

- **USB-MIDI electronic kits** (most electronic kits with a USB port): plug the kit in by USB and switch it on, before starting Riffover or before going back to the main menu, which looks for kits again; **Settings → DRUM KITS** shows what it found and looks again when you press `Enter`. Pads are read by the notes they send, the standard General MIDI drum notes: the kick plays the kick; the snare red; the hi-hat and high tom yellow; the ride and mid tom blue; the crashes and floor tom green. If a pad lands on the wrong lane, run **Settings → BIND DRUMS** and hit each drum when it asks (`Enter` skips one your kit doesn't have). The mapping is kept for that kit.
- **Drum controllers** that Windows sees as a game controller (Rock Band and Guitar Hero kits for Xbox 360, PlayStation 3 and Wii, and others that call themselves drums): the kick pedal on the left bumper and the pads on B (red), Y (yellow), X (blue) and A (green) work as they are. Any other layout: **Settings → BIND DRUMS**, then hit the kick and each pad when asked. Xbox One and Series drum kits are read only if Windows calls them drums; that's untested.

A drum kit starts part select on drums, but you can pick any part: the pads play five lanes too (kick green, red, yellow, blue, green pad orange). In menus the green pad picks, red goes back, and yellow and blue move up and down. Start pauses on a controller kit; on a MIDI kit, use `Esc` on the keyboard. Each kit is its own player in local multiplayer.

If a kit doesn't work, or a pad plays the wrong lane even after BIND DRUMS, tell us with [REPORT A PROBLEM](#report-a-problem): which kit it is and what happened.


### Every key

| What | Keyboard | Guitar |
| --- | --- | --- |
| Menus: move, select, back | `↑` `↓`, `Enter`, `Esc` | Strum, green, red |
| Part select: instrument | `◀` `▶` | Strum, or yellow and blue |
| Setlist: jump a group | `Ctrl`+`↑` `↓` | Hold strum |
| Setlist: search, sort, chart again, forget | Type, `Tab`, `F5`, `Delete` twice | —, orange, Start, Select |
| EXPLORE: search, row, filter, source, scroll | Type, `◀` `▶`, `Tab`, `F5`, mouse wheel | —, yellow and blue, orange, Start, strum |
| Whammy (Surge sustains) | | Whammy bar |
| Audio offset | `[` `]` (hold `Shift` for ±25 ms) | |
| Paused: DIFFICULTY down, up | `◀` `▶` | Yellow, blue |
| Local players: join, leave (PLAY's band page, part select) | `Enter`, `Esc` (when player 1 is on a guitar) | Green or Start, red |
| Bind a guitar | `B` on the main menu, or Settings → CONTROLLERS → BIND GUITAR | Follow the prompts |
| Fullscreen on or off, debug line | `F11`, `F3` | |
| Report a problem | `F1` on the main menu | Settings → HELP |

In the chart editor (STUDIO → EDIT A CHART, or EDIT IT on a song), the strike line is the cursor: `↑` `↓` (or the strum bar) step along the beat grid at the snap, the frets (`A` `S` `D` `F` `G`) toggle gems, `Shift`+`↑`/`↓` sets a sustain, `H` makes a hammer-on, `O` an open note, `Space` plays from the cursor, `T` tests from there, and `Ctrl`+`Z` undoes.

Xbox One and Series guitars only send tilt and whammy to the focused window, so click into the game first. The menus show which controller is connected and light it up while it's sending input, so you can tell a guitar that's plugged in from one that's working.

## Local multiplayer

Up to four people can play together on one computer, each on their own part: guitar and drums, two guitars and a bass, and so on. With one player nothing changes: the keyboard and every guitar play as you.

1. Choose **PLAY**: it opens your band, four places with yours first. Each extra player presses **Green** or **Start** on their guitar, drum kit or controller (or **Enter** on the keyboard, if player 1 is on a guitar) and takes the next place: PLAYER 2 JOINED, then player 3 and player 4. Then **PICK A SONG**. Players can still join on part select.
2. Each player picks an instrument and a difficulty on their own controller. Anyone can pick any part; a controller only decides where its player starts (a drum kit starts on drums). The song starts when everyone is ready.
3. From then on each controller plays only its own player. Either the keyboard or a guitar can be player 1: player 1 is whatever they used before anyone joined.

**Joining mid-song:** pause and pick **PLAYERS**. The new player presses Green on their own controller, picks a part and a difficulty, and plays from that spot when you resume. **TAKE OFF** lets someone leave the same way. Nobody else's run changes; whoever joined late has no best saved for that song. Singers join before the song, and in a room or on tour the band is set before it starts.

Some guitars and USB adapters show up on the computer as two controllers. Riffover notices when two of them press the same buttons at the same moment and plays them as one, so one guitar takes one place. If a guitar still joins as two players, tell us with [REPORT A PROBLEM](#report-a-problem): which guitar it is, and which adapter if it has one.

On stage everyone gets their own highway, side by side, with their own score, streak, multiplier, Surge and crowd meter. With fail on, a player whose crowd meter empties drops out and the rest play on; the song ends early only when everyone has dropped out. Anyone's Start or `Esc` pauses. Results show every player. Player 1's score counts for your account if you're signed in; everyone else's is kept on this computer only (SAVED ON THIS PC).

Extra players stay in the band from song to song, through the menus, until they leave: **Red** (or `Esc` on the keyboard) on their own controller on the band's page or part select, or **PLAYER 2 LEAVES** on the band's page. Take the whole band online from the same page: your players and friends on other PCs share the room's four places. To keep other controllers from ever joining, turn off **Settings → GAMEPLAY → LOCAL PLAYERS**.

## Online play

Friends on their own PCs can play a song with you: four players at a time, any mix of guitar, bass, drums and vocals, with two of you on one PC if you like. Up to eight PCs fit in a room: the others watch, and anyone can swap in between songs with **PLAY** or out with **WATCH INSTEAD** on the room's page.

On the same network you don't need the internet or an account: **OPEN A ROOM ON THIS NETWORK** on PLAY → PLAY ONLINE, and the others see **JOIN …'S ROOM** on theirs. If Windows asks whether Riffover may use the network, allow it. In **BAND** mode you play as one band and results come at the end for the whole band; in **HEAD TO HEAD** everyone's scores go side by side and the results name a winner. The host sets **MODE** on the room's page.

- **Open a room:** choose **PLAY**, then **PLAY ONLINE** → **OPEN A ROOM**. It needs a Riffover account (**Settings → ACCOUNT → SIGN IN**). You get a short code like `K7Q-2MX`. Send it to your friends, or choose **COPY INVITE LINK** on the room's page and paste the link (`riffover.com/room/K7Q-2MX`) in any chat. Anyone with either can join.
- **Join a room:** choose **PLAY → PLAY ONLINE → JOIN A ROOM** and type the code, or open the invite link and press **Open in Riffover**. No account needed: you join as a guest.
- **Join a friend:** signed in, choose **FRIENDS** on the main menu, pick a friend who's in a room, and choose **JOIN THEIR ROOM**. **PLAY → PLAY ONLINE → JOIN A FRIEND** lists the same rooms.
- **Invite a friend:** in a room, choose **INVITE A FRIEND**, pick a friend and **INVITE TO MY ROOM**. Their game asks them to join; the invite lasts 10 minutes.
- **Who can join:** **WHO CAN JOIN MY ROOMS** (on the room's page, and in **Settings → PRIVACY**) is **FRIENDS + CODE** (friends join from their list, anyone else needs the code) or **CODE ONLY**. Rooms are never public.

The host picks the song. If a friend doesn't have it, they get it while the room waits: a free song from EXPLORE downloads from Explore, and an imported song with its own audio comes from the host's PC. Only share songs you have the rights to share. A song played over a music app is never sent: everyone needs it in their own music app. Each PC seats its own players the way local multiplayer does, so one PC can bring more than one player.

Once the host picks a song, everyone chooses a part and sees the others' choices; **Esc** goes back to the room's page until the song starts. When everyone's ready, the host presses **START THE SONG**. Missed the start? **JOIN THE SONG** on the room's page brings you in where the song is.

Each PC judges its own players against its own audio, so the network never touches your timing. Each signed-in player's run counts for their own account. If the game closes while you're in a room, it offers **REJOIN** the next time it starts.

Rooms are for friends: there's no matchmaking, no public rooms and no chat. With no room open, online play sends nothing, and everything offline works as before.

## Friends

Signed in, **FRIENDS** on the main menu lists your friends (people you follow who follow you back) and who's online, playing a song or in a room. **ADD A FRIEND** adds one by username. Pick someone on the list to **JOIN THEIR ROOM**, **FOLLOW BACK** (when they follow you), or **REMOVE FRIEND**. [Settings → Friends](https://www.riffover.com/settings/friends) on the website shows the same.

Only friends see whether you're online. To hide it, turn off **Settings → PRIVACY → SHOW FRIENDS I'M ONLINE**. To share your songs folders with friends, see [Share your songs with friends](song-server.md).

## Scoring, Surge and the crowd

- **Streak and multiplier:** every 10 notes in a row raise your multiplier, up to 4×. A miss resets it.
- **Surge:** some phrases glow blue. Hit every note in one to charge the Surge meter on the highway's rail. With half a meter or more, activate Surge to double your multiplier until the meter drains. The whammy bar on blue sustains charges it faster. If tilting or Select is hard on your guitar, turn on **AUTO SURGE** in Settings: once Surge is ready it goes on by itself at a busy part of the song (on drums, at a fill), so it isn't wasted on a gap. It's off by default.
- **The crowd meter:** the other rail shows how the audience feels. Hits lift it; misses and extra strums drag it down. If it empties, the crowd gives up and the song ends. Easy is forgiving: hit about two notes in five and you'll finish.
- **NO FAIL:** turn it on in Settings to play to the end whatever the crowd thinks. It's off until you do.
- **Full combo:** hit every note with no stray strums and the crowd roars, the results say so, and the setlist marks that difficulty **FC** for good, even if a later run scores higher.
- **Show my inputs:** in **Settings → NOTES & HIGHWAY**, puts the frets you hold, your strums and your extra presses under your highway while you play.
- **Section by section:** the results screen has a bar for each section of the song: as wide as the section runs, as tall as your accuracy in it. The weakest one is named underneath, with where it starts and ends. Charts with named sections (Verse, Chorus, Solo) use them; others are cut into stretches of about 20 seconds named by when they start.
- **My timing:** choose **MY TIMING** on the results screen for a graph of how early or late each hit was, where most of them land, and how many extra presses you made. In a band, `◀` `▶` goes to the next player.
- **Watch it back:** choose **WATCH IT BACK** on the results to see the run you just played, press for press.

## Goals

Every song has four goals, on each part and difficulty: finish it, hit 90% of the notes, hold a long streak (a third of the part, up to 200 notes in a row), and the full combo. You see them where you pick a difficulty and on the results. A goal stays met once you've met it, whichever run did it.

## This week's song

**PLAY → THIS WEEK'S SONG** is one free song, the same for everyone, from Monday to Monday (UTC). It downloads from its row if you don't have it. If you're signed in, your best run of the week on any part goes on the board at [riffover.com/leaderboards](https://www.riffover.com/leaderboards).

## Your best run

Riffover keeps the replay of your best run on every part of every song, on your PC.

- **Race it:** while you play, a line under your accuracy says how far ahead of your best run you are (or behind) at that moment of the song. Set **RACE** to **A FRIEND** to race the friend whose best is just above yours (you both follow each other on riffover.com), or turn it off.
- **Watch it:** choose **WATCH MY BEST**.

Both are on part select, under **MODIFIERS** (`F3`, or Orange on a guitar). They're for one player, on a song played as it was charted.

## Tour

**PLAY → TOUR** takes you through your own songs in eight stops: two garages, two clubs, two theaters, an arena and a stadium. It needs three songs on your setlist, and a band on this PC tours together.

- **Gigs:** each stop offers three, with a song, a goal (notes hit, a streak, Perfect hits, or how happy the crowd is at the end) and the fans they're worth. The songs get longer and harder as you go. An arena is a set of two songs and a stadium is three.
- **Chances:** you have three. Missing a goal, failing the song or leaving the gig costs one, and the same stop offers other gigs. With none left, the tour is over.
- **Boosts:** win a gig and pick one of three. They last the whole tour. Songs played with **HOT START** or **LOOSE HANDS** keep their scores apart, on your PC.
- **Fans:** harder difficulties bring more. They're yours for good, and each new rank adds something to your next tours. Most ranks also open a highway design.

- **Online:** in a room, the host's **TOUR** takes everyone along. The host picks the gigs, everyone's playing counts towards the goal, and everyone wins the fans for their own band.
- **Venues:** each kind of room looks different, and every one you reach opens up for songs off tour: **Settings → YOUR SHOW → VENUE**.
- **Big screens:** an imported song's cover (`album.png` or `.jpg` in its folder) shows on the setlist and on the screens in the arena and the stadium. A `background` picture fills the screen behind the band. **Settings → YOUR SHOW → BIG SCREENS** puts the lights back.

Play with all your songs, your favorites or any songlist. You can stop between songs and carry on later.

## Modifiers

On the page where you pick your part, press `F3` (Orange on a guitar) for **MODIFIERS**: ways to play a song you already know.

- **SONG SPEED:** 50% to 200%, at the same pitch. It needs the song's own audio, since a music app plays at its own speed. You get as much time to hit each note as ever.
- **FRETS:** **MIRROR** plays every note on the opposite side; **SHUFFLE** moves notes to other frets, the same way each time you play that song.
- **STRUMMING:** **ALL STRUMS**, or **ALL HAMMER-ONS**.
- **VANISHING NOTES:** notes disappear before they reach the line.
- **FREESTYLE SOLOS:** the song's own part drops out in the solos, the lanes light up, and you play whatever you like. It always fits the song's key, and you can't miss or lose your streak. Strum for a new note, change frets while it rings for a hammer-on, let go to stop it, and bend it with the whammy bar. Playing in time, mixing up the frets and keeping it going pay best. It needs the song's own audio and a solo marked on your part.

They apply to everyone playing on this PC and stay on until you take them off or close Riffover. Each combination keeps its own best scores on this PC, apart from the song's usual ones, and none of them go on the online leaderboards. Rooms always play songs as charted.

## Practice

Pause and pick **PRACTICE** to work on the section you're in, or pick **PRACTICE** on the results screen to loop the weakest one. While practicing, the pause menu changes the **SECTION** (◀ ▶), the **SPEED** (down to 50%, same pitch), and **LOOP**: on goes round the section until you pause, off plays on to the end of the song. Each time round, a note says how the section went.

- Slowing down needs the song's own audio (a downloaded song, or an imported one that came with its audio). A music app plays at its own speed, so SPEED isn't offered then.
- Practice is never saved or uploaded, and the crowd never gives up.
- One player at a time, and not for vocals yet. **PLAY FULL SONG** goes back to a normal run from the top.

## Timing

If your hits feel early or late, or the gems don't look like they cross the line on the beat, it's your setup, not you. Every TV, speaker and controller adds its own delay.

- **Settings → CALIBRATION → CALIBRATE** measures it in about a minute, in two parts. First you strum along to clicks with nothing to watch, which sets the **audio offset** (when hits count). Then, with the sound off, you strum as a gem crosses the line, which sets the **video offset** (when the highway is drawn).
  - Each part has a page that says what to do. Read it, get your guitar ready, and choose **START** when you are. **HEAR THE CLICK** plays a sample first.
  - The first four beats don't count: they're there to get the feel.
  - `Esc` or Start stops a run and goes back to its page. Each result can be kept, tried again or skipped.
- Calibrate again when you change TVs, speakers or headphones.
- After a song, **FIX MY TIMING** sets the audio offset from how your hits landed.
- While playing, `[` and `]` nudge the audio offset. Hold `Shift` for bigger steps.
- **VIDEO OFFSET**, under CALIBRATION, moves the picture alone, if gems look early or late but hits count fine.

The **timing window** is how far off a hit can be and still count: ±70 ms on Expert, widening to ±100 ms on Easy, with drums 5 ms more. Relaxed adds 30 ms; Strict takes away 10.

### Hit feel

**Settings → GAMEPLAY → HIT FEEL** goes further, for a worn guitar or your own taste. Pick a ready-made feel (**EASYGOING**, **SHARP**, **WORN GUITAR**) or set the numbers:

- **HIT WINDOW:** how early or late a hit can be, the same on every difficulty.
- **LATE FRETS:** how long after a strum your fingers can land.
- **SUSTAIN GRIP:** how long a held fret can slip before the sustain ends.
- **DOUBLE STRUMS:** how soon after a hit a second strum is ignored.

**COPY CODE** turns yours into a short code like `FEEL-110-100-180-120`, and **PASTE CODE** uses a friend's, even from the middle of a message. Scores with a feel of your own stay on your PC, apart from your others, and don't go on the leaderboards. Rooms always play the standard feel.

Bluetooth headphones add a lot of delay. Wired headphones or speakers are easier to play with.

## Screen

**Settings → DISPLAY** sets how the game fills your screen:

- **SCREEN MODE:** FULLSCREEN (the best pick for a TV, with the least delay), BORDERLESS (fills the screen, and switching to other apps is instant) or WINDOWED. `F11` switches between a window and the full mode you used last.
- **MONITOR:** which monitor or TV the game opens on, when there's more than one.
- **WINDOW SIZE**, **SYNC** and **FRAME RATE CAP**. See [Graphics](graphics.md).

**LESS FLASHING** turns down bright, quick flashes, and **LESS MOTION** holds the camera still.

## Your highway

**Settings → NOTES & HIGHWAY** sets how notes look, and the highway behind the menu shows every change. While playing, pause and pick **MY HIGHWAY** to change it over the song.

- **NOTE SPEED:** 50% to 250%. Faster spreads notes out, so quick parts are easier to read. The music, the timing and your scores stay the same.
- **LEFT-HANDED:** mirrors the highway, with green on the right.
- **HIGHWAY DESIGN:** what the board is made of. STAGE, FRETBOARD and CARBON are there from the start, and new ranks on [tour](#tour) open the rest. They're all dark, so notes read the same.
- **NOTE COLORS:** CLASSIC, or a set that's easier to tell apart with red-green or blue-yellow color blindness.
- **NOTE SHAPES:** a shape for each color, on the notes and on the frets.

Every player on the PC has their own, kept for next time. In Settings, **PLAYER** picks whose you're changing; on the pause menu, each player changes their own with their own controller.

## Where your stuff lives

Your learned songs, downloaded songs, scores and settings are in `%APPDATA%\Riffover` on Windows, `~/Library/Application Support/Riffover` on macOS and `~/.local/share/Riffover` on Linux. They're kept through updates and uninstalls.

## Crash reports

When the game crashes or hits an error it sends a report so we can fix it: the error and where it happened in the code, the build, your system (operating system, processor, graphics card) and the screen you were on. Reports never include your account, songs, charts or files: the game takes your user folder out of any file path and your username out of any text before a report leaves your PC. When the game itself crashes, that happens the next time you start it, and the report goes then. Turn them off in **Settings → PRIVACY → CRASH REPORTS**. Builds you make yourself never send them.

## Usage counts

Once a day, Riffover counts that it was opened, and once that a song was played to its end, so we know people are playing and on which systems. This is everything it sends:

```json
{ "event": "played", "build": 46, "os": "windows", "first": ["day", "week"] }
```

`first` says it's the first time that day, week or month on your PC, which your PC works out by itself. There's no ID for you or your PC, and never your account, songs, files or hardware. Like any website, the server sees your internet address when the count arrives; we don't keep it. The game tells you about this once on the main menu, before it sends anything. Offline, nothing is sent or saved for later.

Turn it off in **Settings → PRIVACY → USAGE COUNTS**. Builds you make yourself are never counted.

## Report a problem

Something broken, confusing or just not right? **Settings → HELP → REPORT A PROBLEM** (or `F1` on the main menu) tells us from inside the game. Pick what it's about, type what happened, and choose **SEND**. With only a guitar in hand, send it empty: the log alone helps.

A report has your words, the game's log from this time and last time (it names songs you played), your controllers, your system and screen, and the settings that affect play. It doesn't have your account or any of your files, and your user folder, username and songs folders are taken out of the log first. It goes privately to the people who make Riffover, only when you press SEND, even with crash reports turned off. If you'd like an answer, add a way to reach you.

## Accounts are optional

You never need an account to play. Signing in at [riffover.com](https://www.riffover.com) adds a profile, leaderboards and verified scores, friends, opening online rooms and sharing your songs; to sign the game in, go to Settings → ACCOUNT → SIGN IN and enter the code it shows at [riffover.com/link](https://www.riffover.com/link). There's no password in the game.

Everything you need to play runs on your PC. If Riffover's servers are down, or gone for good, the game keeps working. Only online features like EXPLORE, leaderboards, online rooms and friends say they can't reach us. See [Works without our servers](works-without-riffover.md).

## Where to go next

- [Importing community charts](importing-charts.md): play song folders and `.sng` files from a songs folder.
- [Make songs and charts](creating-content.md): chart a song yourself and share it on Explore.
- [Accounts and verified scores](accounts-and-scores.md): leaderboards, friends, and how scores are checked.
- [Chart format](chart-format.md): the files behind every song.
