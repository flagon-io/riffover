---
title: Make songs and charts
description: "Make a chart, package a song with its audio, license and credit it properly, then share it on Explore: through Riffover's listings or from a source of your own."
section: Guides
order: 2
---

# Make your own songs and charts for Riffover

This guide is for charters, musicians, and anyone running a store or a community who wants their songs in Riffover. It covers making a chart, packaging a song, licensing and credit, and the two ways to get it in front of players on **Explore**, the part of Riffover that browses songs from every source a player has added: uploading to Riffover's listings (the official source), or running a source of your own.

## Two kinds of listing

| | What's in it | How it plays |
| --- | --- | --- |
| **Song** | A chart plus the audio (and optionally cover art) | Right in Riffover. No music app needed, so it works on any PC. |
| **Chart** | The notes only | The player plays the song in their own music app and Riffover follows along, the way a learned song works. |

A song needs audio you're allowed to give away, which in practice means an open license (see [Licensing and credit](#licensing-and-credit)). A chart has no audio in it, so you can chart any song, including commercial releases: each player brings their own copy.

## Making a chart

### Start from AUTO CHART, RECORD, or both

The quickest start is to let Riffover write a first draft:

1. Play the song in your music app, open **STUDIO** on the main menu and choose **CREATE**, then **AUTO CHART**. Riffover rewinds the song and listens to it once, all the way through.
2. It charts guitar, bass and drums at four difficulties (easy, medium, hard, expert) on your PC, and the song shows up on your setlist.
3. The chart is a community song folder (`song.ini` + `notes.mid`) in the game's data folder, under `charts/`. On Windows that's `%APPDATA%\Riffover\charts\`.

Or choose **RECORD** instead and play the part yourself: the take you save is a chart, with Hard, Medium and Easy made from your Expert ([Getting started](getting-started.md) has the details).

A generated chart or a take is a draft. Fix it in the game with **EDIT IT** on the song's pages: the chart editor steps through the song on the highway, toggles notes with your keyboard or guitar, and tests from any spot, and every save is a new version. For a charting editor's full toolset, export it (**EXPORT CHART**, <kbd>F6</kbd> on the setlist) and open the copy in a charting editor such as [Moonscraper Chart Editor](https://github.com/FireFox2000000/Moonscraper-Chart-Editor). Charting the song again (<kbd>F5</kbd> on the setlist) makes a new version in the game and never touches your copy. When you're done:

- Set `charter` in `song.ini` to your name, and `riffover_origin` to `authored` (or remove it). Hand-made charts are never flagged as "old" or offered a re-learn when the charter improves.
- Put the folder in your songs folder (**Settings → Songs folder**) to play it. Riffover matches it to your music app's song by artist, title and length.

The `riffover_` keys in `song.ini` are explained in [Chart format](chart-format.md).

### Or author it by hand

Write a song folder with `song.ini` and `notes.mid` or `notes.chart`, or a single `.sng` file, in any charting tool that writes the community formats. Riffover plays them from your songs folder; `tools/chartexport` converts between `notes.mid`, `notes.chart` and `.sng`.

### What Riffover plays

[Importing community charts](importing-charts.md#whats-supported) has the full table. In short:

| | Riffover |
| --- | --- |
| **Instruments** | Guitar, bass, rhythm, keys (five frets), drums and lead vocals (`PART VOCALS`, scored on pitch). Harmonies, 6-fret and pro guitar aren't playable yet; they stay in your files. A chart needs an instrument part besides vocals. |
| **Difficulties** | Easy, medium, hard, expert, and Expert+ for drums with 2x kick. A part shows exactly the difficulties it has. |
| **Guitar** | Five frets and open notes; HOPOs by the format's rule, forced HOPO / strum and taps as charted; star power as Surge; solos with a bonus; tremolo and trill lanes; big rock endings. |
| **Drums** | Four-lane, pro (cymbals and toms) and five-lane kits; accents, ghosts and flams; fills as Surge activation; rolls and swells; disco flip; big rock endings. |
| **Song** | The tempo map, time signatures (bar lines follow them), sections, and `delay` / `Offset`. |

Chart against the exact recording you mean to share, and record its length as `song_length` (milliseconds) in `song.ini`. A player's music app has to report a length within a couple of seconds for the chart to match.

## Packaging a song

A song package is the same set of files the game downloads for a song in its catalog:

| File | Format | Notes |
| --- | --- | --- |
| Chart (required) | `notes.mid` or `notes.chart` | Up to 2 MB. A `notes.mid` needs notes in the usual layout: 60-64 easy, 72-76 medium, 84-88 hard, 96-100 expert. Name the tracks the usual way (`PART GUITAR`, `PART BASS`, `PART RHYTHM`, `PART KEYS`, `PART DRUMS`) for each part you chart; a file without named tracks is read whole, as guitar. Expert+ (2x kick, note 95) and the other community markers are read too: see [importing charts](importing-charts.md). |
| `song.ogg` | Ogg Vorbis | The backing track: everything but the guitar, or the full mix if you have no stems. |
| `guitar.ogg` (optional) | Ogg Vorbis | The guitar stem. With one, Riffover drops the guitar out when the player misses a note and brings it back on the next hit. |
| Cover art (optional) | PNG or JPEG | Up to 2 MB and 4096 × 4096 pixels. |
| `license.txt` | Plain UTF-8 text | The license text or notice. Required whenever there's audio. |
| `readme.txt` (optional) | Plain UTF-8 text | Credits or notes the license asks you to keep. |

Audio must be **Ogg Vorbis**, one stream per file, no longer than 20 minutes and no bigger than 40 MB. Opus, FLAC, MP3 and WAV aren't accepted. Most audio editors export Ogg Vorbis, or convert with [FFmpeg](https://ffmpeg.org):

```sh
ffmpeg -i song.wav -ar 44100 -c:a libvorbis -q:a 5 song.ogg
```

Lower the level rather than let it clip. Export the stems from the same session so they start at the same moment and run the same length: Riffover plays them together, and the chart's times are seconds from the start of the audio. The whole package can be up to 90 MB.

## Licensing and credit

*This is practical guidance, not legal advice. If you're unsure whether you can share something, ask the rights holder, or share the chart without the audio.*

A song package lets anyone download the audio and keep it, so the audio needs a license that allows exactly that:

| License | What it asks | For audio in a package |
| --- | --- | --- |
| **CC0** | Nothing. The rights holder has given up their rights as far as the law allows. | Yes |
| **CC BY** | Credit the creator, link the license, and say if you changed anything. | Yes |
| **CC BY-SA** | Everything CC BY asks, and anything you adapt from it must be shared under the same license. | Yes. Riffover treats a chart as an adaptation of the song, so share the chart under the same license and say so in the credit. |
| **MIT** | Keep the copyright notice and license text with the files. | Yes |
| **Public domain** | Nothing, once it really is public domain. | Yes, once verified for the recording as well as the composition: an old composition can be public domain while a recording of it is not. The upload form for Riffover's listings doesn't offer it yet. |
| **NC** (NonCommercial) | No commercial use. | No. Riffover is a commercial game, and a download inside it may well count. |
| **ND** (NoDerivatives) | No adaptations. | No. Splitting stems, trimming, or remixing is an adaptation, and a chart synced to a track arguably is too. |

Your chart is your own work, and in a package it's shared under the license you pick for the package. A **chart-only** listing has no audio, so the music's license doesn't limit it: it just names the recording it follows.

**Writing the credit line.** A good credit names the title, the creator, where it came from, and the license (with what you changed, if anything):

```text
"Night Drive" by The Example Band (https://example.com/night-drive), CC BY 4.0. Stems trimmed. Chart by yourname.
```

```text
"Feelings" composed and performed by Sectoid. Copyright (c) 2007 Sectoid, MIT License. Chart by yourname.
```

Put the full license text (or the creator's own notice) in `license.txt`, and in `readme.txt` the credit, the page the song came from, what you changed (converted to Ogg Vorbis, level lowered, trimmed), who made the chart, and anything else the creator asks you to keep. Riffover's own catalog works the same way: its [sourcing policy](catalog-sources.md#sourcing-policy) is a good model.

## Sharing through Riffover's listings

Riffover's listings at [riffover.com/explore](https://www.riffover.com/explore) are the official source, and they take uploads from anyone with an account. Every upload is checked automatically, then reviewed by a person before it's listed.

### Copyright comes first

Only upload what you have the right to share. In practice:

- **Audio only when it's openly licensed** for anyone to redistribute (see [Licensing and credit](#licensing-and-credit)), and you can point to where that license is stated. Never audio ripped from a music app, a video site, a game or a CD; never a commercial release; never stems you found somewhere. "Free to download" or "no copyright" claims aren't a license.
- **A chart of a copyrighted song is chart-only.** Upload the notes with **Chart only, no audio** and players bring their own copy in their music app. That's how commercial songs get on Explore.
- **The chart has to be yours,** or you need the charter's permission. Converting someone else's chart to another format doesn't make it yours.
- **Cover art** has to be yours, or covered by the song's license. When in doubt, leave it out.

Uploads that break these rules are rejected, and listings found to break them later are taken down. Rights holders can ask for a takedown under the [content policy](https://www.riffover.com/content-policy).

### Uploading

1. [Create an account](https://www.riffover.com/sign-up) or sign in, then open **[Upload a song](https://www.riffover.com/explore/upload)**.
2. **The song:** the title, the artist, the chart author (your username, unless someone else made the chart) and, optionally, a source link: the artist's page or wherever the track came from.
3. **License and credit:** pick the license from the list (CC0 1.0, CC BY 3.0 or 4.0, CC BY-SA 3.0 or 4.0, MIT, or **Chart only, no audio**) and write the credit line. A chart-only upload can't include audio.
4. **Files:** the chart, and whichever of the backing track, guitar stem, cover, license and readme you have, one of each. With audio, `license.txt` is required.
5. **Your confirmation:** that you made the chart or have permission to share it and the attribution is accurate, and, with audio, that you have the right to share it under the license you picked and anyone may redistribute it.

Your files go straight to storage, and then each one is read back and checked: the size and type; that a `notes.mid` or `notes.chart` parses and has notes; that audio is a single, intact Ogg Vorbis stream under 20 minutes; that the cover is a real PNG or JPEG; and that text files are plain UTF-8. If anything fails, the whole upload is discarded and you're told why, so you can fix it and try again.

### Review

A checked upload is **pending** until a reviewer approves or rejects it. Your [uploads page](https://www.riffover.com/settings/uploads) lists your uploads and their status, with the reviewer's note if one was rejected. You can have up to five packages waiting at a time. Approved packages are listed on Riffover's listings with their full credits and downloads. The [content policy](https://www.riffover.com/content-policy) says what's accepted and how takedowns work.

Approved uploads show in the game's Explore through Riffover's own source, next to the free songs from Riffover's catalog ([catalog sources](catalog-sources.md)).

## Publish

Charts you make in the game's STUDIO can go on Explore without leaving the game. Every version stays private on your PC until you publish one.

1. Sign the game in to your account (Settings → ACCOUNT, with a code; PUBLISH offers SIGN IN TO PUBLISH when you aren't).
2. Open PUBLISH: on the page after charting a song, on a song's VERSIONS in YOUR CHARTS, or on one version (PUBLISH THIS ONE).
3. PUBLISH VERSION N sends that version's chart (`notes.mid` or `notes.chart`) and its `song.ini`. Nothing else goes up: never audio, so the listing is **Chart only, no audio** and players play along with their own copy.

What can be published:

- **Takes you recorded** (RECORD) and **charts you edited** (EDIT IT). Those are your own work.
- **Not AUTO CHART versions.** Anyone can auto chart a song in their own game, and Explore lists charts people made. They stay private.
- **Not charts that came with a download**, or edits of them: someone else made that chart, so it's theirs to share.

The first publish of a song is reviewed like any upload, and shows on your [uploads page](https://www.riffover.com/settings/uploads). Publishing again **updates the same listing**: one listing per song for you, with the version number going up. An approved listing stays on Explore through updates; a rejected one goes back to review with the new chart. TAKE IT DOWN removes the listing (it asks first). Deleting the song or a version in STUDIO doesn't take the listing down; the confirmation says so when one of its versions is published.

How the game shows it:

- **For you:** VERSIONS marks the version that's PUBLISHED. When you have a newer take or edit, PUBLISH reads **UPDATE PUBLISHED · V3 → V5**, and YOUR CHARTS flags the song.
- **For players who got your chart:** EXPLORE and ON THIS PC say **UPDATE AVAILABLE**, and UPDATE gets the new version in place of the old one (their scores stay). The game checks the charts it got from Explore in the background every half hour; if Riffover can't be reached it says so and carries on.

Developers: the endpoints are in [the API reference](api.md#publishing-charts).

## Running your own source

If you run a store, a charting community, or just want to host your own songs, you can serve them yourself. A **source** is a small web service that answers a few JSON requests. Players add it by its address, and its songs show up in Explore next to everything else, marked with your name and your license.

[Source protocol](search-protocol.md) is the specification. Riffover's own source at `https://api.riffover.com/explore` implements all of it, so you can compare your answers with it.

### What you serve

| Request | Returns |
| --- | --- |
| `GET {base}/` | The manifest: your source's name, links and policies, and what it implements |
| `GET {base}/songs` | Search (required): `{ "items": [Song…], "next": cursor or null }` |
| `GET {base}/match` | Optional: the songs for one recording, by `artist`, `title` and `duration_sec` |
| `GET {base}/suggest`, `GET {base}/browse` | Optional: autocomplete and front-page rows |

Everything is plain HTTPS `GET` with JSON responses (`application/json; charset=utf-8`): no cookies, no sessions and, in version 1, no authentication. The files themselves can be anywhere, as long as each listing gives their exact size and SHA-256.

### A minimal source

This is a complete source in one file for Node.js 20 or later, with no dependencies. It implements search and match, and serves the song files too. Put your songs in a `files/` folder and describe them in `songs.json`:

```text
my-source/
  server.mjs
  songs.json
  files/
    night-drive/
      notes.mid
      song.ogg
```

```json
[
  {
    "id": "night-drive",
    "title": "Night Drive",
    "artist": "The Example Band",
    "album": "Demos",
    "durationSec": 201.6,
    "charter": "yourname",
    "chartOrigin": "authored",
    "parts": { "guitar": { "easy": 180, "medium": 290, "hard": 410, "expert": 560 } },
    "license": {
      "id": "CC-BY-4.0",
      "url": "https://creativecommons.org/licenses/by/4.0/",
      "credit": "\"Night Drive\" by The Example Band, CC BY 4.0. Chart by yourname."
    },
    "updatedAt": "2026-12-05T00:00:00Z",
    "files": { "chart": "night-drive/notes.mid", "song": "night-drive/song.ogg" }
  }
]
```

`parts` counts the notes at each difficulty, `durationSec` is the length of the recording the chart follows, and `files` maps each [file role](search-protocol.md#song) to a path under `files/`. Leave out `song` for a chart-only listing.

```js
// server.mjs: a minimal Riffover source (riffover-source/1). Run: BASE_URL=https://charts.example.com node server.mjs
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { createServer } from "node:http";
import path from "node:path";

const BASE = (process.env.BASE_URL ?? "http://localhost:8787").replace(/\/$/, "");
const FILES = path.resolve("files");

const manifest = {
  protocol: "riffover-source/1",
  name: "Example Charts",
  description: "Hand-made charts for indie rock.",
  homepage: "https://charts.example.com",
  icon: "https://charts.example.com/icon.png",
  contact: "https://charts.example.com/contact",
  policies: { terms: "https://charts.example.com/terms", content: "https://charts.example.com/takedown" },
  capabilities: ["search", "match"],
  delivers: ["chart", "package"],
};

const formats = { ".mid": "mid", ".chart": "chart", ".sng": "sng", ".ogg": "ogg" };

// Read songs.json once, adding each file's URL, size and SHA-256.
const songs = JSON.parse(readFileSync("songs.json", "utf8")).map(({ files, ...song }) => ({
  ...song,
  files: Object.entries(files).map(([role, rel]) => {
    const bytes = readFileSync(path.join(FILES, rel));
    return {
      role,
      format: formats[path.extname(rel).toLowerCase()],
      url: `${BASE}/files/${rel}`,
      size: bytes.length,
      sha256: createHash("sha256").update(bytes).digest("hex"),
    };
  }),
}));

const norm = (s) => (s ?? "").toLowerCase().replace(/\s+/g, " ").trim();
const isPackage = (s) => s.files.some((f) => f.role === "song");

function search(p) {
  const words = norm(p.get("q")).split(" ").filter(Boolean);
  const min = Number(p.get("min_sec") ?? 0);
  const max = p.has("max_sec") ? Number(p.get("max_sec")) : Infinity;
  return songs.filter((s) => {
    const text = norm(`${s.title} ${s.artist} ${s.album} ${s.charter}`);
    if (!words.every((w) => text.includes(w))) return false;
    if (p.has("artist") && norm(p.get("artist")) !== norm(s.artist)) return false;
    if (p.has("title") && norm(p.get("title")) !== norm(s.title)) return false;
    const part = s.parts[p.get("part") ?? ""];
    if (p.has("part") && !part) return false;
    if (p.has("difficulty") && !Object.values(p.has("part") ? { part } : s.parts).some((x) => x?.[p.get("difficulty")])) return false;
    if (p.get("delivers") === "package" && !isPackage(s)) return false;
    if (p.get("delivers") === "chart" && isPackage(s)) return false;
    return s.durationSec >= min && s.durationSec <= max;
  });
}

function match(p) {
  const duration = Number(p.get("duration_sec"));
  return songs
    .filter((s) => norm(s.artist) === norm(p.get("artist")) && norm(s.title) === norm(p.get("title")))
    .filter((s) => Math.abs(s.durationSec - duration) <= 2) // the same recording, as Riffover's track keys count it
    .sort((a, b) => Math.abs(a.durationSec - duration) - Math.abs(b.durationSec - duration));
}

function page(items, p) {
  const limit = Math.min(Math.max(Number(p.get("limit")) || 25, 1), 100);
  const start = Number(p.get("cursor")) || 0;
  const end = start + limit;
  return { items: items.slice(start, end), next: end < items.length ? String(end) : null };
}

function json(res, status, body) {
  res.writeHead(status, { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "public, max-age=300" });
  res.end(JSON.stringify(body));
}

createServer((req, res) => {
  const url = new URL(req.url, BASE);
  if (req.method !== "GET") return json(res, 405, { message: "Only GET is supported." });
  if (url.pathname === "/") return json(res, 200, manifest);
  if (url.pathname === "/songs") return json(res, 200, page(search(url.searchParams), url.searchParams));
  if (url.pathname === "/match") return json(res, 200, page(match(url.searchParams), url.searchParams));
  if (url.pathname.startsWith("/files/")) {
    const file = path.join(FILES, decodeURIComponent(url.pathname.slice("/files/".length)));
    if (!file.startsWith(FILES + path.sep)) return json(res, 404, { message: "Not found." });
    try {
      const bytes = readFileSync(file);
      res.writeHead(200, { "Content-Type": "application/octet-stream", "Cache-Control": "public, max-age=31536000, immutable" });
      return res.end(bytes);
    } catch {
      return json(res, 404, { message: "Not found." });
    }
  }
  json(res, 404, { message: "Not found." });
}).listen(Number(process.env.PORT ?? 8787));
```

Try it locally with `node server.mjs`, then open `http://localhost:8787/songs?q=night` and `http://localhost:8787/match?artist=The%20Example%20Band&title=Night%20Drive&duration_sec=201`. A search answers like this:

```jsonc
{
  "items": [
    {
      "id": "night-drive",
      "title": "Night Drive",
      "artist": "The Example Band",
      "album": "Demos",
      "durationSec": 201.6,
      "charter": "yourname",
      "chartOrigin": "authored",
      "parts": { "guitar": { "easy": 180, "medium": 290, "hard": 410, "expert": 560 } },
      "license": {
        "id": "CC-BY-4.0",
        "url": "https://creativecommons.org/licenses/by/4.0/",
        "credit": "\"Night Drive\" by The Example Band, CC BY 4.0. Chart by yourname."
      },
      "updatedAt": "2026-12-05T00:00:00Z",
      "files": [
        { "role": "chart", "format": "mid", "url": "http://localhost:8787/files/night-drive/notes.mid", "size": 8620, "sha256": "…" },
        { "role": "song", "format": "ogg", "url": "http://localhost:8787/files/night-drive/song.ogg", "size": 6183445, "sha256": "…" }
      ]
    }
  ],
  "next": null
}
```

To put it online, run it anywhere that serves Node behind HTTPS, set `BASE_URL` to its public `https://` address, and fill in the manifest with your own name, links and policies. Riffover only talks to sources over HTTPS, apart from one the player explicitly adds as local. If you'd rather keep the files on a CDN or a storage bucket, point each file's `url` there instead; the size and SHA-256 still have to match the bytes exactly.

### How players add it

Players add yours by typing or pasting its base URL in Settings → EXPLORE SOURCES (`F4` in EXPLORE opens it), or by opening a `riffover://add-source?url=…` link you publish. The game reads your manifest first and asks them to confirm, showing your name, description and policies. Riffover doesn't vet or approve sources: you're responsible for what yours distributes. Keep your `id`s stable, publish a content policy and honor takedown requests (they come to you, not to Riffover), and label every license honestly. The [protocol](search-protocol.md#what-a-source-is-responsible-for) has the full list, and what Riffover checks on every download.

## Before you publish

- [ ] The chart plays start to finish in Riffover against the exact recording you're sharing, at every difficulty it has.
- [ ] Title, artist and length (`durationSec` or `song_length`) match that recording.
- [ ] Hand-made or edited charts say so: `provenance.origin` is `"authored"`, with your name as the author.
- [ ] Audio is Ogg Vorbis, one stream per file, under 20 minutes and 40 MB, and the stems line up.
- [ ] The audio's license allows anyone to redistribute it (CC0, CC BY, CC BY-SA, MIT), and nothing is NC or ND.
- [ ] No ripped or commercial audio anywhere in the package. A chart of a copyrighted song goes up chart-only.
- [ ] `license.txt` holds the license text or notice, and the credit line names the title, creator, source and license.
- [ ] You made the chart, or have the charter's permission to share it.
- [ ] Cover art is yours to use, or covered by the same license.
- [ ] For your own source: HTTPS, stable ids, and sizes and SHA-256s that match the files.
