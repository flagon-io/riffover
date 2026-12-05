import { lanes } from "./site";

export const features = [
  {
    color: lanes.green,
    title: "Any song you can play",
    body: "If your music app plays it, it's playable. Riffover follows along and charts whatever you pick, from deep cuts to this week's releases.",
  },
  {
    color: lanes.red,
    title: "Studio learns in one listen",
    body: "Open STUDIO with a song playing, open CREATE and choose AUTO CHART. The first time through, Riffover tracks the beat, follows the melody up and down the neck for guitar, and picks out the kick, snare, hats and cymbals for drums. The second time, you play it. Coming next: RECORD, which turns what you play over a song into your own chart, and a chart editor.",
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
    body: "Learning and playing songs needs no account and no API keys. Riffover reads what your computer already knows about your music and analyzes the audio on your PC. That audio is never saved or uploaded, and it's gone the moment the chart is built.",
  },
  {
    color: lanes.green,
    title: "Explore",
    body: "Browse free songs with hand-made charts that play right inside Riffover, and charts other players shared, from every source you've added. Playing something already? GET CHART in STUDIO finds charts made for that exact recording, no typing needed, so it works with just a guitar in your hands.",
  },
  {
    color: lanes.yellow,
    title: "Bring your charts",
    body: "Already have community charts? Point Riffover at your songs folder (song.ini with notes.chart or notes.mid, or .sng files) and they join your setlist. Add any song source you like to Explore: the protocol is open, and Riffover doesn't pick for you.",
  },
  {
    color: lanes.red,
    title: "Yours to keep",
    body: "No account needed to play, and nothing that expires. Your charts, songs and scores are plain files on your PC, and the game is open source. If our servers ever go away, Riffover keeps working, and says plainly what it can't reach.",
  },
  {
    color: lanes.blue,
    title: "A stage that plays along",
    body: "A low-poly crowd bounces to the beat, and a band on the deck (guitar, vocals, bass and drums) plays the song with you. Both erupt at your streaks, your Surge and a strong finish. The crowd you hear is real recordings, and the applause at the end follows how you played.",
  },
  {
    color: lanes.orange,
    title: "Runs on a laptop",
    body: "Settings has LOW, MEDIUM and HIGH graphics, and AUTO picks one for your PC. LOW holds 60 fps at 1080p on the graphics built into ordinary laptops. Your timing never depends on the frame rate: Riffover reads your controller 240 times a second.",
  },
  {
    color: "#ff2e88",
    title: "Scores that count",
    body: "Accounts are optional. Sign the game in with a code and each run uploads as a replay that our server judges again, so the leaderboards hold verified scores. You also get a profile, an avatar and friends to follow. Signed out, your scores stay on your PC as always.",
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
      "Next time it's waiting in PLAY, already charted",
    ],
  },
];

export const stepsNote =
  "Pre-alpha: charts Riffover learns are generated, not hand-made. They nail the rhythm and follow the melody, but in a busy mix they don't always pick out the guitar part. They get better every build, and Riffover offers a re-learn when a newer version can chart a song better.";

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
  {
    label: "Laptop graphics are enough",
    sub: "LOW holds 60 fps at 1080p on Intel UHD-class integrated graphics. AUTO picks a preset for your PC.",
    short: "LOW holds 1080p60 on Intel UHD-class integrated graphics",
  },
  { label: "A keyboard or a guitar controller", sub: "Xbox 360 and Xbox One/Series guitars work out of the box. Drum kits are coming.", short: "Xbox 360 and One/Series guitars work out of the box" },
];

export type Faq = { q: string; a: string };

export const costQuestion = "What does it cost?";

/** The cost answer when paying is switched off (no Stripe key): see lib/server/price.ts. */
export const costAnswerFree =
  "Nothing. Riffover is free and open source, and every build on GitHub is free to download.";

