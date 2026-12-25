import { lanes } from "./site";

/**
 * The Features page, as five chapters (PLAY, TOGETHER, FIND, MAKE, YOURS: playing, playing with friends, then the game's EXPLORE and STUDIO, then what stays yours). Each has one or two hero features shown beside a
 * mock of the game's screen (`visual`, drawn in components/sections/Features.tsx) and a short list of the rest.
 * Show.tsx on the home page and the How it works chapters say the same things; keep them in step.
 */
export type FeatureVisual = "stage" | "surge" | "band" | "room" | "learn" | "record" | "catalog" | "getchart" | "files" | "results";

export type FeatureChapter = {
  id: "play" | "together" | "make" | "find" | "yours";
  label: string;
  color: string;
  title: string;
  /** One line for the chapter index at the top of the page. */
  pitch: string;
  intro: string;
  heroes: { visual: FeatureVisual; eyebrow: string; title: string; body: string }[];
  more: { title: string; line: string }[];
  stats?: { value: string; label: string }[];
};

export const featuresIntro =
  "Chart the songs your music app plays, or grab free ones from EXPLORE. Play them with up to three friends, on one PC or online. Record and edit charts of your own, publish them, and keep all of it on your PC.";

export const featureChapters: FeatureChapter[] = [
  {
    id: "play",
    label: "Play",
    color: lanes.green,
    title: "Any song. Your part.",
    pitch: "Chart what your music app plays. Play guitar, bass, drums or vocals.",
    intro: "If your music app plays it, Riffover can chart it. Pick a part and a difficulty, get counted in, and the band and the crowd come in with you.",
    heroes: [
      {
        visual: "stage",
        eyebrow: "Any song · guitar or drums",
        title: "Any song you can play",
        body: "Riffover follows along with your music app and charts whatever you pick, from deep cuts to this week's releases. Then pick your part and your difficulty: shred guitar on one track and hold down the beat on drums on the next. Each part keeps its own best scores. On songs whose chart has vocals, grab a microphone and sing, scored on pitch. Following your music app works on Windows, macOS and Linux, and free songs from EXPLORE and your own song folders play on all three.",
      },
      {
        visual: "surge",
        eyebrow: "Surge",
        title: "Nail the glow. Unleash Surge.",
        body: "Some phrases glow electric blue. Nail every note in them to charge your Surge meter, then tilt your guitar up (or hit Select, or Shift) to unleash it: double multiplier, lightning up both edges of the highway and arcs jumping between the lanes. Work the whammy on a glowing sustain for extra charge, or let AUTO SURGE fire it at the busiest stretch.",
      },
    ],
    more: [
      {
        title: "Real controllers",
        line: "Xbox 360 guitars and Xbox One and Series guitars like the PDP Riffmaster work with no setup, tilt and whammy included. Anything else takes a ten-second binding wizard.",
      },
      {
        title: "Drum kits",
        line: "USB-MIDI electronic kits and Xbox 360 drum controllers play by the standard drum notes, and BIND DRUMS fixes any pad that lands wrong. Not tested on a real kit yet.",
      },
      { title: "Or just a keyboard", line: "No controller? Guitar on A S D F G, drums on D F J K and Space." },
      {
        title: "Sing",
        line: "On songs whose chart has a lead vocal line, the lyrics scroll across the top and your pitch is scored in any octave. Microphones aren't tested with Riffover yet; the virtual singer shows how it plays.",
      },
      {
        title: "Timing you can feel",
        line: "CALIBRATE sets your audio and video offsets in under a minute, and timing windows tighten from ±100 ms on Easy to ±70 ms on Expert.",
      },
      { title: "Change difficulty mid-song", line: "Too hard? Pause, switch difficulty and carry on from the same spot." },
      {
        title: "Practice",
        line: "Loop a section, start from any section, and slow a song's own audio down to 50% at the same pitch.",
      },
      {
        title: "A stage that plays along",
        line: "A band on the deck plays the song with you while a low-poly crowd bounces to the beat, cheering in real recordings. Both erupt at your streaks, your Surge and a strong finish.",
      },
    ],
  },
  {
    id: "together",
    label: "Together",
    color: lanes.blue,
    title: "Bring the band. Wherever they are.",
    pitch: "Up to four players, on one PC or online with friends.",
    intro: "Every player gets their own highway, part, difficulty, score, Surge and crowd meter. Guitar, bass, drums and vocals, any mix. Sit together at one PC, or open a room and play from four.",
    heroes: [
      {
        visual: "band",
        eyebrow: "On one PC · up to 4 players",
        title: "Pass out the controllers",
        body: "On part select, another player presses Green or Start on their guitar, or Enter on the keyboard, and their panel opens. Each picks a part and a difficulty on their own controller, a drum kit starts on drums, and the song starts when everyone is ready. Drop out and the band plays on. Nobody has to sign in, and there's no setup.",
      },
      {
        visual: "room",
        eyebrow: "Online · up to 4 PCs",
        title: "Four PCs. One band.",
        body: "PLAY ONLINE opens a room with a short code (opening one takes a free Riffover account). Friends type it in, open your invite link or join from FRIENDS, and can join as guests without signing in. The host picks the song, everyone picks a part and sees the others', and the host starts it. Play as one BAND, with the band's results at the end, or HEAD TO HEAD, with scores side by side and a winner.",
      },
    ],
    more: [
      {
        title: "Friends in the game",
        line: "Signed in, FRIENDS on the main menu shows who's online, playing a song or in a room. JOIN THEIR ROOM takes one press.",
      },
      { title: "Invites", line: "INVITE TO MY ROOM asks a friend in. Their game asks them to join, for 10 minutes." },
      {
        title: "Who can join",
        line: "Friends and anyone with the code, or the code only. Rooms are never public: no matchmaking, no strangers.",
      },
      {
        title: "They get the song",
        line: "A friend without the host's pick gets it while the room waits: a free song from EXPLORE, or the host's imported song with its own audio. Only share songs you have the rights to share.",
      },
      {
        title: "Timing stays yours",
        line: "Each PC judges its own players against its own audio, so the network never touches your timing.",
      },
      { title: "Get back in", line: "Missed the start? JOIN THE SONG brings you in where it is. Crashed? REJOIN is waiting next launch." },
      {
        title: "Your friends' songs",
        line: "SHARE MY SONGS puts your songs folders in your friends' EXPLORE through Riffover's relay, no port forwarding. Only share songs you have the rights to share.",
      },
      {
        title: "Everyone's scores count",
        line: "Online, each signed-in player's run counts for their own account. Guests play too: the room's code is all they need.",
      },
    ],
  },
  {
    id: "find",
    label: "Find",
    color: lanes.yellow,
    title: "Find more to play.",
    pitch: "Free songs, shared charts, and the charts you already have.",
    intro: "Explore has free songs that play right inside Riffover, charts other players shared, and every song source you add.",
    heroes: [
      {
        visual: "catalog",
        eyebrow: "Explore",
        title: "Free songs, ready to play",
        body: "Browse free, openly licensed songs with hand-made charts that play right inside Riffover, no music app needed. Charts other players shared come from every source you've added, rated by the players who finished them.",
      },
      {
        visual: "getchart",
        eyebrow: "Studio · Get chart",
        title: "A chart for the song that's playing",
        body: "Playing something already? GET CHART in STUDIO finds charts made for that exact recording, best rated first, no typing needed.",
      },
    ],
    more: [
      {
        title: "Bring your charts",
        line: "Point Riffover at your songs folder (song.ini with notes.chart or notes.mid, or .sng files) and they join your setlist.",
      },
      { title: "Open in Riffover", line: "Find a song on riffover.com and send it straight to the game." },
      { title: "Any source you like", line: "Add any song source you like: the protocol is open." },
      { title: "On this PC", line: "Everything Riffover keeps, biggest first, so clearing space is one list." },
    ],
  },
  {
    id: "make",
    label: "Make",
    color: "#ff2e88",
    title: "Make the chart yours.",
    pitch: "AUTO CHART in one listen, RECORD your take, fix any note, PUBLISH it.",
    intro: "STUDIO turns the song that's playing into a chart, writes down what you play over it, fixes any chart note by note, and shares the one you're proud of.",
    heroes: [
      {
        visual: "learn",
        eyebrow: "Studio · Auto chart",
        title: "Studio learns in one listen",
        body: "Open STUDIO with a song playing, open CREATE and choose AUTO CHART. The first time through, Riffover tracks the beat, follows the melody up and down the neck for guitar, and picks out the kick, snare, hats and cymbals for drums. The second time, you play it.",
      },
      {
        visual: "record",
        eyebrow: "Studio · Record & edit",
        title: "Riff over it. Fix it.",
        body: "RECORD any song and play whatever you like: every strum, chord, hold, hammer-on and drum hit is written down, and the take you keep becomes your own chart. The chart editor fixes any chart right on the highway: step through the song, toggle notes with your keyboard or guitar, and test from any spot.",
      },
    ],
    more: [
      { title: "Every chart kept as a version", line: "Chart a song again and the one you had is kept. YOUR CHARTS picks the one PLAY uses." },
      { title: "Easier charts from your take", line: "Play it on Expert, and Hard, Medium and Easy are made from it." },
      { title: "Edits the chart, never the music", line: "The song plays from its own audio or your music app. Only the notes change." },
      {
        title: "Publish to Explore",
        line: "Signed in, PUBLISH a take or an edit with your name on it. Publish a newer version and the same listing updates.",
      },
    ],
  },
  {
    id: "yours",
    label: "Yours",
    color: lanes.orange,
    title: "Yours to keep.",
    pitch: "Your audio stays home, your files stay yours, scores count if you want.",
    intro: "Accounts are optional: play without signing in, and nothing expires. What you make lives on your PC, and the game is open source.",
    stats: [
      { value: "Never", label: "is your audio saved or uploaded. It's gone the moment the chart is built." },
      { value: "0", label: "accounts or API keys needed to learn and play songs." },
      { value: "60 fps", label: "at 1080p on LOW, on the graphics built into ordinary laptops." },
      { value: "240", label: "times a second Riffover reads your controller, whatever the frame rate." },
    ],
    heroes: [
      {
        visual: "files",
        eyebrow: "Plain files · open source",
        title: "Still yours if we go away",
        body: "Your charts, songs and scores are plain files on your PC, and the game is open source. Riffover reads what your computer already knows about your music and analyzes the audio right there. If our servers ever go away, Riffover keeps working, and says plainly what it can't reach.",
      },
      {
        visual: "results",
        eyebrow: "Optional account",
        title: "Scores that count",
        body: "Choose SIGN IN on the main menu, confirm the code in your browser, and each run uploads as a replay that our server judges again, so the leaderboards hold verified scores. You also get a profile with your stats, an avatar and badges, and friends you can see online and join in a room.",
      },
    ],
    more: [
      { title: "Runs on a laptop", line: "LOW, MEDIUM and HIGH graphics, and AUTO picks one for your PC." },
      { title: "Plays offline", line: "No online check to launch. Offline, replays wait on your PC and upload later." },
      { title: "Open source", line: "The whole game is open source: the code and every build are on GitHub." },
      { title: "Nothing that expires", line: "Your charts, songs and scores never expire, and none of them need an account." },
    ],
  },
];

