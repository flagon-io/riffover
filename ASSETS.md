# Assets

Every non-code file the game ships, where it came from, and its license. Code (including the
shaders) is covered by the repo's [MIT license](LICENSE). Anything added to `game/assets/` must be
listed here with a source and a license that allows redistribution.

## game/assets

| File | What | Source | License | Redistributable |
| --- | --- | --- | --- | --- |
| `fonts/Anton-Regular.ttf` | Display font (Anton 2.116, Vernon Adams) | [googlefonts/AntonFont](https://github.com/googlefonts/AntonFont) via Google Fonts | SIL OFL 1.1 (`fonts/OFL-Anton.txt`) | Yes, with the license file |
| `fonts/InstrumentSans.ttf` | UI font (Instrument Sans 1.000) | [Instrument/instrument-sans](https://github.com/Instrument/instrument-sans) via Google Fonts | SIL OFL 1.1 (`fonts/OFL-InstrumentSans.txt`) | Yes, with the license file |
| `fonts/GeistMono.woff2` | Mono font (Geist Mono) | [vercel/geist-font](https://github.com/vercel/geist-font) (binary's download source not recorded; see notes) | SIL OFL 1.1 (`fonts/OFL-GeistMono.txt`) | Yes, with the license file |
| `fonts/OFL-*.txt` | License texts for the fonts above | The font projects | SIL OFL 1.1 | Yes |
| `brand/wordmark.svg` | Riffover wordmark | Made for this project | Not MIT: brand art, see [TRADEMARKS.md](TRADEMARKS.md) | Yes |
| `shaders/*.gdshader` | Stage shaders (ported from `web/components/stage/shaders.ts`) | Written for this project | MIT (this repo) | Yes |
| `audio/README.md`, `audio/CREDITS.txt` | Notes on the crowd sounds, and their credits | Written for this project | MIT (this repo) | Yes |
| `audio/murmur.ogg` | Crowd murmur loop (cut from "large-crowd-medium-distance-stereo", eguobyte) | [Wikimedia Commons](https://commons.wikimedia.org/wiki/File:360703_eguobyte_large-crowd-medium-distance-stereo.wav) (from Freesound 360703) | CC0 1.0 | Yes |
| `audio/roar.ogg`, `audio/cheer.ogg` | Crowd roar and cheer (excerpts of "Football game Austria vs. Sweden", Work With Sounds / Torsten Nilsson) | [Wikimedia Commons](https://commons.wikimedia.org/wiki/File:WWS_FootballAustriavs.Sweden.ogg) | CC BY 4.0 (credited in `audio/CREDITS.txt` and `game/THIRD_PARTY_NOTICES.txt`) | Yes, with attribution |
| `audio/cheer_2.ogg` | Applause (cut from "applause-2", Sandermotions) | [Wikimedia Commons](https://commons.wikimedia.org/wiki/File:277021_sandermotions_applause-2.wav) (from Freesound 277021) | CC0 1.0 | Yes |
| `audio/applause.ogg` | End-of-set applause (cut from "Sound Effects - Applause after a concert", Amada44) | [Wikimedia Commons](https://commons.wikimedia.org/wiki/File:Sound_Effects_-_Applause_after_a_concert.ogg) | CC0 1.0 | Yes |

The `*.import` and `*.uid` files next to these are Godot metadata generated from them.

Licenses for the sounds were checked on each file's Commons page on 2026-12-05. The groan,
count-in clicks, miss clunk and menu blips are still synthesized at runtime
(`game/src/Audio/Synth.cs`). Any samples added to `game/assets/audio/` need an entry here and in
`game/assets/audio/CREDITS.txt` (CC0 or CC BY only).

## Elsewhere in the repo

| File | What | Source | License |
| --- | --- | --- | --- |
| `game/icon.svg` | Game icon | Made for this project | Not MIT: brand art, see [TRADEMARKS.md](TRADEMARKS.md) |
| `brand/riffover-mark.svg` | Logo mark | Made for this project | Not MIT: brand art, see [TRADEMARKS.md](TRADEMARKS.md) |
| `web/app/icon.svg` | Site favicon | Made for this project | Not MIT: brand art, see [TRADEMARKS.md](TRADEMARKS.md) |
| `docs/images/*.svg` | Documentation diagrams | Made for this project | MIT (this repo) |

The website loads Anton, Instrument Sans and Geist Mono through `next/font/google` at build
time (SIL OFL 1.1). The one font file committed under `web/` is `web/assets/fonts/Anton-Regular.ttf`, a copy of
the game's, with its license (`web/assets/fonts/OFL-Anton.txt`): the share images (`opengraph-image.tsx`)
render text with it at build time.

## Notes

- The OFL lets the fonts be bundled and redistributed with the game as long as the license text
  travels with them and the fonts aren't sold on their own. Exported builds include the
  `OFL-*.txt` files.
- **Check:** `fonts/GeistMono.woff2`. Geist Mono is OFL and its license file is included, but
  where this particular binary was downloaded from wasn't recorded, and as a compressed WOFF2
  its embedded metadata wasn't verified here (Anton and Instrument Sans were: both carry the
  OFL notice in their name tables). Replacing it with `GeistMono-Regular.ttf` from the
  upstream vercel/geist-font release removes the doubt.
