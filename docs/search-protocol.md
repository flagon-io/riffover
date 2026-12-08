---
title: Riffover source protocol
description: "The HTTP protocol for running your own source of songs and charts that players can add to Riffover."
section: Reference
order: 2
---

# Riffover source protocol

Riffover's official source implements this protocol at `https://api.riffover.com/explore` (the website's `/api/explore` routes, see [api.md](api.md)), and the game's Explore reads any source that speaks it. The implementation is shared: [`packages/source`](https://github.com/flagon-io/riffover/tree/main/packages/source) answers for the official source and for the [song server](song-server.md) players run to share their song folders. The protocol identifier is `riffover-source/1`.

A **source** is a web service that Riffover can search for songs. Riffover's official source is one; anyone else (a charting community, a label, a store, a friend with a folder of charts) can run another. Players add a source by its URL, and its results appear in Explore next to everything else, marked with the source's name.

A source can return either of these:

- **Chart only:** the notes (frets, timing, sustains). The player plays the song from their own music app, the way Riffover always works.
- **Full package:** the chart plus the audio and artwork. Riffover then plays the song itself, which is the only way a song works on a machine without a music app.

All endpoints are plain HTTPS `GET` requests that return JSON (`application/json; charset=utf-8`). There are no cookies, no sessions and no authentication. Sources should answer CORS requests from any origin and send `Cache-Control` headers.

## Manifest: `GET {base}/`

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

Riffover ignores fields it doesn't know. A source must implement `search`; every other endpoint is optional. Without `browse`, Explore's front page falls back to `/songs?sort=new`.

Bodies use camelCase and the `{ "items", "next" }` shape below, unlike the snake_case, envelope-free Riffover REST API: a source is anyone's server, and the protocol keeps its own small, fixed shape so the game can read every source the same way.

A parameter the source can't accept (an unknown `part`, a negative `limit`, a cursor it didn't issue) gets a `422` with a JSON `message`. An unknown `sort` is ignored instead.

## Search: `GET {base}/songs`

| Parameter    | Meaning |
|--------------|---------|
| `q`          | Free text: matched against title, artist, album and charter. |
| `artist`, `title` | Exact-ish fields, when Riffover knows them. |
| `part`       | `guitar`, `bass`, `drums` or `vocals`: only songs with a chart for this part. |
| `difficulty` | A difficulty id (`easy`, `medium`, `hard`, `expert`, `expert_plus`): only songs charted at this level. |
| `min_sec`, `max_sec` | Song length range. |
| `delivers`   | `chart` or `package`: only results of that kind. |
| `sort`       | `relevance` (default), `new`, `popular`, `title`, `artist`. A source may ignore sorts it doesn't support. |
| `cursor`, `limit` | Paging. `limit` defaults to 25, max 100. |
| `ids`        | Optional: comma-separated song ids (at most 100): only those songs, in any order; ones the source no longer lists are left out. Riffover uses it to check whether charts a player installed have been updated. A source that ignores it is fine: the game only compares results whose ids it asked for. |

Response:

```jsonc
{
  "items": [ /* Song, below */ ],
  "next": "opaque-cursor-or-null"
}
```

## Match what's playing: `GET {base}/match`

The core use: the player is already listening to something, so Riffover asks every source for charts of that exact recording. No typing involved.

Parameters: `artist`, `title` (required), `duration_sec` (the music app's reported length) and optionally `album`. Return the best matches first, in the same shape as search. Treat a length within ±2 seconds as the same recording, the same tolerance Riffover's track keys use; the game drops results further off than that.

Compare names the way Riffover's track keys do, so "Song (Remastered 2011)" by "Artist feat. Guest" matches "Song" by "Artist": `tools/fixtures/track-keys.json` lists the cases, and the game's `TrackKeys` and the website's `web/lib/explore/track-keys.ts` both pass it. The official source tries exact normalized names first, then a looser pass (similar names within ±2 s, or the same names on a listing whose length isn't known).

## Suggest: `GET {base}/suggest?q=`

Autocomplete for the on-screen keyboard: `{ "suggestions": ["Artist — Title", ...] }`, at most 10. It should respond fast (under 300 ms).

## Browse: `GET {base}/browse`

Rows for Explore's front page, so players with a guitar controller can find songs without typing:

```jsonc
{ "rows": [ { "id": "new", "title": "New", "items": [ /* Song */ ] } ] }
```

