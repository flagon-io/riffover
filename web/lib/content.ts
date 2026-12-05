import { lanes } from "./site";

export const features = [
  {
    color: lanes.green,
    title: "Any song you can play",
    body: "If your music app plays it, it's playable. Riffover follows along and charts whatever you pick, from deep cuts to this week's releases.",
  },
  {
    color: lanes.red,
    title: "Learns in one listen",
    body: "The first time through, Riffover tracks the beat, follows the melody up and down the neck for guitar, and picks out the kick, snare, hats and cymbals for drums. The second time, you play it.",
  },
  {
    color: lanes.yellow,
    title: "Guitar or drums, every song",
    body: "Pick a song, pick your part, then pick your difficulty. Shred guitar on one track and hold down the beat on drums on the next. Each part keeps its own best scores. Vocals are on the way.",
  },
  {
    color: lanes.blue,
    title: "Surge",
    body: "Some phrases glow electric blue. Nail every note in them to charge your Surge meter, then tilt your guitar up (or hit Select, or Shift) to unleash it: double multiplier and a highway that crackles. Work the whammy on a glowing sustain for extra charge.",
  },
  {
    color: lanes.orange,
    title: "Real controllers",
    body: "Xbox 360 guitars and Xbox One and Series guitars like the PDP Riffmaster work with no setup, tilt and whammy included. Anything else takes a ten-second binding wizard. No controller? Guitar on A S D F G, drums on D F J K and Space.",
  },
  {
    color: "#ff2e88",
    title: "Your audio stays home",
    body: "Learning and playing songs needs no account and no API keys. Riffover reads what Windows already knows about your music and analyzes the audio on your PC. That audio is never saved or uploaded, and it's gone the moment the chart is built.",
  },
];

/** How it works, in the order it happens. Each step sits under its visual in Steps.tsx. */
export const stepsIntro =
  "Riffover runs next to the music app you already use. Your app picks the song and plays it; Riffover learns it, then turns it into a show you play along to.";

export const steps = [
  {
    kicker: "Learn",
    title: "Play a song. Riffover listens.",
    body: "Play any song on your PC, in whatever app you use, and choose Learn. Riffover listens to it once, finds the beat, every hit and the shape of the melody, and writes a chart: the notes for guitar and for drums, at four difficulties.",
    points: [
      "Takes one play-through: let the song run to the end",
      "The audio stays on your PC and is thrown away once the chart is built",
      "Charts are saved, so you only learn a song once",
    ],
  },
  {
    kicker: "Count-in",
    title: "Pick your part. Get counted in.",
    body: "Choose Play, then guitar or drums and a difficulty. Riffover pauses your music app, the crowd fires up, four clicks count you in, and your song comes back in on the downbeat.",
    points: [
      "Your music app is the backing track: the real song, at full sound",
      "Four difficulties for each part, each with its own best scores",
    ],
  },
  {
    kicker: "Play",
    title: "Hit the notes on the beat.",
    body: "Notes ride down the highway in time with the song. Hit them as they cross the line, on a guitar controller or your keyboard, to build your multiplier. Nail the glowing phrases to charge Surge.",
    points: [
      "Keyboard: guitar on A S D F G, drums on D F J K and Space",
      "Xbox 360 and Xbox One/Series guitars work with no setup",
      "Next time, the song is already charted: pick it and play",
    ],
  },
];

export const stepsNote =
  "Pre-alpha: charts are generated, not hand-made. They nail the rhythm and follow the melody, but in a busy mix they don't always pick out the guitar part. They get better every build, and Riffover offers a re-learn when a newer version can chart a song better.";

export const worksWith = [
  { label: "Any music on your PC", sub: "Whatever's playing in Windows' media controls", icon: "disc" },
  { label: "Windows 10 & 11", sub: "macOS and Linux planned", icon: "window" },
  { label: "Guitar controllers", sub: "Xbox 360, Xbox One & Series, or bind any", icon: "guitar" },
  { label: "Your keyboard", sub: "Guitar on A S D F G, drums on D F J K", icon: "keys" },
] as const;