export const faqs: Faq[] = [
  {
    q: costQuestion,
    a: "Whatever you want to pay. The download page suggests $10, and you can slide it all the way to $0: Riffover is open source, so it's the same game at any price, and paying supports its development. Paying unlocks nothing extra, and the code and every build on GitHub stay free.",
  },
  {
    q: "Is it finished?",
    a: "Not even close, and we'd rather you knew before you download. Riffover is pre-alpha. What's out now are unstable development builds, cut straight from the work in progress with nobody testing them by hand first. That's earlier than early access. Expect bugs, missing features and things that change between builds. They're unsigned, so Windows SmartScreen may warn you (choose More info, then Run anyway). The installed version updates itself from the main menu, and your songs, scores and settings stay put.",
  },
  {
    q: "What are PLAY, STUDIO and EXPLORE?",
    a: "The three ways into the game. PLAY is your setlist: every song Riffover knows, ready to pick a part and go. STUDIO is where songs it doesn't know yet become charts: play one in your music app, open CREATE and choose AUTO CHART; or GET CHART when a source already has one for that recording. It's also the only screen that shows what your music app is playing. Coming to STUDIO next: RECORD, where you play over any song and Riffover writes down what you play as your own chart, keeping every take as a version (and lining up notes you played a little off, if you ask), plus a chart editor for your mouse or guitar. EXPLORE is charts other people made: free songs that play right in Riffover, and community charts from every source you've added.",
  },
  {
    q: "Will it run on my PC?",
    a: "Probably. Riffover is built to run on the graphics built into ordinary laptops: on the LOW preset it holds 60 fps at 1080p on Intel UHD-class integrated graphics, the slowest chip we've measured. GRAPHICS starts on AUTO, which measures your PC while the stage plays and picks LOW, MEDIUM or HIGH. Your timing never depends on the frame rate: Riffover reads your controller 240 times a second whatever it's drawing, so notes are judged the same at 30 fps as at 144. The measured numbers are in the docs under Graphics and requirements.",
  },
  {
    q: "Which music apps work?",
    a: "Riffover plays along with whatever's playing on Windows. It works with any app that shows up in Windows' media controls (the panel that pops up when you press a media or volume key) and reports where the song is. Desktop players work best. Browser players are hit or miss: many don't report the song's position, and Riffover tells you when an app can't be used. To get going: play a song through your speakers or headphones, open Riffover, then STUDIO, open CREATE and choose AUTO CHART.",
  },
  {
    q: "Is Riffover affiliated with any music service?",
    a: "No. Riffover is an independent game by Flagon, Inc., not affiliated with or endorsed by any music service or app. It doesn't use any service's API and never touches your accounts. It reads the \"now playing\" information Windows already shows in its media controls, and sends the same play and pause commands as your keyboard's media keys.",
  },
  {
    q: "Does my audio get uploaded anywhere?",
    a: "Only if you upload it yourself. AUTO CHART listens to the song on your PC, holds the audio in memory while it analyzes it, and drops it the moment it's done, whether or not a chart came out of it: it's never saved or sent anywhere. The charts you make stay on your PC as small files until you choose to share one. Uploading to Explore on this site is separate and always your choice: charts are welcome for any song, but audio is only accepted when it's your own work or openly licensed for sharing, and you confirm that before anything is sent.",
  },
  {
    q: "Do I need an account?",
    a: "Not to play. Learning songs, playing them, getting songs and charts from Explore and keeping your scores all work without signing in. An account on riffover.com is optional: it gives you a profile and an avatar, friends to follow, verified scores on the leaderboards, and sharing songs and charts on Explore. To put your runs on the boards, sign the game in with a code in Settings, under ACCOUNT. It uploads a replay of each run, and our server judges it again. There's no multiplayer yet.",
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
    a: "Yes. Every song you learn gets a drum part too: kick, snare, hi-hat, toms and cymbals, at four difficulties. Play it on the keyboard with D F J K for the pads and Space for the kick. Community drum charts play too, with their pro cymbals, accents and ghost notes drawn on the highway, fills, rolls and Expert+ (double kick). Drum kit controllers aren't supported yet; they're next. Songs you learned before drums arrived need a re-learn to get a drum part.",
  },
  {
    q: "The notes feel early or late. What do I do?",
    a: "Use [ and ] to nudge the audio offset while you play (hold Shift for bigger steps). Bluetooth headphones usually need +150 to +250 ms. Wired is best.",
  },
  {
    q: "Are the charts as good as hand-made ones?",
    a: "Not yet, and we'd rather be upfront about it. Generated charts nail the rhythm and follow the melody's shape, but they don't always pick out the guitar part in a dense mix. They get better every build, and every chart records which version of the charter made it, so Riffover can tell you when re-learning a song would give you a better one. You don't have to generate your own, either: GET CHART and Explore in the game find charts other players shared or hand-tuned, and community charts from your songs folder play too.",
  },
  {
    q: "Can I get a chart without learning the song?",
    a: "Yes. While a song plays in your music app, STUDIO shows GET CHART when any of your sources has a chart for that exact recording: pick it and play. EXPLORE browses everything your sources list, with the guitar alone (no typing). Charts other players share on riffover.com show up there once they're reviewed.",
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
    q: "What happens if Riffover's servers go down?",
    a: "You keep playing. No account is needed to play and there's no online check to launch, so learned charts, downloaded songs, imported charts and scores all keep working. Replays for the leaderboards wait on your PC and upload later. Online parts like Explore say plainly that they can't reach Riffover instead of breaking, and you can add other sources. We agree with Stop Killing Games: a game you have should keep working after its makers stop supporting it.",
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
    a: "Windows is the only build today. The aim is every system: macOS and Linux are planned, and phones and tablets after them. Playing community charts and Explore songs is the portable part: the game itself already runs anywhere Godot does. Learning a song from whatever's playing is the part that needs each system's media controls and audio capture, and today that's built for Windows only.",
  },
];