Row ids are the source's own, but these are recommended so rows mean the same thing on every source: `new`, `free` (openly licensed, free to keep), `authored` (charts made by a person), `generated`, and `part-guitar`, `part-bass`, `part-drums`, `part-vocals`. Leave out empty rows. The game shows at most 12 rows.

## Song

```jsonc
{
  "id": "abc123",                       // stable within this source; [A-Za-z0-9_-], max 64
  "title": "Song Title",
  "artist": "Artist",
  "album": "Album",                     // optional
  "durationSec": 215.4,                 // length of the recording the chart follows; 0 when unknown
  "recording": "https://…",             // optional: a page identifying the exact recording
  "charter": "Name",                    // who made the chart
  "chartOrigin": "authored",            // "authored" (made by a person) or "generated"
  "parts": {                            // charted parts → difficulties → note counts
    "guitar": { "easy": 212, "medium": 340, "hard": 512, "expert": 701 },
    "drums": { "expert": 980, "expert_plus": 1112 }
  },
  "license": {                          // license of what's delivered
    "id": "CC-BY-SA-4.0",               // SPDX id, or "proprietary"
    "name": "CC BY-SA 4.0",             // optional: how to show it; the id when missing
    "url": "https://creativecommons.org/licenses/by-sa/4.0/",
    "credit": "\"Song\" by Artist, CC BY-SA 4.0. Chart by Name."
  },
  "cover": "https://…/cover.jpg",       // optional, for the listing
  "updatedAt": "2026-12-05T00:00:00Z",
  "version": 3,                         // optional: goes up each time the chart is updated
  "rating": { "up": 197, "down": 13 },  // optional: players' 👍/👎 on the chart
  "files": [                            // what Riffover downloads when the player confirms
    { "role": "chart", "format": "mid", "url": "https://…/notes.mid",
      "size": 48213, "sha256": "…" },
    { "role": "ini", "format": "ini", "url": "https://…/song.ini",
      "size": 412, "sha256": "…" },
    { "role": "song", "format": "ogg", "url": "https://…/song.ogg",
      "size": 6120443, "sha256": "…" }  // only in a full package
  ]
}
```