/** How it works, in the order it happens. Each step sits under its visual in Steps.tsx. */
export const stepsIntro =
  "Riffover runs next to the music app you already use. Your app picks the song and plays it; Riffover learns it, then turns it into a show you play along to.";

export const steps = [
  {
    kicker: "Studio",
    title: "Play a song. Riffover listens.",
    body: "Play any song on your PC, in whatever app you use, then open CREATE in STUDIO and choose AUTO CHART. Riffover listens to it once, finds the beat, every hit and the shape of the melody, and writes a chart: the notes for guitar and for drums, at four difficulties.",
    points: [
      "Takes one play-through: let the song run to the end",
      "The audio stays on your PC and is thrown away once the chart is built",
      "Charts are saved; chart it again any time and the one you had is kept as a version",
    ],
  },
  {
    kicker: "Count-in",
    title: "Pick your part. Get counted in.",
    body: "Choose PLAY IT, then guitar or drums and a difficulty. Friends grab a controller and join, or join your room from their own PCs. Riffover pauses your music app, the crowd fires up, four clicks count you in, and your song comes back in on the downbeat.",
    points: [
      "Your music app is the backing track: the real song, at full sound",
      "Up to four players, on one PC or online, each on their own highway",
      "Four difficulties for each part, each with its own best scores",
    ],
  },
  {
    kicker: "Play",
    title: "Hit the notes on the beat.",
    body: "Notes ride down the highway in time with the song. Hit them as they cross the line, on a guitar controller or your keyboard, to build your multiplier. Nail the glowing phrases to charge Surge.",
    points: [
      "Keyboard: guitar on A S D F G, drums on D F J K and Space",
      "Xbox 360 and Xbox One/Series guitars work with no setup, and drum kits plug in",
      "Next time it's waiting in PLAY, already charted",
    ],
  },
];