export const requirements = [
  { label: "Windows 10 or 11", sub: "macOS and Linux are planned", short: "macOS and Linux are planned" },
  {
    label: "Music playing on your PC",
    sub: "Any app that shows up in Windows' media controls with a song position. Desktop players work best; browser players are hit or miss.",
    short: "Any app in Windows' media controls; desktop players work best",
  },
  { label: "A keyboard or a guitar controller", sub: "Xbox 360 and Xbox One/Series guitars work out of the box. Drum kits are coming.", short: "Xbox 360 and One/Series guitars work out of the box" },
];

export type Faq = { q: string; a: string };

export const faqs: Faq[] = [
  {
    q: "What does it cost?",
    a: "Riffover is open source, so the code and builds on GitHub are free for anyone. It's also coming to Steam at a pocket-change price, for anyone who wants their library in one place (or just wants to chip in).",
  },
  {
    q: "Is it finished?",
    a: "Not even close, and we'd rather you knew before you download. Riffover is pre-alpha. What's out now are unstable development builds, cut straight from the work in progress with nobody testing them by hand first. That's earlier than early access. Expect bugs, missing features and things that change between builds. They're unsigned, so Windows SmartScreen may warn you (choose More info, then Run anyway). The installed version updates itself from the main menu, and your songs, scores and settings stay put.",
  },
  {
    q: "Which music apps work?",
    a: "Riffover plays along with whatever's playing on Windows. It works with any app that shows up in Windows' media controls (the panel that pops up when you press a media or volume key) and reports where the song is. Desktop players work best. Browser players are hit or miss: many don't report the song's position, and Riffover tells you when an app can't be used. To get going: play a song through your speakers or headphones, open Riffover, and choose Learn.",
  },
  {
    q: "Is Riffover affiliated with any music service?",
    a: "No. Riffover is an independent game by Flagon, Inc., not affiliated with or endorsed by any music service or app. It doesn't use any service's API and never touches your accounts. It reads the \"now playing\" information Windows already shows in its media controls, and sends the same play and pause commands as your keyboard's media keys.",
  },
  {
    q: "Does my audio get uploaded anywhere?",
    a: "No. The learn pass listens to the song on your PC, holds the audio in memory while it analyzes it, and drops it the moment it's done, whether or not a chart came out of it. It never writes that audio to disk or sends it anywhere. Charts are small files in your user folder.",
  },
  {
    q: "Do I need an account?",
    a: "Not to play. Learning songs, playing them and keeping your scores all work without signing in. An account on riffover.com is only for sharing songs and charts on the marketplace. We're planning online extras like leaderboards and multiplayer, and those will need an account when they arrive. They'll be optional, and the game will keep working without them.",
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
    a: "Yes. Every song you learn gets a drum part too: kick, snare, hi-hat, toms and cymbals, at four difficulties. Play it on the keyboard with D F J K for the pads and Space for the kick. Drum kit controllers aren't supported yet; they're next. Songs you learned before drums arrived need a re-learn to get a drum part.",
  },
  {
    q: "The notes feel early or late. What do I do?",
    a: "Use [ and ] to nudge the audio offset while you play (hold Shift for bigger steps). Bluetooth headphones usually need +150 to +250 ms. Wired is best.",
  },
  {
    q: "Are the charts as good as hand-made ones?",
    a: "Not yet, and we'd rather be upfront about it. Generated charts nail the rhythm and follow the melody's shape, but they don't always pick out the guitar part in a dense mix. They get better every build, and every chart records which version of the charter made it, so Riffover can tell you when re-learning a song would give you a better one. You can already share charts on the marketplace at riffover.com, where every upload is reviewed before it's listed. Getting shared charts straight into the game is planned, so you'll be able to grab one someone else made (or hand-tuned) instead of generating your own.",
  },
  {
    q: "Mac? Linux?",
    a: "Both are planned. The game itself already runs anywhere Godot does. What's missing is the bridge to each OS's media controls and audio capture.",
  },
];
