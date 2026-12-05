# Song catalog

Freely licensed songs that players can download in the game and play without a music app. They're served from the Cloudflare R2 bucket `riffover-content` at **https://content.riffover.com**.

| File | What it is |
| --- | --- |
| [`songs.json`](songs.json) | Every listed song: id, title, artist, license, credit, and which files to publish |
| [`publish.py`](publish.py) | Builds `catalog.json` from `songs.json` and a folder of song files, then uploads what changed |

## Layout in the bucket

```
catalog/v1/catalog.json            the listing the game reads (cached 5 minutes)
songs/<id>/song.ogg                backing track (everything but the guitar)
songs/<id>/guitar.ogg              guitar stem
songs/<id>/chart.mid               the hand-made chart (Frets on Fire notes.mid)
songs/<id>/cover.png               cover art, when the pack has one
songs/<id>/license.txt, readme.txt license and credit files the license requires
```

Song files are immutable: they're cached for a year. To change a song, give it a new id.

`catalog.json`:

```json
{
  "version": 1,
  "updated": "2026-12-05T06:50:00Z",
  "base": "https://content.riffover.com",
  "songs": [
    {
      "id": "sectoid-feelings",
      "title": "Feelings",
      "artist": "Sectoid",
      "durationSec": 288.003,
      "license": { "id": "mit", "name": "MIT", "url": "https://opensource.org/license/mit" },
      "credit": "\"Feelings\" composed and performed by Sectoid. Copyright (c) 2007 Sectoid, MIT License.",
      "source": "Frets on Fire song pack by Sectoid (Debian: fretsonfire-songs-sectoid)",
      "files": {
        "song":    { "path": "songs/sectoid-feelings/song.ogg",   "size": 6183445, "sha256": "…" },
        "guitar":  { "path": "songs/sectoid-feelings/guitar.ogg", "size": 5418663, "sha256": "…" },
        "chart":   { "path": "songs/sectoid-feelings/chart.mid",  "size": 8620,    "sha256": "…" },
        "license": { "path": "songs/sectoid-feelings/license.txt", "size": 1074,   "sha256": "…" }
      }
    }
  ]
}
```

File paths are relative to `base`. A client must check each file's `sha256` after downloading it.

## Publish

```sh
python tools/catalog/publish.py <songs folder> [--dry-run]
```

`<songs folder>` holds the folders named in `songs.json`. For the current songs, that's the two Debian Frets on Fire packs unpacked side by side (see [`tools/eval`](../eval/README.md#songs)).

Credentials come from the environment: `CLOUDFLARE_ACCOUNT_ID`, plus either `CLOUDFLARE_API_TOKEN` (with R2 edit) or `CLOUDFLARE_GLOBAL_API_KEY` and `CLOUDFLARE_EMAIL`. A file that the live catalog already lists with the same hash isn't uploaded again. The catalog goes up last, so it never names a file that isn't there yet.

## Adding a song

Only songs whose license allows redistribution. Add an entry to `songs.json` with a credit line that meets the license, and list the license file (and any readme the license asks to keep) under `files`. Then publish.

## Current songs

| Song | Artist | License |
| --- | --- | --- |
| Armygeddon, Chaos God, Internal Degeneration, Mutilated Mime | Muldjord (El Senator) | CC BY-SA 3.0 |
| Escape from Chaosland, Feelings, Metal Madness, War of Freedom | Sectoid | MIT |

All eight come from the freely licensed Frets on Fire song packs, with their hand-made charts.
