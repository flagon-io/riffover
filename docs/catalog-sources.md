---
title: Catalog sources
description: "Where every free song in Riffover's catalog comes from, its license and credit, and the rules for adding more."
section: Reference
order: 3
---

# Catalog sources

Every song in the free catalog (`tools/catalog/songs.json`, served from cdn.riffover.com) is openly licensed for redistribution, including in a game that may be sold. This page lists where each one came from, its license and its credit, and the rules for adding more.

## Sourcing policy

**Licenses we accept:** CC0, verified public domain (the recording as well as the composition), CC BY 3.0 / 4.0, CC BY-SA 3.0 / 4.0, and permissive code-style licenses (MIT and similar) when an artist uses one.

**Never:** NonCommercial (NC) or NoDerivatives (ND) licenses; "free to download" with no license; "no copyright" claims on video platforms; stems or audio ripped from anywhere; anything whose license is unclear. When in doubt, leave it out.

**For each song:**

- Check the license on the authoritative page: the artist's or label's own page, or the archive's per-track license field. Record the page (`sourceUrl`), the license, and the date checked (`licenseCheckedOn`) in `songs.json`.
- Credit the way the artist asks (the exact attribution text when they give one). The credit is in `songs.json` and in the song's `readme.txt`; the full license text is its `license.txt`. Both ship with the song.
- Say what changed: the audio is converted to Ogg Vorbis and, if it would clip, its level lowered; the readme says so.
- **Charts are hand-made, and licensed too.** A person charted it, and the chart carries a license that allows redistribution (or the charter's written permission, recorded). "No license stated" isn't enough. Credit the charter next to the artist. Riffover's own charter doesn't make catalog charts: it's for songs players learn themselves.
- **Retimed charts:** when a hand-made chart is out of step with the audio, Riffover may retime it with an offset and a linear drift, and nothing else: only the MIDI tempo map is rewritten, and every note, lane, length and difficulty stays as charted. The retimed chart must line up as well as the Frets on Fire packs' charts do (within about -30 to +35 ms in every minute of the song, by onset alignment); one that needs more than offset and drift stays out. The credit, the readme and the table below say "retimed", with the numbers.
- **Share-alike:** a chart is an adaptation of the song, so for a CC BY-SA song the chart is shared under the same license, and the credit says so.
- Covers: the release's own cover only when its license clearly covers the artwork; otherwise a plain generated cover (title and artist on a colour field). Never images from elsewhere.
- Download politely: one file at a time, with pauses, following each site's terms and robots rules.
- Real drum parts are a big plus; guitar-forward songs (rock, metal, punk, blues) play best.

## The songs

10 songs, all with hand-made charts: 8 from the Debian Frets on Fire song packs, and 2 from Fervi's Frets on Fire pack, retimed by Riffover to line up with the audio. Licenses were checked on 2026-12-05.

| Song | Artist | License | Chart | Page | Credit |
| --- | --- | --- | --- | --- | --- |
| Armygeddon | Muldjord | [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) | hand-made | Debian package | "Armygeddon" composed by El Senator of Muldjord (www.muldjord.com). CC BY-SA 3.0. Hand-made chart from the same pack. |
| Chaos God | Muldjord | [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) | hand-made | Debian package | "Chaos God" composed by El Senator of Muldjord (www.muldjord.com). CC BY-SA 3.0. Hand-made chart from the same pack. |
| Internal Degeneration | Muldjord | [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) | hand-made | Debian package | "Internal Degeneration" composed by El Senator of Muldjord (www.muldjord.com). CC BY-SA 3.0. Hand-made chart from the same pack. |
| Mutilated Mime | Muldjord | [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) | hand-made | Debian package | "Mutilated Mime" composed by El Senator of Muldjord (www.muldjord.com). CC BY-SA 3.0. Hand-made chart from the same pack. |
| Escape from Chaosland | Sectoid | [MIT](https://opensource.org/license/mit) | hand-made | Debian package | "Escape from Chaosland" composed and performed by Sectoid. Copyright (c) 2007 Sectoid, MIT License. |
| Feelings | Sectoid | [MIT](https://opensource.org/license/mit) | hand-made | Debian package | "Feelings" composed and performed by Sectoid. Copyright (c) 2007 Sectoid, MIT License. |
| Metal Madness | Sectoid | [MIT](https://opensource.org/license/mit) | hand-made | Debian package | "Metal Madness" composed and performed by Sectoid. Copyright (c) 2007 Sectoid, MIT License. |
| War of Freedom | Sectoid | [MIT](https://opensource.org/license/mit) | hand-made | Debian package | "War of Freedom" composed and performed by Sectoid. Copyright (c) 2007 Sectoid, MIT License. |
| All the Time (The Hayburner Mix) | SackJo22 | [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/) | hand-made by Fervi, retimed (offset -116 ms, drift -19 ms/min; notes unchanged) | [source](https://ccmixter.org/files/SackJo22/54441) | "All The Time: The Hayburner Mix (with Blue Wave Theory)" by SackJo22 (ccmixter.org), using "Hayburner" by Blue_Wave_Theory. CC BY 3.0. Hand-made chart by Fervi (IntinteDAO), CC BY 3.0, retimed by Riffover (offset -116 ms, drift -19 ms/min; notes unchanged). |
| Recycle Our Love | Admiral Bob | [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) (audio CC BY 3.0) | hand-made by Fervi, retimed (offset -166 ms, drift -1.5 ms/min; notes unchanged) | [source](https://ccmixter.org/files/admiralbob77/24676) | "Recycle Our Love" by Admiral Bob (ccmixter.org). Audio CC BY 3.0. Hand-made chart by Fervi (IntinteDAO), retimed by Riffover (offset -166 ms, drift -1.5 ms/min; notes unchanged); the chart shares its license, CC BY-SA 3.0. |

### By source

| Source | Songs | License | Where the license is stated |
| --- | --- | --- | --- |
| Frets on Fire song pack by Muldjord (Debian `fretsonfire-songs-muldjord`) | 4 | CC BY-SA 3.0 | The pack's readme and license files |
| Frets on Fire song pack by Sectoid (Debian `fretsonfire-songs-sectoid`) | 4 | MIT | The pack's license file |
| [Frets on Fire song pack by Fervi (IntinteDAO)](https://github.com/IntinteDAO/FretsOnFire-Songs-GuitarMaster), audio from [ccMixter](https://ccmixter.org/) | 2 | Audio CC BY 3.0; charts CC BY 3.0 and CC BY-SA 3.0 | Each pack folder's `LICENSE.md` (the chart); each ccMixter page, and every source it samples (the audio) |

## Looked at and left out

The audio sources below were checked for licensing. Openly licensed audio with no hand-made chart can't join the catalog, but a song here that a charter charts under an open license can.

| What | Why |
| --- | --- |
| Other Frets on Fire / rhythm-game song packs | Besides the Debian packs and Fervi's, no pack with hand-made charts and a clear CC or permissive license turned up. Community chart sites state no license (or "all rights reserved"). The original Frets on Fire songs may not be distributed, modified or used commercially (its copying.txt), and its GPL tutorial is a narrated lesson, not a song. The YARG setlist is licensed for YARG only |
| Fervi's Frets on Fire pack: 11 more ccMixter songs (Astronaut, Traveling Lights, Unbutton, Your Day, Wanderer, Tell Somebody, Things Change, My Kinda Girl, Fish In The Sea, The Singularity, City Life) | Audio (CC BY 3.0) and charts are licensed, but none can be resynced with confidence. One offset and drift leaves some minutes 150 to 300 ms off. A section-by-section tempo map (fitted by onset cross-correlation) still leaves Astronaut, Traveling Lights, Unbutton, Your Day, Wanderer, Tell Somebody, Things Change and Fish In The Sea with minutes 200 to 390 ms off. City Life's fit would put its first note before the audio starts. My Kinda Girl and The Singularity passed on the original audio, but a second detector disagreed on My Kinda Girl (+230 ms), and The Singularity's reading flipped to -340 ms in its first minute once its too-hot audio was brought under full scale. The deeper problem: Fervi charted on a fixed 118 BPM grid, and onsets alone can't tell a section that's right from one that's a whole 8th note off (on Armygeddon, a known-good chart, the same fit locks onto -355 ms). They need a person to resync by ear, or the charter |
| Fervi's pack: Josh Woodward songs (12) | Josh Woodward's FAQ adds terms beyond CC BY (see below) |
| Fervi's pack: Obsidian Shell (Vermocsar, Starfall, Ezer Ev, Farewell) | The pack says CC BY-SA 3.0, but the albums on the Internet Archive (Angelic Asylum, Elysia) are CC BY-NC-ND |
| Fervi's pack: "Collides" (Destinazione Altrove), "Kinda Feeling It" (masterakuma99) | The ccMixter page for "Collides" is gone, and the audio site for "Kinda Feeling It" refuses automated requests, so neither license could be checked |
| fullcombo.net (original songs written and charted by Clone Hero composers), TSMB2's original songs | Hand-made, often full-band charts with real drum parts, but no license is stated; they could join with the composers' permission |
| Free Music Archive | Its robots rules turn away AI agents, so it wasn't crawled. Tracks there carry per-track licenses; a person can pick CC BY / BY-SA tracks by hand |
| Brad Sucks | His site no longer states a license for the albums |
| Josh Woodward | CC BY 4.0, but the FAQ adds terms beyond the license (credit shown every session the music plays) |
| audionautix.com | CC BY 4.0, but the site adds that the music "must be part of some other created works", which is unclear for a downloadable song |
| A netlabel release that mixes original songs with mashups of commercial recordings | The label's licensing can't be trusted track by track |
| Releases tagged as built on samples, or with unclear or offensive content | Ambiguous |
| A CC music platform whose API needs an account key | No account was created; tracks there would need a key or picking by hand |
| OpenGameArt.org | Its robots rules turn away AI agents across the whole site, so it wasn't crawled. Many items there are CC0, CC BY or CC BY-SA; a person can pick them by hand (watch for fan covers of commercial game music) |
| Alexander Nakarada (creatorchords.com) | CC BY 4.0, but his music is registered with a video content-ID system: videos that don't credit him in the description get claimed, and the FAQ adds "You cannot re-distribute my original music alone under your own name". Those are terms beyond the license, so it needs a human decision; 57 rock, metal and electronic tracks would qualify otherwise |
| Chris Zabriskie | CC BY 4.0 with no extra terms, but his albums are ambient, experimental and piano; no drum-driven tracks to chart |
| Scott Buckley | CC BY 4.0, but his usage page adds terms (the music "must be synchronised with other media", no content-ID registration), and it's orchestral |
| Dan-O (danosongs.com) | The site no longer shows a catalog or a license |
| Kai Engel | Releases are all rights reserved or NonCommercial, and mostly ambient or neoclassical |
| Brad Sucks, Josh Woodward (rechecked) | Unchanged on 2026-12-05: no license on bradsucks.net (his albums page says all rights reserved), and Josh Woodward's FAQ still adds terms beyond CC BY (credit every session in a game, credit in videos and streams) |
| Releases on an online music store marked CC BY / BY-SA (Fractal Goblins II, dios trio "High On Bikes", Barracuda Bomb "Parallel Process", Spaceking, KissLiar, Space Weather EP, Impulses "Chroma", Dog Park Dissidents) | Licenses check out on each release page, but the store's acceptable use policy bars automated downloading and downloads go through a cart, so a person has to fetch them. Leave out Dog Park Dissidents' "Toxic" (a cover) and dios trio's "Fast Car" |
| Music-store releases whose page contradicts the CC badge (thedeadspells, Dee J Nelson, Aviators) and Cloudkicker | One page says the music is "no longer royalty free", one shows "Copyright ASCAP" beside CC BY, one is now all rights reserved; Cloudkicker's releases are CC BY-NC-SA |
| United States Air Force Band recordings on Wikimedia Commons | Public domain as US government works, but only in the United States, and some titles may be covers of other people's songs |
| Other rock and metal audio on Wikimedia Commons (Falconer, Waterflame and others) | The uploader isn't clearly the rights holder, or the license versions disagree |
| Steve Pordon tracks marked "(cc)" on his page | His default license is CC BY-NC-SA 3.0 (NonCommercial). Only the tracks his page marks "(public domain)" were taken, and not ones built on film samples |
| The Daft Club netlabel's rock releases (Icaria, Edge Of Attack, SUN GIANT) | Same label as the release that mixes originals with mashups of commercial recordings, so its licensing isn't trusted |
| Open Metal Records' other releases, most of Southern City's Lab | CC BY-NC-SA or BY-NC-ND (NonCommercial). Only Balthasar (OMR), Choknuty Propeller and Voodoo Puppets (SCL) are CC BY |
| Ozzed's site releases and "Don't be a Bitch Remix" | Mostly covers and remixes of game and holiday music, and a remix |
| Songs with profane titles (Ozzed "Satisfucktion"; Voodoo Puppets "Fucking Haribos", "Bat Is a Twat") | Licensed fine; left out for the title |
| ccMixter remixes (25 CC BY 3.0 rock, punk and funk tracks, 14 of them by Stefan Kartenberg) | Licenses check out (every source in each remix is CC BY 3.0 too), but ccMixter's file server refuses automated downloads (HTTP 403), so they weren't fetched. A person can download them; credit the remixer and each source |
| Eric Skiff "HHavok" | The download link on his music page is broken (404) |
