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
songs/<id>/guitar.ogg              guitar stem, when the song has one
songs/<id>/chart.mid               the chart (Frets on Fire notes.mid): hand-made, or made by tools/chartgen
songs/<id>/cover.png               cover art: the pack's, or a plain generated one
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

Optional per-song fields (clients ignore what they don't know):

| Field | Meaning |
| --- | --- |
| `chart` | Who made the chart: `{ "origin": "generated", "generator": "riffover-learn-cs", "version": "1.4.0" }` for one made by Riffover's charter. Absent means hand-made (`"origin": "authored"`) |
| `sourceUrl` | The page the song and its license come from |

## Publish

```sh
python tools/catalog/publish.py <songs folder> [--dry-run] [--save=catalog.json]
```

`<songs folder>` holds the folders named in `songs.json`: the two Debian Frets on Fire packs unpacked side by side (see [`tools/eval`](../eval/README.md#songs)), plus a `cc-<source>/<id>/` folder per song added from other sources (its `song.ogg`, `notes.mid`, `cover.png`, `license.txt` and `readme.txt`, built as described in [catalog sources](../../docs/catalog-sources.md)). The audio isn't committed here. `--save` writes the catalog it would publish to a file, to check it first.

Credentials come from the environment: `CLOUDFLARE_ACCOUNT_ID`, plus either `CLOUDFLARE_API_TOKEN` (with R2 edit) or `CLOUDFLARE_GLOBAL_API_KEY` and `CLOUDFLARE_EMAIL`. A file that the live catalog already lists with the same hash isn't uploaded again. The catalog goes up last, so it never names a file that isn't there yet.

## Adding a song

Only songs whose license allows redistribution in a game that may be sold: CC0, CC BY, CC BY-SA, or a permissive license like MIT. Never NC or ND. Follow the [sourcing policy](../../docs/catalog-sources.md#sourcing-policy): check the license on the authoritative page and record it.

1. Convert the audio to Ogg Vorbis (44.1 kHz, quality 5, no clipping) as `song.ogg` (plus `guitar.ogg` if there's a separate guitar stem).
2. No hand-made chart? Make one with [`tools/chartgen`](../chartgen/README.md) and check its numbers.
3. Put the license text in `license.txt` and a `readme.txt` with the credit, source page, license, date checked, what was changed, and who made the chart.
4. Add an entry to `songs.json`: a credit line that meets the license (and says the chart was generated, and for BY-SA that the chart shares the license), `sourceUrl`, `licenseCheckedOn`, `chart` for a generated chart, and the files.
5. Publish, then add it to [catalog sources](../../docs/catalog-sources.md).

## Current songs

299 songs: the 8 from the Frets on Fire packs with their hand-made charts, and 291 charted by Riffover's charter.

| Artist | Songs | License | Chart |
| --- | --- | --- | --- |
| Muldjord (El Senator) | 4 | CC BY-SA 3.0 | hand-made |
| Sectoid | 4 | MIT | hand-made |
| Kevin MacLeod | 80 | CC BY 4.0 | generated |
| TeknoAXE | 99 | CC BY 4.0 | generated |
| Ozzed | 36 | CC BY-SA 3.0 | generated |
| Eric Skiff | 12 | CC BY 4.0 | generated |
| Balthasar | 2 | CC BY 3.0 | generated |
| Mathias Klingner | 14 | CC BY 3.0 | generated |
| Balthasar | 2 | CC BY 4.0 | generated |
| Choknuty Propeller | 12 | CC BY 4.0 | generated |
| Voodoo Puppets | 5 | CC BY 3.0 | generated |
| Kerosyn | 9 | CC BY-SA 4.0 | generated |
| Kenji | 7 | CC BY-SA 3.0 | generated |
| Shearer | 4 | CC BY-SA 4.0 | generated |
| Sonatema | 5 | CC0 1.0 | generated |
| Steve Pordon | 4 | Public domain | generated |

Every song, with its source page and credit: [docs/catalog-sources.md](../../docs/catalog-sources.md).
