/**
 * Everything in each version, for the end of /changelog. What changed from build to build is in
 * game/patch_notes.json (lib/patch-notes.ts); this is the whole of it, for someone new. A version still in
 * development has `status: "in development"` and no date. Keep entries to what a player notices, grouped by area.
 */

export type Release = {
  version: string;
  status: "released" | "in development";
  /** ISO date, once released. */
  date?: string;
  title: string;
  summary: string;
  groups: { area: string; items: string[] }[];
};

export const releases: Release[] = [
  {
    version: "0.1.0",
    status: "in development",
    title: "First playable",
    summary:
      "The first build: learn any song your music app plays, then play it on guitar or drums, alone, with friends on one PC, or online with friends on theirs. Not released yet. Pre-alpha dev builds are out: unstable, unsigned, straight from the work in progress, and before early access.",
    groups: [
      {
        area: "Online",
        items: [
          "PLAY → PLAY ONLINE: play one song together with friends on their own PCs. Up to four players across up to four PCs, any mix of guitar, bass, drums and vocals, in one band with the band's results at the end.",
          "A room has a short code like K7Q-2MX. Friends type it in or open your invite link (riffover://room/K7Q2MX). Opening a room needs a Riffover account; joining works as a guest.",
          "The host picks the song. A friend who doesn't have it gets it while the room waits: a free song from Explore, or the host's imported song with its own audio, sent from the host's PC. Only share songs you have the rights to share.",
          "Every PC judges its own players against its own audio, so the network never touches your timing. Your friends' highways sit beside yours, and the room screen shows everyone's avatar and part.",
          "Once everyone has chosen a part, the host starts the song. Missed the start? JOIN THE SONG brings you in where it is. A game that closes while in a room offers REJOIN the next time it starts.",
          "MODE: play as one BAND, or HEAD TO HEAD with everyone's scores side by side and a winner at the end.",
          "Harmonies online: on a song with harmonies, singers on different PCs each sing their own line. A singer starts on a line nobody else has, part select shows who sings which, the stage draws the other singers' lines in their colour with their name, and results name each line.",
          "PLAY A SONGLIST: the host plays one of their lists with the room, song after song. After the first, everyone keeps their part and the next song starts by itself once everyone's ready.",
          "Rooms outlive their host: when the host leaves, or their game is gone half a minute, the room passes to a signed-in player in it. MAKE HOST hands it over on purpose.",
          "WHO CAN JOIN MY ROOMS: friends and anyone with the code, or only people with the code. Rooms are never public.",
          "Rooms are for friends: no matchmaking, no public rooms, no chat. Offline play is unchanged.",
        ],
      },
      {
        area: "Friends",
        items: [
          "FRIENDS on the main menu, signed in: add a friend by username, see who follows you and follow back, or remove a friend.",
          "See which friends are online, playing a song or in a room, and JOIN THEIR ROOM in one press while it has a free place.",
          "INVITE TO MY ROOM asks a friend in: their game asks them to join, for 10 minutes.",
          "Only friends (people who follow each other) see your status. Settings → PRIVACY → SHOW FRIENDS I'M ONLINE turns it off.",
          "Settings → Friends on riffover.com shows who's online too, with Follow back.",
        ],
      },
      {
        area: "Sharing songs",
        items: [
          "Settings → SONGS & MUSIC → SHARE MY SONGS, signed in: share your songs folders through Riffover's relay, no port forwarding. People who follow you see your songs in their EXPLORE, and anyone you give YOUR SHARE CODE can add it as a source.",
          "The song server is a separate download, and the game asks before it gets it. Sharing runs only while Riffover is open. Only share songs you have the rights to share.",
        ],
      },
      {
        area: "Play",
        items: [
          "Pick a song, then your part: guitar or drums, then a difficulty. Each part keeps its own best scores.",
          "Surge: glowing phrases charge a meter; tilt your guitar, press Select or Shift to double your multiplier.",
          "The results screen shows how each section of the song went, and names the weakest one.",
          "Harmonies: on a song that has them, a singer picks the lead or a harmony line on part select (◀ ▶). The other lines show faintly around theirs, and each line keeps its own bests.",
          "PRACTICE (pause menu, or the weakest section on the results screen): loop a section, start from any section, and slow the song's own audio down to 50% at the same pitch. Never saved.",
          "Settings → GAMEPLAY → AUTO SURGE (off by default) turns Surge on for you once it's ready, at a busy part of the song, for when tilting or Select is hard.",
          "Whammy makes sustains wave and adds Surge charge.",
          "Drums on four pads and a kick, on the keyboard (D F J K and Space).",
          "Drum kits: USB-MIDI electronic kits and drum controllers for Xbox 360 play drums, and any other part. Settings → CONTROLLERS → BIND DRUMS maps a kit whose pads land on the wrong lanes. Not tested on real kits yet.",
          "Up to four players on one PC, each on their own highway and part. Another guitar, drum kit or the keyboard joins on part select.",
          "Paused, DIFFICULTY switches difficulty mid-song and carries on from there. That run isn't saved or uploaded.",
          "Guitar on the keyboard (A S D F G) in tap mode or with a strum.",
          "A count-in at the song's tempo, and pause and resume that pick up right where the highway stopped.",
          "The crowd and Surge meters ride the highway's rails beside the strike line, with the multiplier next to them.",
          "Settings → CALIBRATION → CALIBRATE: strum along to clicks, then to a gem with the sound off, and Riffover sets your audio and video offsets for this setup. Each part explains itself and waits for START, and the first four beats are only to get the feel. VIDEO OFFSET moves the picture on its own.",
          "Timing windows narrow with difficulty, like the classic guitar games: ±70 ms on Expert up to ±100 ms on Easy, a little more on drums.",
          "On songs with their own audio the highway locks onto what's coming out of your speakers, and with VSync it's drawn a refresh ahead so gems cross the line on the beat.",
          "Vocals on songs whose chart has a lead vocal line: the lyrics scroll across the top with each note at its pitch, your voice is the dot on the now line (any octave counts), and each line is rated as it ends. Sing out between lines to unleash Surge. One player sings while up to three others play.",
          "Settings → MICROPHONE: sing into a microphone or let the virtual singer sing the part, pick the microphone and watch it hear you, and CALIBRATE MIC measures how late it hears. Microphones are untested with Riffover so far.",
        ],
      },
      {
        area: "Charts",
        items: [
          "Learns a song in one listen and charts guitar and drums at four difficulties, on your PC.",
          "Drum parts from the mix: kick, snare, hi-hat, toms and cymbals.",
          "AUTO CHART's notes move with the music: up the frets when a riff climbs, down when it falls, planned on each difficulty's own frets. A returning riff is played the same way when its notes really repeat.",
          "Every chart records which charter version and game build made it, so older charts are offered a re-learn.",
          "Re-learn or forget any song from the setlist; your scores stay.",
          "RECORD in STUDIO: riff over any song and everything you play is written down. Save the take you like as a version, with Hard, Medium and Easy made from it and, if you ask, notes lined up to the beat.",
          "A chart editor in STUDIO (EDIT IT on a song's pages): step through the song on the highway, toggle notes with your keyboard or guitar, add sustains, hammer-ons and open notes, undo anything, play from any spot and TEST FROM HERE. Saving keeps the edit as a version. It edits the chart, never the music.",
        ],
      },
      {
        area: "Stage",
        items: [
          "A low-poly concert crowd that bounces at the knees to the beat, and erupts at streaks, Surge, solos and the ending.",
          "A band on the deck (guitar, vocals, bass, and drums on a riser) that plays to the beat and reacts to how you play.",
          "Real crowd recordings, freely licensed and credited: a murmur, cheers, a roar, and end-of-set applause that follows how you played.",
          "Surge looks electric: lightning crawls along the runway's edges and arcs between the lanes, an energy grid glows under the board, hits crackle, and turning it on sends a charge racing up the highway with a zap. It falters as the meter runs out. Lighter on LOW, a steady glow with highway effects off.",
          "The stage on riffover.com matches: Surge's lightning, arcs, energy grid and charge front play on the website's highway too, and its in-song card drops centre banners for a streak box that pops with a \"25 STREAK\" tag and a multiplier that doubles to 8× in Surge blue.",
          "Settings → GRAPHICS: LOW, MEDIUM and HIGH presets, and AUTO, which picks one for your PC. LOW holds 60 fps at 1080p on laptop integrated graphics, with plenty to spare.",
          "Your controller is read 240 times a second whatever the frame rate, so timing is judged the same at 30 fps as at 144.",
          "Settings → DISPLAY → SYNC: VSync, off, or VARIABLE REFRESH for G-SYNC and FreeSync screens, which shows each frame the moment it's drawn, held just under your screen's refresh rate: no tearing and no waiting.",
        ],
      },
      {
        area: "Menus",
        items: [
          "The main menu is PLAY, STUDIO and EXPLORE: songs Riffover knows, charts for songs it doesn't know yet, and charts other people made.",
          "STUDIO is where new charts start: CREATE has AUTO CHART and GET CHART for what's playing, and only STUDIO shows what your music app is playing.",
          "Charting a song again makes a new version and keeps the one you had. YOUR CHARTS in STUDIO lists every version: pick the one PLAY uses, delete the ones you don't need, and see the space each takes.",
          "Scores are kept per version, and a song's best says which version it was set on, so a higher score on an older version stays visible.",
          "EXPLORE's ON THIS PC tab lists everything Riffover keeps on your PC, biggest first, with its size and the total: play it, open its versions, or delete it (press twice) with a mouse, keyboard, guitar or controller.",
          "In EXPLORE, Enter (or Green) opens a song's buttons instead of playing it straight away: choose PLAY, VERSIONS, DELETE and the rest, press one, or go back to the list.",
          "STUDIO's versions can all be deleted now, after a confirmation: deleting the one in use switches to the newest other version, and deleting the only version removes the song.",
          "A new look: buttons, cards and the HUD share Riffover's cut corners.",
          "Long menus scroll, following your focus, so Settings never runs under the footer.",
        ],
      },
      {
        area: "Controllers",
        items: [
          "Xbox 360 guitars work with no setup; anything else maps in a ten-second binding wizard.",
          "Xbox One and Series guitars through their dongle, with tilt and whammy. Tested on the PDP Riffmaster.",
        ],
      },
      {
        area: "Music apps",
        items: [
          "Follows any app in Windows' media controls.",
          "On Linux too: any player in your desktop's media controls, heard through PulseAudio or PipeWire, so AUTO CHART and playing along with your music app work there.",
          "And on a Mac: desktop players that let other apps control them, heard with macOS's own screen and audio capture (AUTO CHART needs macOS 13 or later). macOS asks once before Riffover may control your player, and before it may hear it.",
          "Charts and scores belong to the song, not the app, so a song learned in one app plays from another.",
        ],
      },
      {
        area: "Builds",
        items: [
          "Pre-alpha dev builds for Windows, straight from the work in progress: an installer (per user, no admin) and a portable zip.",
          "Pre-alpha dev builds for macOS (Apple silicon and Intel) and Linux too. Free songs, community charts with their music, RECORD, EDIT, publishing, local and online multiplayer, friends, drum kits and accounts all work there; and so does STUDIO with your music app. Xbox One and Series guitars through their wireless dongle are Windows-only.",
          "The download page offers your system's build first, with the others listed. It suggests $10 to support Riffover right at the button, on through to the download, and Download free sits beside it: the file, straight away.",
          "The installed game updates itself: UPDATE shows up on the main menu when a newer build is out.",
          "The title screen says which development build you're on, and which controller it sees.",
          "LEARN TO PLAY: a three-minute tutorial for guitar, keyboard or drums. Short lessons with tips as you play, then a short song you can't fail. It's offered after the first-time setup, and it's in Settings → HELP.",
          "One interface for monitors and TVs: small text is bigger and brighter on every screen, so you can read it from the couch.",
          "First-time setup: pick how the game fills your screen, test your controller, and calibrate. Skip any of it, and run it again from Settings → HELP.",
          "Settings → DISPLAY: fullscreen, borderless or a window, and which monitor or TV the game opens on.",
          "REPORT A PROBLEM (Settings → HELP, or F1 on the main menu): tell us what went wrong from inside the game. It sends your words, the game's log, your controllers and settings, only when you press SEND.",
          "Crash reports: when the game crashes or hits an error it sends a report (the error, the build, your system and screen; never your account, songs or files) so it gets fixed. Settings → PRIVACY → CRASH REPORTS turns them off.",
          "Usage counts: once a day the game counts that it was opened and that a song was played (the build and your system; no ID, and never your account, songs or files). Settings → PRIVACY → USAGE COUNTS turns them off.",
        ],
      },
      {
        area: "Explore",
        items: [
          "Free, openly licensed songs that play inside Riffover, with their credits, plus charts other players shared.",
          "GET CHART in STUDIO: charts made for the song playing in your music app, no typing.",
          "Add any song source in Settings → SONGS & MUSIC → EXPLORE SOURCES, or with a riffover://add-source link. The source protocol is open.",
          "Search that forgives typos, and browsing with just a guitar.",
          "Riffover's free songs all come with hand-made charts, and only charts that play as charted are listed.",
          "Share songs and charts on riffover.com; they're listed once they're reviewed.",
          "Says plainly when a source can't be reached; everything you already have keeps working.",
          "Settings → SONGS & MUSIC → EXPLORE SOURCES → LOCAL PROXY lets Explore go through a proxy on your own network (office networks, VPN tools). It's off unless you turn it on.",
          "Rate a chart 👍 or 👎 once you've finished a run of it, signed in. Explore on riffover.com shows each chart's share and count, and can sort by Top rated.",
          "PUBLISH in STUDIO, signed in: put a take you recorded or a chart you edited on Explore, the chart only, never audio. Publish a newer version and the same listing updates. AUTO CHART versions stay private.",
          "UPDATE AVAILABLE on charts you got from Explore when whoever shared them puts out a newer version, in EXPLORE and ON THIS PC. UPDATE gets it in place and your scores stay.",
        ],
      },
      {
        area: "Your stuff",
        items: [
          "Charts from your community songs folder (song.ini with notes.chart or notes.mid, and .sng) join your setlist.",
          "Songs, charts, scores and settings live in %APPDATA%\\Riffover, as plain files.",
          "The crowd meter: miss too much and the song fails. Easy is forgiving, and NO FAIL in Settings plays every song through.",
          "Community drum charts with pro cymbals, accents, ghost notes, fills, rolls and Expert+ (double kick).",
          "DELETE SONG in STUDIO removes a song with every version in one go. Anything that can't be undone asks first in a dialog that says what goes and what stays, with CANCEL selected.",
        ],
      },
      {
        area: "Accounts",
        items: [
          "Optional accounts on riffover.com: a profile, an avatar, and friends to follow.",
          "Sign the game in with a code (Settings → ACCOUNT), from your browser or a QR code on your phone. No password in the game.",
          "Signed in, each run uploads as a replay in the background and the server judges it again, for verified scores on every song's leaderboard.",
          "Offline, replays wait on your PC and upload later. Signed out, nothing changes: your scores stay on your PC.",
          "Badges on your riffover.com profile: SUPPORTER for chipping in to support development (optional; the game is free), PRE-ALPHA PLAYER for joining now, and PUBLISHER for a chart approved on Explore.",
        ],
      },
      {
        area: "Website",
        items: [
          "Report a bug in the footer opens a short form right on the page: what happened, your email if you'd like a reply, and a screenshot if it helps.",
          "riffover.com tells the whole story: a Bring the band section for local and online multiplayer, drum kits, CALIBRATE and the timing windows, electric Surge and AUTO SURGE, RECORD, the editor and PUBLISH, Open in Riffover, and profiles with badges.",
        ],
      },
    ],
  },
];

export const latest = releases[0];