**File roles:** `chart` (exactly one, unless there's a `package`), `ini` (the `song.ini` shipped beside the chart; optional), `package` (a whole song in one file, see below), `song`, `guitar`, `bass`, `drums`, `vocals`, `keys`, `rhythm` (audio stems), `cover`, `license`, `readme`.

**Parts and difficulties:** `parts` keys are instruments (`guitar`, `bass`, `rhythm`, `keys`, `drums`), each mapping difficulty ids to note counts. Difficulty ids are open-ended: the known ones are `easy`, `medium`, `hard`, `expert` and `expert_plus` (Expert with the 2x kick notes, for drums). List only the difficulties the part has. A client shows a difficulty id it doesn't know by its raw name, and never rejects a result for one.

**Chart formats:** `mid` (a `notes.mid`) and `chart` (a `notes.chart`): the community's formats, which Riffover keeps its own charts in too (see [chart-format.md](chart-format.md)).

**Song info format:** `ini` (a `song.ini`, for the `ini` role).

**Package formats:** `sng` (the single-file song package used by community chart tools) and `zip` (a zipped song folder, below).

**Audio formats:** `ogg` (Vorbis), `opus` and `mp3`.

**Rating:** `rating` is optional, and a third-party source may leave it out. Riffover's own source sends it on every result: the 👍 and 👎 counts from signed-in players who finished a run of the chart (zeros before anyone has voted), filled in when the response is made and possibly a few minutes behind in cached responses. Players vote from the game ([the rating endpoint](api.md#rating-a-chart)); Riffover's source ranks `sort=popular` by the lower bound of the Wilson score interval (95%) on the 👍 share, so a few lucky votes don't outrank many.

A result with only a `chart` file is a chart-only result. A result with a `song` file, or a `package` that contains audio, is a full package. File URLs may be short-lived signed URLs: Riffover fetches them right after the player confirms. They don't have to be on the source's own domain.

## Community song folders and packages

Riffover reads the formats the rhythm-game charting community already uses (see [importing-charts.md](importing-charts.md)). A source can deliver songs exactly as charters publish them, with no conversion:

- **`sng`**: one `.sng` file. Riffover reads its metadata, chart and audio.
- **`zip`**: a zipped song folder: `song.ini`, `notes.chart` or `notes.mid`, audio stems (`song.ogg`, `guitar.ogg`, `drums.ogg` and so on), and optionally `album.png` or `album.jpg`. Its contents may sit at the root of the archive or inside one top-level folder.

Riffover unpacks a package into its own library and reads it with the same importer as a songs folder on disk. Fill the Song fields from `song.ini`:

| Song field | From `song.ini` |
|---|---|
| `title`, `artist`, `album` | `name`, `artist`, `album` |
| `charter` | `charter` (or `frets`) |
| `durationSec` | `song_length` ÷ 1000 |
| `parts` | `diff_guitar`, `diff_drums` and so on: a part with `-1` isn't charted. Note counts are optional; send `0` when you don't know them. |
| `chartOrigin` | `authored` |

Archives get extra checks: at most 300 MB unpacked and 64 files. Only known file types are extracted (`.ini`, `.chart`, `.mid`, `.sng`, audio, images, `.txt`); paths that try to leave the folder are rejected; and nothing executable is ever extracted or run.

### Putting an existing chart index on Explore

A source can be a thin adapter in front of a community chart index or download site that already exists. The adapter translates its search into `/songs` and `/match`, and points `files` at the index's own download URLs. Since file URLs may live on any domain, the adapter hosts nothing itself. Any such adapter should identify the index it fronts in its manifest's `description` and `homepage`, and honor the index's own terms and rate limits.

## What Riffover guarantees players

A source is untrusted input, and the client treats it that way:

- **Nothing downloads without the player confirming.** The confirm shows the song, the source, the size and the license.
- **Every file is checked.** Its size and sha256 must match what the result declared. A chart must parse with Riffover's own readers. Audio must be a valid stream in a supported format. Images must be real PNG or JPEG. Packages are unpacked with the archive checks above. Anything else is rejected and deleted.
- **Limits:**
  - Files: 2 MB per chart (the same limit as uploads to Riffover), 50 MB per audio file, 5 MB per image, 256 KB per text file (`license`, `readme`), 200 MB per package (`sng` or `zip`), 16 files per song.
  - Responses: 64 KB for the manifest, 32 KB for `/suggest`, 1 MB for a page of `/songs` or `/match`, 2 MB for `/browse`. 25 results per page, 10 suggestions, 12 rows.
  - A source that times out (5 s), errors or goes past a limit is skipped. One broken source never breaks Explore, and its last answer stays on screen, marked as saved.
- **HTTPS only.** No redirects to `http:`, at most 3 redirects, and no private or local addresses (localhost, 10.x, 192.168.x and so on), checked against what the host name actually resolves to. The exception is a source the player explicitly added as local, by typing its address in settings.
- **A proxy on the local network is blocked too, unless the player allows it.** Office networks and VPN tools often send web traffic through a proxy at a local address, and the local-address rule refuses it by default. With **Settings → EXPLORE SOURCES → LOCAL PROXY** turned on (BLOCKED by default, ALLOWED once the player turns it on), Explore may connect to the system proxy even at a local address. Source links that point at local addresses stay blocked either way. With it off, a blocked proxy's error says to turn it on. Catalog downloads, updates and accounts were never affected: they use the system proxy as plain HTTP.
- **Every result shows where it came from and its license.** The same song from several sources appears once, with a choice of source. Openly licensed results (Creative Commons, CC0, public domain) get a clear badge saying the files are free to download and keep. Any other license is shown as the source states it, with a link to the source's terms.
- **Sources are the player's choice.** Riffover ships with its own source and doesn't vet, approve or restrict which others a player adds; it publishes none of them. The player adds others by typing or pasting a URL in Settings → EXPLORE SOURCES (`F4` in EXPLORE opens it), or by a `riffover://add-source?url=…` link. Either way the game reads the manifest first and shows the source's name, description and policies; nothing is added until the player confirms. Links can't add local sources. The official source can be turned off and back on, but not removed.

## What a source is responsible for

- **Rights.** Audio, charts and art are all allowed. You're responsible for what you distribute: only deliver what you have the right to, and label its license honestly. Riffover shows your license and policies with every result and doesn't host or republish anything from your source.
- **Takedowns.** Publish a content policy and honor it; rights holders contact you, not Riffover.
- **Stability.** Keep `id`s stable and `sha256` values accurate. Send `Cache-Control` headers; Riffover respects them.

## Later

- **Adding sources from a Riffover account** on the website, for players who only have a guitar controller in hand.
- **Signed listings**, so a player can tell a source's results haven't been changed on the way.
- **Accounts** for paid or private catalogs: the OAuth 2.0 device flow. The game shows a short code, and the player approves it on their phone. No typing on a guitar.
- **Ratings and play counts** reported back to the source.