/**
 * How it works, past the first song: the chapters under the three modes, starting with what most players do next
 * (call in the band, on one PC or online). Each has a small mock of the game's own screen in HowChapters.tsx (keyed by `screen`).
 */
export const howChapters = [
  {
    id: "band",
    screen: "parts",
    color: lanes.green,
    eyebrow: "Multiplayer · one PC",
    title: "Pass out the controllers.",
    body: "On part select, another player presses Green or Start on their guitar (or Enter on the keyboard, if player 1 is on a guitar) and their panel opens. Each picks an instrument and a difficulty on their own controller, and the song starts when everyone is ready. On stage, everyone gets their own highway, side by side.",
    points: [
      "Up to four players: guitar, bass, drums and vocals, any mix",
      "A drum kit is its own player, and starts on drums",
      "Each player has their own score, streak, Surge and crowd meter; drop out and the rest play on",
      "Extra players stay in for PLAY AGAIN, CHANGE PART and the next song",
    ],
    soon: null,
    link: { href: "/docs/getting-started#local-multiplayer", label: "Local multiplayer" },
  },
  {
    id: "online",
    screen: "room",
    color: lanes.blue,
    eyebrow: "Multiplayer · online",
    title: "Open a room. Send the code.",
    body: "Choose PLAY, then PLAY ONLINE and OPEN A ROOM. You get a short code like 4FX-HPW: friends type it in, open your invite link, or join from FRIENDS. The host picks the song, everyone picks a part and sees the others', and the host presses START THE SONG. Play as one BAND, or HEAD TO HEAD with scores side by side and a winner.",
    points: [
      "Up to four players across up to four PCs, and one PC can bring more than one",
      "A friend who doesn't have the host's pick gets it while the room waits: a free song from EXPLORE, or the host's imported song with its own audio",
      "Opening a room needs a free account; joining with a code works as a guest",
      "Each PC judges its own players against its own audio, so the network never touches your timing",
      "Missed the start? JOIN THE SONG. Game closed? REJOIN next time it starts",
    ],
    soon: "Signed in, FRIENDS on the main menu shows who's online, playing a song or in a room. JOIN THEIR ROOM takes one press, and INVITE TO MY ROOM asks a friend into yours. Rooms are never public.",
    link: { href: "/docs/getting-started#online-play", label: "Play online" },
  },
  {
    id: "studio",
    screen: "versions",
    color: lanes.red,
    eyebrow: "Studio · Your charts",
    title: "Chart it again. Keep the one you love.",
    body: "Every time you AUTO CHART a song, the chart it had is kept as a version. Newer isn't always better, so YOUR CHARTS shows every version with how it was made and the space it takes: choose USE THIS ONE on the one PLAY should use, and delete the ones you don't need.",
    points: [
      "Scores are kept per version, and the song's best says which version it was set on",
      "Deleting asks first; deleting a song's last version removes the song",
      "RECORD a take over the song and save it as a version too",
      "GET CHART instead, when a source already has a chart for that recording",
    ],
    soon: "Signed in, PUBLISH a take or an edit to Explore with your name on it. Publish a newer version and the same listing updates.",
    link: { href: "/docs/getting-started", label: "Getting started" },
  },
  {
    id: "record",
    screen: "editor",
    color: lanes.orange,
    eyebrow: "Studio · Record & edit",
    title: "Riff over any song. Then fix every note.",
    body: "RECORD plays a song from the top and writes down everything you play: strums, chords, holds, hammer-ons and pull-offs, or every drum hit. Nothing is judged, so try again as often as you like and keep the take you love as a version. Then EDIT IT opens any chart on the highway itself, with the strike line as your cursor: step through the song, toggle gems with your frets, and test from any spot.",
    points: [
      "Hard, Medium and Easy are made from your Expert, and notes line up to the beat only if you ask",
      "Snap from quarter notes to 1/32, sustains, open notes and hammer-ons, and undo for everything",
      "TEST FROM HERE plays the spot for real, without failing",
      "It edits the chart, never the music: the song plays from its own audio or your music app",
    ],
    soon: null,
    link: { href: "/docs/getting-started", label: "Getting started" },
  },
  {
    id: "explore",
    screen: "explore",
    color: lanes.blue,
    eyebrow: "Explore",
    title: "Find songs. Pick the best chart. Clear space.",
    body: "Explore is where songs come from and where you manage them. CATALOG has free, openly licensed songs that play right inside Riffover, and every source you add brings its own charts. Choose a song to open its buttons: get it, play it, switch source or delete it.",
    points: [
      "Open in Riffover on riffover.com sends a song straight to the game",
      "Several charts for the song that's playing? The best rated comes first",
      "ON THIS PC lists everything Riffover keeps, biggest first, with what each takes",
      "Mouse, keyboard, guitar or controller: every button works with all of them",
    ],
    soon: null,
    link: { href: "/explore", label: "Browse Explore" },
  },
  {
    id: "scores",
    screen: "results",
    color: lanes.yellow,
    eyebrow: "After the run",
    title: "Prove your score. Rate the chart.",
    body: "Sign the game in with a code (an account is optional) and every run uploads as a replay that our server judges again, so the leaderboards hold verified scores. Finish a run and you can rate the chart: GOOD CHART or BAD CHART, so the next player picks the best one.",
    points: [
      "A profile with your stats and badges, and friends you can see online",
      "Only players who finished a chart can rate it",
      "Ratings rank by confidence: a couple of votes can't beat hundreds",
      "Signed out, your scores stay on your PC as always",
    ],
    soon: null,
    link: { href: "/leaderboards", label: "Leaderboards" },
  },
  {
    id: "yours",
    screen: "files",
    color: lanes.green,
    eyebrow: "Yours either way",
    title: "Plain files on your PC. Accounts optional.",
    body: "Your charts, versions, songs and scores are plain files you can back up, move or open in other tools. Playing needs no sign-in and no API keys, and your audio is analyzed on your PC and never uploaded. If Riffover's servers ever go away, the game keeps working and says plainly what it can't reach.",
    points: ["The game is open source", "Point it at your own songs folder and those charts join your setlist"],
    soon: null,
    link: { href: "/docs/works-without-riffover", label: "Works without us" },
  },
] as const;

