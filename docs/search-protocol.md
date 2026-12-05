---
title: Source protocol (draft)
description: "The draft HTTP protocol for running your own source of songs and charts that players can add to Riffover."
section: Reference
order: 2
---

# Riffover source protocol (draft, v1)

> **Status: draft.** Nothing implements this yet. Riffover's own marketplace will be the first source, built against this document. Field names may change before v1 is final.

A **source** is a web service that Riffover can search for songs. Riffover's official marketplace is one source; anyone else (a charting community, a label, a store, a friend with a folder of charts) can run another. Players add a source by its URL, and its results appear in the in-game marketplace next to everything else, marked with the source's name.

A source can return either of these:

- **Chart only:** the notes (frets, timing, sustains). The player plays the song from their own music app, the way Riffover always works.
- **Full package:** the chart plus the audio and artwork. Riffover then plays the song itself, which is the only way a song works on a machine without a music app.

All endpoints are plain HTTPS `GET` requests that return JSON (`application/json; charset=utf-8`). There are no cookies and no sessions, and v1 needs no authentication.

## Discovery: `GET {base}/`

The base URL returns the source's manifest. Riffover fetches it when the player adds the source, and again at most once a day.

```jsonc
{
  "protocol": "riffover-source/1",
  "name": "Example Charts",                    // shown on every result, max 40 chars
  "description": "Hand-made charts for indie rock.",
  "homepage": "https://charts.example.com",
  "icon": "https://charts.example.com/icon.png", // square PNG, at least 128px
  "contact": "https://charts.example.com/contact",
  "policies": {                                // shown before adding the source
    "terms": "https://charts.example.com/terms",
    "content": "https://charts.example.com/takedown"
  },
  "capabilities": ["search", "match", "suggest", "browse"], // endpoints this source implements
  "delivers": ["chart", "package"]             // what results may contain
}
```

Riffover ignores fields it doesn't know. A source must implement `search`; every other endpoint is optional.

## Search: `GET {base}/songs`

| Parameter    | Meaning |
|--------------|---------|
| `q`          | Free text: matched against title, artist, album and charter. |
| `artist`, `title` | Exact-ish fields, when Riffover knows them. |
| `part`       | `guitar`, `bass`, `drums` or `vocals`: only songs with a chart for this part. |
| `difficulty` | `easy` / `medium` / `hard` / `expert`: only songs charted at this level. |
| `min_sec`, `max_sec` | Song length range. |
| `delivers`   | `chart` or `package`: only results of that kind. |
| `sort`       | `relevance` (default), `new`, `popular`, `title`, `artist`. A source may ignore sorts it doesn't support. |
| `cursor`, `limit` | Paging. `limit` defaults to 25, max 100. |

Response:

```jsonc
{
  "items": [ /* Song, below */ ],
  "next": "opaque-cursor-or-null"
}
```

## Match what's playing: `GET {base}/match`

The core use: the player is already listening to something, so Riffover asks every source for charts of that exact recording. No typing involved.

Parameters: `artist`, `title`, `duration_sec` (the music app's reported length) and optionally `album`. Return the best matches first, in the same shape as search. Treat a length within ±2 seconds as the same recording, the same tolerance Riffover's track keys use.

## Suggest: `GET {base}/suggest?q=`

Autocomplete for the on-screen keyboard: `{ "suggestions": ["Artist — Title", ...] }`, at most 10. It should respond fast (under 300 ms).

## Browse: `GET {base}/browse`

Rows for the marketplace front page, so players with a guitar controller can find songs without typing:

```jsonc
{ "rows": [ { "id": "new", "title": "New this week", "items": [ /* Song */ ] } ] }
```

## Song

```jsonc
{
  "id": "abc123",                       // stable within this source; [A-Za-z0-9_-], max 64
  "title": "Song Title",
  "artist": "Artist",
  "album": "Album",                     // optional
  "durationSec": 215.4,                 // length of the recording the chart follows
  "recording": "https://…",             // optional: a page identifying the exact recording
  "charter": "Name",                    // who made the chart
  "chartOrigin": "authored",            // "authored" (made by a person) or "generated"
  "parts": {                            // charted parts → difficulties → note counts
    "guitar": { "easy": 212, "medium": 340, "hard": 512, "expert": 701 }
  },
  "license": {                          // license of what's delivered
    "id": "CC-BY-SA-4.0",               // SPDX id, or "proprietary"
    "url": "https://creativecommons.org/licenses/by-sa/4.0/",
    "credit": "\"Song\" by Artist, CC BY-SA 4.0. Chart by Name."
  },
  "cover": "https://…/cover.jpg",       // optional, for the listing
  "updatedAt": "2026-12-05T00:00:00Z",
  "files": [                            // what Riffover downloads when the player confirms
    { "role": "chart", "format": "riffover", "url": "https://…/chart.json",
      "size": 48213, "sha256": "…" },
    { "role": "song", "format": "ogg", "url": "https://…/song.ogg",
      "size": 6120443, "sha256": "…" }  // only in a full package
  ]
}
```

**File roles:** `chart` (required, exactly one), `song`, `guitar`, `bass`, `drums`, `vocals` (audio stems), `cover`, `license`, `readme`.

**Chart formats:** `riffover` (see [chart-format.md](chart-format.md)), `mid` (a `notes.mid`), `chart` (a `notes.chart`), `sng`.

**Audio formats:** `ogg` (Vorbis). Others may be added later.

A result with only a `chart` file is a chart-only result. A result with a `song` file is a full package. File URLs may be short-lived signed URLs: Riffover fetches them right after the player confirms. They don't have to be on the source's own domain.

## What Riffover guarantees players

A source is untrusted input, and the client treats it that way:

- **Nothing downloads without the player confirming.** The confirm shows the song, the source, the size and the license.
- **Every file is checked.** Its size and sha256 must match what the result declared. A chart must parse with Riffover's own readers. Audio must be a valid Ogg stream. Images must be real PNG or JPEG. Anything else is rejected and deleted.
- **Limits:** 1 MB per chart, 50 MB per audio file, 5 MB per image, 25 results per page. A source that times out (5 s) or errors is skipped. One broken source never breaks the marketplace.
- **HTTPS only.** No redirects to `http:`, and no private or local addresses (localhost, 10.x, 192.168.x and so on), except a source the player explicitly added as local.
- **Every result shows where it came from and its license.** The same song from several sources appears once, with a choice of source. Openly licensed results (Creative Commons, CC0, public domain) get a clear badge saying the files are free to download and keep. Any other license is shown as the source states it, with a link to the source's terms.
- **Sources are the player's choice.** Riffover ships with its own source and doesn't vet, approve or restrict which others a player adds; it publishes none of them. The player adds others by pasting a URL in settings, by a `riffover://add-source?url=…` link (which asks for confirmation), or from their account on the website. The account option works for players who only have a guitar controller in hand.

## What a source is responsible for

- **Rights.** Audio, charts and art are all allowed. You're responsible for what you distribute: only deliver what you have the right to, and label its license honestly. Riffover shows your license and policies with every result and doesn't host or republish anything from your source.
- **Takedowns.** Publish a content policy and honor it; rights holders contact you, not Riffover.
- **Stability.** Keep `id`s stable and `sha256` values accurate. Send `Cache-Control` headers; Riffover respects them.

## Later (not in v1)

- **Accounts** for paid or private catalogs: the OAuth 2.0 device flow. The game shows a short code, and the player approves it on their phone. No typing on a guitar.
- **Ratings and play counts** reported back to the source.
