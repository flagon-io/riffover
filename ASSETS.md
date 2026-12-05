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
| `audio/README.md` | Notes on optional crowd sounds | Written for this project | MIT (this repo) | Yes |

The `*.import` and `*.uid` files next to these are Godot metadata generated from them.

**No audio files ship yet.** Crowd, count-in and UI sounds are synthesized at runtime
(`game/src/Audio/Synth.cs`). Any samples added to `game/assets/audio/` later need an entry here
(CC0 or original recordings).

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