export const worksWith = [
  { label: "Any music on your computer", sub: "On Windows, macOS and Linux", icon: "disc" },
  { label: "Windows, macOS & Linux", sub: "Pick yours on the download page", icon: "window" },
  { label: "Guitars & drum kits", sub: "Xbox guitars with no setup; USB-MIDI kits, still untested", icon: "guitar" },
  { label: "Your keyboard", sub: "Guitar on A S D F G, drums on D F J K", icon: "keys" },
] as const;

export const requirements = [
  {
    label: "Windows, macOS or Linux",
    sub: "Windows 10 (2004 or later) or 11; macOS 11 or later, Apple silicon or Intel; or Linux (x86_64). AUTO CHART on a Mac needs macOS 13 or later.",
    short: "Windows 10 (2004+) or 11, macOS 11+, Linux x86_64",
  },
  {
    label: "Music to play along with",
    sub: "Any app Riffover can follow that reports a song position: on Windows and Linux, any app in the media controls; on a Mac, desktop players. Desktop players work best, browser players are hit or miss. Everywhere, songs that come with their own audio, like the free ones on Explore.",
    short: "Your music app; desktop players work best",
  },
  {
    label: "Laptop graphics are enough",
    sub: "LOW holds 60 fps at 1080p on Intel UHD-class integrated graphics. AUTO picks a preset for your PC.",
    short: "LOW holds 1080p60 on Intel UHD-class integrated graphics",
  },
  { label: "A keyboard or a guitar controller", sub: "Xbox 360 and Xbox One/Series guitars work out of the box. USB-MIDI drum kits are read too, untested so far.", short: "Xbox 360 and One/Series guitars work out of the box" },
];

