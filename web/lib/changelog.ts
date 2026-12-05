/**
 * Release history for /changelog, newest first. Add a release at the top when a build ships; while
 * the next version is in development it's listed with `status: "in development"` and no date.
 * Keep entries to what a player notices, grouped by area.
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
      "The first build: learn any song your music app plays, then play it on guitar or drums. Not released yet. Pre-alpha dev builds are out: unstable, unsigned, straight from the work in progress, and before early access.",
    groups: [
      {
        area: "Play",
        items: [
          "Pick a song, then your part: guitar or drums, then a difficulty. Each part keeps its own best scores.",
          "Surge: glowing phrases charge a meter; tilt your guitar, press Select or Shift to double your multiplier.",
          "Whammy makes sustains wave and adds Surge charge.",
          "Drums on four pads and a kick, on the keyboard (D F J K and Space).",
          "Guitar on the keyboard (A S D F G) in tap mode or with a strum.",
          "A count-in at the song's tempo, and pause and resume that pick up right where the highway stopped.",
        ],
      },
      {
        area: "Charts",
        items: [
          "Learns a song in one listen and charts guitar and drums at four difficulties, on your PC.",
          "Drum parts from the mix: kick, snare, hi-hat, toms and cymbals.",
          "Every chart records which charter version and game build made it, so older charts are offered a re-learn.",
          "Re-learn or forget any song from the setlist; your scores stay.",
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
          "Charts and scores belong to the song, not the app, so a song learned in one app plays from another.",
        ],
      },
      {
        area: "Builds",
        items: [
          "Pre-alpha dev builds for Windows, straight from the work in progress: an installer (per user, no admin) and a portable zip.",
          "The installed game updates itself: UPDATE shows up on the main menu when a newer build is out.",
          "The title screen says which development build you're on, and which controller it sees.",
        ],
      },
      {
        area: "Discover",
        items: [
          "Free, openly licensed songs that play inside Riffover, with their credits, plus charts other players shared.",
          "GET CHART on the main menu: charts made for the song playing in your music app, no typing.",
          "Add any song source in Settings → Sources, or with a riffover://add-source link. The source protocol is open.",
          "Search that forgives typos, and browsing with just a guitar.",
          "Says plainly when a source can't be reached; everything you already have keeps working.",
        ],
      },
      {
        area: "Your stuff",
        items: [
          "Charts from your community songs folder (song.ini with notes.chart or notes.mid, and .sng) join your setlist.",
          "Songs, charts, scores and settings live in %APPDATA%\\Riffover, as plain files.",
          "The crowd meter: miss too much and the song fails. NO FAIL in Settings plays every song through.",
        ],
      },
      {
        area: "Coming",
        items: ["Drum kit controllers and vocals."],
      },
    ],
  },
];

export const latest = releases[0];
