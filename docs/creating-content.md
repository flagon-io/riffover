---
title: Make songs and charts
description: "Make a chart, package a song with its audio, license and credit it properly, then share it on Discover: through Riffover's listings or from a source of your own."
section: Guides
order: 1
---

# Make your own songs and charts for Riffover

This guide is for charters, musicians, and anyone running a store or a community who wants their songs in Riffover. It covers making a chart, packaging a song, licensing and credit, and the two ways to get it in front of players on **Discover**, the part of Riffover that browses songs from every source a player has added: uploading to Riffover's listings (the official source), or running a source of your own.

## Two kinds of listing

| | What's in it | How it plays |
| --- | --- | --- |
| **Song** | A chart plus the audio (and optionally cover art) | Right in Riffover. No music app needed, so it works on any PC. |
| **Chart** | The notes only | The player plays the song in their own music app and Riffover follows along, the way a learned song works. |

A song needs audio you're allowed to give away, which in practice means an open license (see [Licensing and credit](#licensing-and-credit)). A chart has no audio in it, so you can chart any song, including commercial releases: each player brings their own copy.

## Making a chart

### Start from LEARN

The quickest start is to let Riffover write a first draft:

1. Play the song in your music app and choose **LEARN** on the main menu. Riffover rewinds the song and listens to it once, all the way through.
2. It charts guitar and drums at four difficulties (easy, medium, hard, expert) on your PC, and the song shows up on your setlist.
3. The chart is a JSON file in the game's data folder, under `charts/`. On Windows that's `%APPDATA%\Godot\app_userdata\Riffover\charts\`.

A generated chart is a draft: it's good at timing, and hit-or-miss at choosing frets the way a person would. To refine it, copy the file out of the charts folder and edit the copy in a text editor (the game writes it on one line, so let your editor format it first). Learning the song again (<kbd>F5</kbd> on the setlist) overwrites the original, never your copy. When you're done:

- Set `provenance.origin` to `"authored"` and `provenance.author` to your name. Hand-made charts are never flagged as "old" or offered a re-learn when the charter improves.
- Put the file back in `charts/` to play it. Riffover matches it to your music app's song by artist, title and length.

Everything about the file is in [Chart format](chart-format.md).

### Or author it by hand

You can also write a chart from scratch in either of these:

- **Riffover's own JSON** ([Chart format](chart-format.md)). Simple to generate from a script or your own tool: a list of notes per instrument and difficulty, each with a time in seconds, a lane and a sustain length.
- **The community formats**: a song folder with `song.ini` and `notes.mid` or `notes.chart`, or a single `.sng` file. Most existing charting tools write these. Riffover plays them from your songs folder (**Settings → Songs folder**); see [Importing community charts](importing-charts.md) for exactly what's read.

### What Riffover plays

Whichever format you use, this is what ends up on the highway:

| | Riffover |
| --- | --- |
| **Instruments** | Guitar and drums. Bass, rhythm, keys, pro guitar and vocals aren't playable yet, so they're skipped. |
| **Difficulties** | Easy, medium, hard, expert. A missing difficulty plays the nearest one the chart has (the easier one on a tie), so a chart can skip some. |
| **Guitar lanes** | Five: 0 green, 1 red, 2 yellow, 3 blue, 4 orange. Notes at the same time are a chord, played with one strum. |
| **Drum lanes** | 0 kick, 1 red, 2 yellow, 3 blue, 4 green. Drum notes have no length. In community files, 5-lane drums' green plays as blue. |
| **Sustains** | A note's length in seconds. In `notes.mid` and `notes.chart`, a note held a third of a beat or less is a plain note. |
| **HOPOs** | Worked out by Riffover from note spacing, the same for every chart. Forced HOPO, strum and tap flags are ignored. |
| **Beat grid** | From the tempo map (`notes.mid`, `notes.chart`) or `beats` (JSON). Bar lines are drawn every 4 beats whatever the time signature. |

Not read: **open notes** (dropped, since there's no open lane: a song that leans on them will feel sparse), **star power** (Riffover's Surge phrases are its own), solos and section events, cymbal, accent and ghost markers, and double kick.

Chart against the exact recording you mean to share, and record its length: `durationSec` in JSON, `song_length` (milliseconds) in `song.ini`. A player's music app has to report a length within a couple of seconds for the chart to match.

## Packaging a song

A song package is the same set of files the game downloads for a song in its catalog:

| File | Format | Notes |
| --- | --- | --- |
| Chart (required) | `notes.mid`, or a Riffover chart `.json` | Up to 2 MB. A `notes.mid` needs notes in the usual layout: 60-64 easy, 72-76 medium, 84-88 hard, 96-100 expert. Name the tracks `PART GUITAR` and `PART DRUMS` to have both parts; a file without named tracks is read whole, as guitar. |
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

Riffover's listings at [riffover.com/discover](https://www.riffover.com/discover) are the official source, and they take uploads from anyone with an account. Every upload is checked automatically, then reviewed by a person before it's listed.

### Copyright comes first

Only upload what you have the right to share. In practice:

- **Audio only when it's openly licensed** for anyone to redistribute (see [Licensing and credit](#licensing-and-credit)), and you can point to where that license is stated. Never audio ripped from a music app, a video site, a game or a CD; never a commercial release; never stems you found somewhere. "Free to download" or "no copyright" claims aren't a license.
- **A chart of a copyrighted song is chart-only.** Upload the notes with **Chart only, no audio** and players bring their own copy in their music app. That's how commercial songs get on Discover.
- **The chart has to be yours,** or you need the charter's permission. Converting someone else's chart to another format doesn't make it yours.
- **Cover art** has to be yours, or covered by the song's license. When in doubt, leave it out.

Uploads that break these rules are rejected, and listings found to break them later are taken down. Rights holders can ask for a takedown under the [content policy](https://www.riffover.com/content-policy).

### Uploading

1. [Create an account](https://www.riffover.com/sign-up) or sign in, then open **[Upload a song](https://www.riffover.com/discover/upload)**.
2. **The song:** the title, the artist, the chart author (your username, unless someone else made the chart) and, optionally, a source link: the artist's page or wherever the track came from.
3. **License and credit:** pick the license from the list (CC0 1.0, CC BY 3.0 or 4.0, CC BY-SA 3.0 or 4.0, MIT, or **Chart only, no audio**) and write the credit line. A chart-only upload can't include audio.
4. **Files:** the chart, and whichever of the backing track, guitar stem, cover, license and readme you have, one of each. With audio, `license.txt` is required.
5. **Your confirmation:** that you made the chart or have permission to share it and the attribution is accurate, and, with audio, that you have the right to share it under the license you picked and anyone may redistribute it.

Your files go straight to storage, and then each one is read back and checked: the size and type; that a `notes.mid` parses and has notes in the guitar layout, or that a chart `.json` matches the [chart format](chart-format.md) and has notes; that audio is a single, intact Ogg Vorbis stream under 20 minutes; that the cover is a real PNG or JPEG; and that text files are plain UTF-8. If anything fails, the whole upload is discarded and you're told why, so you can fix it and try again.

### Review

A checked upload is **pending** until a reviewer approves or rejects it. Your [account page](https://www.riffover.com/account) lists your uploads and their status, with the reviewer's note if one was rejected. You can have up to five packages waiting at a time. Approved packages are listed on Riffover's listings with their full credits and downloads. The [content policy](https://www.riffover.com/content-policy) says what's accepted and how takedowns work.

At the time of writing, Discover in the game doesn't show uploaded listings yet: for now they're downloaded from the website. Its free songs come from Riffover's own catalog ([catalog sources](catalog-sources.md)).

## Running your own source

If you run a store, a charting community, or just want to host your own songs, you can serve them yourself. A **source** is a small web service that answers a few JSON requests. Players add it by its address, and its songs show up in Discover next to everything else, marked with your name and your license.

> **The source protocol is a draft.** The game doesn't connect to other sources yet, and field names may change before version 1 is final. [Source protocol](search-protocol.md) is the specification; build against it, and expect to adjust.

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
// server.mjs: a minimal Riffover source (protocol draft v1). Run: BASE_URL=https://charts.example.com node server.mjs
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

const formats = { ".json": "riffover", ".mid": "mid", ".chart": "chart", ".sng": "sng", ".ogg": "ogg" };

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

### How players will add it

Once the game supports other sources, players will add yours by pasting its base URL in Riffover's settings, by opening a `riffover://add-source?url=…` link you publish (Riffover asks them to confirm), or from their account on the website, which suits players with only a guitar controller in hand. Riffover doesn't vet or approve sources: you're responsible for what yours distributes. Keep your `id`s stable, publish a content policy and honor takedown requests (they come to you, not to Riffover), and label every license honestly. The [protocol](search-protocol.md#what-a-source-is-responsible-for) has the full list, and what Riffover checks on every download.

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