export type Faq = { q: string; a: string };

export const costQuestion = "What does it cost?";

/** The cost answer when support is switched off (no Stripe key): see lib/server/payments.ts. */
export const costAnswerFree =
  "Nothing. Riffover is free and open source, and every build on GitHub is free to download.";

export const faqs: Faq[] = [
  {
    q: costQuestion,
    a: "Nothing. The download is free and it's the whole game: Riffover is open source, and the code and every build on GitHub are free. If you'd like to support development, the download page suggests $10 as optional support, with Download free right beside it. Support unlocks nothing in the game; it keeps development going and puts a SUPPORTER badge on your profile.",
  },
  {
    q: "Is it finished?",
    a: "Not even close, and we'd rather you knew before you download. Riffover is pre-alpha. What's out now are unstable development builds, cut straight from the work in progress with nobody testing them by hand first. That's earlier than early access. Expect bugs, missing features and things that change between builds. They're unsigned, so Windows SmartScreen may warn you (choose More info, then Run anyway). The installed version updates itself from the main menu, and your songs, scores and settings stay put.",
  },
  {
    q: "How is Riffover different from other rhythm games?",
    a: "Three ways. You play the music you already love: if your music app plays it, Riffover can chart it in one listen, so the setlist is your library, not one someone picked for you. You play it together: up to four players on one PC, or online in a room with friends on their own PCs. And you make charts, not just play them: RECORD a chart by playing along, fix any note in the editor, and PUBLISH it to EXPLORE. Underneath all of it, the game stays yours: accounts are optional, there's no online check to launch, and it keeps working if our servers go away.",
  },
  {
    q: "What are PLAY, EXPLORE and STUDIO?",
    a: "The three ways into the game. PLAY is your setlist: every song Riffover knows, ready to pick a part and go, and PLAY ONLINE plays one with friends on their own PCs. EXPLORE is for finding and managing songs: free songs that play right in Riffover, charts from every source you've added (rated by the players who finished them), and ON THIS PC, everything Riffover keeps, biggest first, to clear space. STUDIO is where songs it doesn't know yet become charts: play one in your music app, open CREATE and choose AUTO CHART, or GET CHART when a source already has one for that recording. Every chart you make is kept as a version, so charting again never loses the one you had: YOUR CHARTS lets you pick the version you play and delete the rest. STUDIO is also the only screen that shows what your music app is playing. RECORD lets you riff over any song: Riffover writes down everything you play, and the take you save becomes your own chart, with Hard, Medium and Easy made from it. EDIT IT opens a chart in the editor, right on the highway: step through the song, toggle notes with your keyboard or guitar, play it from any spot and test it, then save the edit as a version. It edits the chart, never the music. Signed in, PUBLISH puts a take or an edit on Explore (the chart only, never audio); publish a newer version and the same listing updates, and players who got it see UPDATE AVAILABLE.",
  },
  {
    q: "Will it run on my PC?",
    a: "Probably. Riffover is built to run on the graphics built into ordinary laptops: on the LOW preset it holds 60 fps at 1080p on Intel UHD-class integrated graphics, the slowest chip we've measured. GRAPHICS starts on AUTO, which measures your PC while the stage plays and picks LOW, MEDIUM or HIGH. Your timing never depends on the frame rate: Riffover reads your controller 240 times a second whatever it's drawing, so notes are judged the same at 30 fps as at 144. The measured numbers are in the docs under Graphics and requirements.",
  },
  {
    q: "Which music apps work?",
    a: "Riffover plays along with whatever's playing. On Windows it works with any app that shows up in Windows' media controls (the panel that pops up when you press a media or volume key) and reports where the song is; on Linux, any app in your desktop's media controls; on a Mac, desktop players that let other apps control them (macOS asks you first). Desktop players work best. Browser players are hit or miss: many don't report the song's position, and Riffover tells you when an app can't be used. To get going: play a song through your speakers or headphones, open Riffover, then STUDIO, open CREATE and choose AUTO CHART.",
  },
  {
    q: "Is Riffover affiliated with any music service?",
    a: "No. Riffover is an independent game by Flagon, Inc., not affiliated with or endorsed by any music service or app. It doesn't use any service's API and never touches your accounts. It reads the \"now playing\" information your system already shows in its media controls (on a Mac, what the player tells other apps), and sends the same play and pause commands as your keyboard's media keys.",
  },
  {
    q: "Does my audio get uploaded anywhere?",
    a: "Only if you upload it yourself. AUTO CHART listens to the song on your PC, holds the audio in memory while it analyzes it, and drops it the moment it's done, whether or not a chart came out of it: it's never saved or sent anywhere. The charts you make stay on your PC as small files until you choose to share one. Uploading to Explore on this site is separate and always your choice: charts are welcome for any song, but audio is only accepted when it's your own work or openly licensed for sharing, and you confirm that before anything is sent.",
  },
  {
    q: "Do I need an account?",
    a: "Not to play. Learning songs, playing them, getting songs and charts from Explore and keeping your scores all work without signing in. An account on riffover.com is optional: it gives you a profile and an avatar, friends you can see online and join, verified scores on the leaderboards, opening online rooms, sharing your songs with friends, and sharing songs and charts on Explore. To put your runs on the boards, choose SIGN IN on the game's main menu (or in Settings, under ACCOUNT) and confirm the code in your browser. It uploads a replay of each run, and our server judges it again. Playing with friends on one PC needs no account, and neither does joining a friend's online room with its code.",
  },
  {
    q: "Why does it pause my song?",
    a: "So it can count you in. When you play a song Riffover knows, it pauses your music app for a few seconds while the crowd fires up, then resumes right on the beat with the highway already rolling.",
  },
  {
    q: "Which guitars work?",
    a: "Xbox 360 guitars (wired, or wireless through a 360 receiver) and Xbox One and Series guitars (through the dongle that comes with them) work with no setup. We play on a PDP Riffmaster, Xbox & PC edition, and Riffover reads its tilt and whammy too. Most other guitars show up as regular game controllers: press B on the title screen and follow the binding wizard. Click into the game window first; Windows only sends controller input to the window in front. On a keyboard, the frets are A S D F G.",
  },
  {
    q: "Can I play drums?",
    a: "Yes. Every song you learn gets a drum part too: kick, snare, hi-hat, toms and cymbals, at four difficulties. Play it on the keyboard with D F J K for the pads and Space for the kick, or on a drum kit. Community drum charts play too, with their pro cymbals, accents and ghost notes drawn on the highway, fills, rolls and Expert+ (double kick). USB-MIDI electronic kits and drum controllers for Xbox 360 are read too, and Settings → BIND DRUMS fixes any pad that lands on the wrong lane, though none has been tested on a real kit yet. Songs you learned before drums arrived need a re-learn to get a drum part.",
  },
  {
    q: "Can I play with friends on one PC?",
    a: "Yes, up to four of you. On part select, each extra player presses Green or Start on their guitar (or Enter on the keyboard, if player 1 is on a guitar) and picks their own part and difficulty: guitar, bass, drums and vocals, any mix. A drum kit is its own player. Everyone gets their own highway, score, Surge and crowd meter, and a player who drops out leaves the rest playing. Nobody has to sign in. If player 1 is signed in, their run counts for their account; everyone else's scores are kept on that PC.",
  },
  {
    q: "How does online play work?",
    a: "Choose PLAY, then PLAY ONLINE, and open a room (that needs a free Riffover account). Send friends its code or invite link, or invite them from FRIENDS; they join from their own PCs with the free download, no account needed. Up to four players across up to four PCs, any mix of guitar, bass, drums and vocals. The host picks the song and sets MODE: one BAND with the band's results at the end, or HEAD TO HEAD with scores side by side and a winner. A friend who doesn't have the song gets it while the room waits: a free song from Explore, or the host's imported song with its own audio, sent from the host's PC (only share songs you have the rights to share). A song played over a music app is never sent, so everyone needs it in their own music app. Everyone picks a part and sees the others', and the host starts the song. Missed the start? JOIN THE SONG brings you in where it is. If the game closes while you're in a room, it offers REJOIN the next time it starts. Each signed-in player's run counts for their own account.",
  },
  {
    q: "Does playing online make my timing worse?",
    a: "No. Each PC judges its own players against the music coming out of its own speakers, exactly as it does offline, and only shares the results. Your hits never cross the network to be judged, so a slow connection can only make a friend's highway update a moment late. Nothing about your own run waits on the network.",
  },
  {
    q: "Who can join my room?",
    a: "Only people you let in. Rooms are for friends: there's no matchmaking, no public rooms and no chat. WHO CAN JOIN MY ROOMS (on the room's page, and in Settings → PRIVACY) is FRIENDS + CODE, where friends join in one press from their FRIENDS list and anyone else needs the code, or CODE ONLY. Signed in, FRIENDS on the main menu shows which friends are online, playing a song or in a room: JOIN THEIR ROOM takes one press, and INVITE TO MY ROOM asks a friend into yours. Only friends see whether you're online, and Settings → PRIVACY → SHOW FRIENDS I'M ONLINE turns it off.",
  },
  {
    q: "The notes feel early or late. What do I do?",
    a: "Run Settings → CALIBRATION → CALIBRATE: strum along to clicks, then to a gem crossing the line with the sound off, and Riffover sets your audio and video offsets in about a minute. Nothing starts until you press START, so take your time with the instructions. On a TV, turn on its game mode first. After a song, FIX MY TIMING sets the offset from how your hits landed, and [ and ] nudge it while you play (hold Shift for bigger steps). Bluetooth headphones add a lot of delay; wired is best.",
  },
  {
    q: "Are the charts as good as hand-made ones?",
    a: "Not yet, and we'd rather be upfront about it. Generated charts nail the rhythm and follow the melody's shape, but they don't always pick out the guitar part in a dense mix. They get better every build, and every chart records which version of the charter made it, so Riffover can tell you when re-learning a song would give you a better one. And you can fix one yourself: EDIT IT opens any chart in the editor, right on the highway, or RECORD the part as you play it and keep that as your chart. You don't have to generate your own, either: GET CHART and Explore in the game find charts other players shared or hand-tuned, and community charts from your songs folder play too.",
  },
  {
    q: "Can I get a chart without learning the song?",
    a: "Yes. While a song plays in your music app, STUDIO shows GET CHART when any of your sources has a chart for that exact recording: pick it and play. EXPLORE browses everything your sources list, with the guitar alone (no typing). Charts other players share on riffover.com show up there once they're reviewed.",
  },
  {
    q: "Can I make or fix a chart myself?",
    a: "Yes, inside the game. RECORD (in STUDIO's CREATE, or RECORD OVER IT on a song's pages) plays the song and writes down everything you play, judged by nobody: keep the take you like as a version, with Hard, Medium and Easy made from it. EDIT IT opens any chart in the editor on the highway: step through the song at the snap you pick, toggle notes with your keyboard or guitar, add sustains, open notes and hammer-ons, undo anything, and TEST FROM HERE. The editor changes the chart, never the music: songs with their own audio play it, and anything else plays in your music app. Every save is a new version, so the chart you had is never lost.",
  },
  {
    q: "Can I use charts I already have?",
    a: "Yes. Riffover reads the song folders the rhythm-game charting community already uses: song.ini with notes.chart or notes.mid, and .sng files. Choose Settings, then Songs folder, and point it at yours. They join your setlist with what their charters put in: every part and difficulty including Expert+, star power (as Surge), solos, tap and forced notes, and pro drums. Play along with the same song in your music app, or set SONG AUDIO to the song's own audio when the folder has it. Riffover reads the originals where they are and never changes them. See importing charts in the docs.",
  },
  {
    q: "Can I add other song sources?",
    a: "Yes. Riffover's own listings are just one source. Add others in Settings, under Sources, or by opening a riffover://add-source link (the game asks first). Anyone can run a source with the open source protocol in our docs. Riffover doesn't vet or limit which sources you add; each one shows its name and license on every result, and openly licensed songs are marked free to download and keep.",
  },
  {
    q: "Can I share my songs with friends?",
    a: "Yes. Signed in, turn on Settings → SONGS & MUSIC → SHARE MY SONGS and your songs folders go to your friends through Riffover, with no port forwarding and nothing to set up on their side. People who follow you see your songs in their EXPLORE, and anyone you give YOUR SHARE CODE can add it as a source. The song server that does the sharing is a separate download, and the game asks before it gets it. Sharing runs only while Riffover is open. Only share songs you have the rights to share.",
  },
  {
    q: "What happens if Riffover's servers go down?",
    a: "You keep playing. No account is needed to play and there's no online check to launch, so learned charts, downloaded songs, imported charts and scores all keep working. Replays for the leaderboards wait on your PC and upload later. Online parts like Explore, online rooms, friends and shared songs say plainly that they can't reach Riffover instead of breaking, and you can add other sources. We agree with Stop Killing Games: a game you have should keep working after its makers stop supporting it.",
  },
  {
    q: "Can I fail a song?",
    a: "Yes. The crowd meter on the highway's rail fills as you hit notes and drains when you miss; let it empty and the crowd gives up on you. Turn on NO FAIL in Settings to play every song to the end while you learn it.",
  },
  {
    q: "Where are my songs and scores saved?",
    a: "In a plain folder on your PC: %APPDATA%\\Riffover on Windows. Charts, downloaded songs, scores and settings all live there and survive updates and uninstalls. Back it up or copy it to another PC whenever you like.",
  },
  {
    q: "Mac? Linux? Phones?",
    a: "Riffover has pre-alpha builds for Windows, macOS and Linux, and the aim is every system, phones and tablets included. Everything plays on all three: PLAY, EXPLORE's free songs and community charts, RECORD, the editor, local and online multiplayer, friends, drum kits and accounts, and STUDIO with your music app: AUTO CHART, recording over what's playing, and PLAY IT along with it. On a Mac, AUTO CHART needs macOS 13 or later, and macOS asks once before Riffover may control your player and hear it.",
  },
];
