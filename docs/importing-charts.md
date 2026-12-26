---
title: Importing community charts
description: "Play community song folders (song.ini with notes.mid or notes.chart, and .sng packages) from your songs folders, read in place."
section: Guides
order: 3
---

# Importing community charts

Riffover plays the community's song folders: a folder per song with a `song.ini` and a `notes.mid` or `notes.chart`, or a single `.sng` package of the same files. It's the format Riffover keeps its own charts in too (see [chart format](chart-format.md)). Point Riffover at the folder that holds your songs (**Settings → Songs folder**) and every song in it shows up on the setlist.

Riffover follows the format as documented in [GuitarGame_ChartFormats](https://github.com/TheNathannator/GuitarGame_ChartFormats); the credits are in [chart format](chart-format.md).

Code: `game/src/Charts/Import/` and `game/src/Charts/MidiChart.cs` (engine-free, unit tested in `game/tests/Riffover.Tests/Import/`), `game/src/Main.Import.cs` (the settings entry and background scan), `game/src/Main.Local.cs` (a song's own audio), `SongLibrary` (setlist and matching).

## Using it

1. **Settings → Songs folder → Choose…** and pick the folder. Subfolders are searched too, so a folder of packs works.
2. The scan runs in the background. When it's done, a toast says how many songs were found and how many were skipped (the reason for each skipped song is in the log, `[import] skipped …`).
3. On the setlist, pick the song. If it came with its audio it plays right away (see [audio](#audio)); otherwise play it in your music app and the chart follows, like a learned song.

You can have as many songs folders as you like. On the **Songs folder** row, Enter rescans and ◀ ▶ switch to **ADD A FOLDER…** or **REMOVE n OF m**, one per folder, so one can go without the others. Riffover also rescans at startup. Songs installed from EXPLORE are in a folder the scan always includes. Removing a folder takes its songs off the setlist; your files and your scores are left alone. To drop one song, delete it from the songs folder and rescan (Forget on the setlist explains this instead of deleting, since the next scan would bring it back).

## Read in place

Your songs are never copied, converted or changed. The scan reads each song once to list it, and keeps only that listing in the user data folder:

```text
%APPDATA%\Riffover\imported\
  index.json      per song folder or .sng: a fingerprint (sizes and modified times of song.ini,
                  the chart files or the .sng), what the setlist shows (title, artist, album,
                  charter, tempo, length, genre, year, album track, note counts per part and
                  difficulty) or why it was
                  skipped, and when it was first found
```

When you play a song, its chart is read from where it is. A rescan only rereads songs whose fingerprint changed, so it's quick when nothing did. Because the files are never rewritten, everything in them Riffover doesn't play (venue, the 6-fret and pro guitar tracks, art, video) stays exactly as it was: there's a test that scans a folder and checks every byte and timestamp is unchanged. A songs folder that's missing at scan time (an unplugged drive) keeps its songs on the setlist until it's back or removed from Settings. Bump `ImportScanner.ConverterVersion` when what goes into the listing changes, so every song is read again.

## What's supported

Every feature below has a conformance test reading it from `notes.mid` and from `notes.chart` (and, where the writer handles it, writing it back), in `game/tests/Riffover.Tests/Import/` (`ConformanceTests`, `DrumTests`, `DotChartTests`, `SongIniTests`, `SngPackageTests`).

### Files

| Feature | Status |
| --- | --- |
| `notes.mid` | Supported. Used when a folder has both; `notes.chart` is tried when the MIDI has no playable part |
| `notes.chart` | Supported. A `.chart` and the equivalent `.mid` give the same chart (tested) |
| `.sng` packages | Supported: the open SngFileFormat (header, XOR mask, song.ini metadata, file index). Only the files needed are unmasked |
| `song.ini` | Supported: the `[song]` section in any case, UTF-8 / UTF-16 / Latin-1, comments and junk lines skipped, rich-text tags stripped from names. Without one, the `.chart`'s `[Song]` section, then the folder name (`Artist - Title`) |
| Zipped song folders | Not in songs folders: unzip them. EXPLORE installs zipped uploads as song folders |

### Parts and difficulties

| Feature | Status |
| --- | --- |
| Guitar, bass, rhythm, keys (5-fret) | Supported: `PART GUITAR` (or `T1 GEMS`, `PART GUITAR COOP`), `PART BASS`, `PART RHYTHM`, `PART KEYS`; `[*Single]` (or `DoubleGuitar`), `DoubleBass` (or `SingleBass`), `DoubleRhythm`, `Keyboard` |
| Drums | Supported: `PART DRUMS` / `PART DRUM`, `[*Drums]` (details below) |
| Easy, Medium, Hard, Expert | Supported. The part select lists exactly the difficulties the part has; a saved difficulty the song doesn't have plays the nearest one it does |
| Expert+ (2x kick) | Supported as its own difficulty: Expert plus the 2x kick notes (`.mid` 95, `.chart` N 32), shown as **Expert+** |
| A file with no `PART` tracks | Read whole as guitar (older single-track packs) |
| Vocals and harmonies | Read from `PART VOCALS` and `HARM1`-`HARM3` in notes.mid: pitches, lyrics, phrases, star power and percussion. The lead line is playable (Vocals on part select); harmonies aren't sung yet. Kept through every save. notes.chart has no sung pitches, only lyrics, which aren't read |
| 6-fret, pro guitar / bass, pro keys, venue | Not playable: Riffover has no such instrument. Kept untouched in the file |

### Guitar-style parts

| Feature | Status |
| --- | --- |
| Frets green to orange, sustains | Supported. Sustains a third of a beat or shorter are plain notes (or song.ini's `sustain_cutoff_threshold`) |
| Open notes, open chords | Supported: strum with no frets held. `.chart` N 7, `.mid` base-1 with `[ENHANCED_OPENS]`, and the SysEx open marker |
| Natural HOPOs | Supported with each format's own rule (`.mid` a third of a beat plus a tick, `.chart` 65/192 of a beat), or song.ini's `hopo_frequency` / `eighthnote_hopo` |
| Forced HOPO / strum | Supported: `.mid` base+5 / base+6 (absolute), `.chart` N 5 (flips the natural state) |
| Taps | Supported: `.mid` 104 and the SysEx tap marker, `.chart` N 6. Fret them any time, even after a miss |
| Star power | Supported as **Surge**: the chart's phrases fill the meter, whammy tops it up. Note 103 is star power when the file has no 116, or song.ini's `multiplier_note` / `star_power_note` says so. A part without star power gets phrases placed musically ([chart format](chart-format.md#surge-placement-gamesrcchartssurgeplannercs)) |
| Solos | Supported: a faint strip on the highway, a "SOLO!" banner, and a bonus when it ends (50 points a note hit, doubled for all of them) |
| Tremolo and trill lanes | Supported: notes in a lane can be hit late, so fast notes only need to be played about as fast; trills are played by fretting alone. Lanes are drawn on the highway |
| Big rock ending | Supported from `.mid` (120-124): play anything inside it for a bonus, paid if you hit the note after it. `.chart` has no marker for a guitar ending |

### Drums

| Feature | Status |
| --- | --- |
| Four-lane kit | Supported: kick, red, yellow, blue, green |
| Pro kit: cymbals and toms | Supported. `.mid` tom markers 110-112 (a pad is a cymbal unless marked), `.chart` cymbal markers 66-68 (a pad is a tom unless marked). Cymbals are drawn as domes. The kit is song.ini's `pro_drums`, else pro when the notes mark it. Partial: there's no separate cymbal input, so a cymbal and a tom on the same lane are played the same way |
| Five-lane kit | Supported by conversion to a pro kit: yellow cymbal, blue tom, orange to green cymbal, green to green tom (orange and green together: green cymbal and blue tom). song.ini's `five_lane_drums`, or the fifth pad / a sustain in the notes |
| 2x kick | Supported: the **Expert+** difficulty |
| Accents and ghosts | Supported in the chart and drawn (accents bigger and brighter, ghosts smaller and dimmer). `.mid` velocity 127 / 1 with `[ENABLE_CHART_DYNAMICS]`, `.chart` 34-38 / 40-44. Partial: they score as normal hits, since there's no velocity input |
| Flams | Read and kept (`.mid` 109). Partial: played as a single hit, not drawn differently |
| Fills | Supported as **Surge activation**: with Surge ready, hitting a fill's last note turns it on, and missing it costs nothing. The fill is drawn on the highway |
| Rolls and swells | Supported as lanes (`.mid` 126 / 127 on Expert, Hard at velocity 41-50; `.chart` S 65 / 66) |
| Disco flip | Supported: `[mix d drumsNd]` / `mix_d_drumsNd` swaps red and the yellow cymbal until the next mix event |
| Big rock ending | Supported: fills after a `[coda]` event (`.chart`: S 64 after `E "coda"`) |

### Song

| Feature | Status |
| --- | --- |
| Tempo map | Supported, from either format; ticks become seconds the same way for both |
| Time signatures | Supported: bar lines follow them (`.mid` FF 58, `.chart` TS) |
| Sections | Read (`[section …]`, `section_…`, `prc_…`). Used to place Surge where the chart has none; not shown on screen yet |
| Offset | Supported: song.ini's `delay`, else the `.chart`'s `Offset` |
| `name`, `artist`, `album`, `charter` (or `frets`), `song_length` | Supported: shown, and used to match your music app |
| `preview_start_time`, `diff_*`, `genre`, `year`, `icon`, `loading_phrase` and the rest | Kept in the file (never changed); not used yet |
| Audio stems | Supported: see [audio](#audio) |

## Audio

A song that comes with its own audio can play it: **Settings → Song audio** is **SONG'S OWN** by default, and then those songs play right in Riffover, with your part's stem dropping out when you miss. Set it to **MUSIC APP** to always play along with your music app instead. Songs without audio always follow the music app.

The stems are found by the format's reserved file names: `song`, `guitar`, `bass`, `rhythm`, `keys`, `drums` (or `drums_1` to `drums_4`), `vocals` (or `vocals_1`, `vocals_2`) and `crowd`, as `.ogg`, `.opus`, `.mp3` or `.wav`; `preview` is only what the setlist plays when you rest on the song (without one, it plays the stems from `preview_start_time` in `song.ini`, or a third of the way in). They're read where they are, in the folder or inside the `.sng`, held in memory only while the song or its preview plays, and never copied or uploaded.

## Matching the song in your music app

A song is keyed like any other (`TrackKeys`: normalized artist + title + length). Its length is `song_length` (else the `.chart`'s `Length`); the last note is never used as the length, because songs run on past it.

- With a length, it matches your app's song within the usual 2 seconds, and failing that, within 10 seconds (`SongLibrary.ImportedToleranceSec`). `song_length` is the length of the audio the charter used, which often has a little more or less silence than the version your app plays. Any chart within 2 seconds is preferred over a looser match.
- Without one, it matches on artist and title alone (the length shows as 0:00 on the setlist).

## Which chart plays when you have two

Songs from your songs folders are listed apart from the library (`%APPDATA%\Riffover\charts\`), so importing never overwrites a song you learned. When both have the same song (same artist and title, lengths within 10 seconds), the setlist shows one (`SongLibrary.Dedupe`):

- **A downloaded or hand-made chart in the library wins.**
- **Against a learned chart, the newer one wins.** Importing a song you learned before puts the hand-made chart in front. The setlist never offers to auto chart a hand-made song (F5 explains instead), but choosing AUTO CHART for it in STUDIO writes a new learned chart, which then wins. Nothing is deleted, so removing the songs folder brings the learned chart back.
- **Two imported copies of one song:** the one found more recently.

"Found" means when that version of the source was first read: an unchanged song keeps its date across rescans, and a changed one (the charter updated it) counts as new.

## Sync

Charts are timed to the audio the charter used. With the song's own audio they line up by definition. With your music app, notes line up when it plays the same recording: `delay` and `Offset` are applied, and your audio offset and start delay in Settings apply as usual. If your app's version differs (a remaster with a longer intro, a radio edit), the chart will be early or late by that difference, and Riffover can't tell.

## Exporting charts

**EXPORT CHART** (F6 on the setlist) copies a learned song's folder (`song.ini` + `notes.mid`) into a folder you pick, such as another game's songs folder, as `Artist - Title`. Only the chart is written, never audio. Songs from your songs folders and from EXPLORE aren't exported: the first are already community song folders, and the second come with their own.

To convert between the formats, `tools/chartexport` rewrites any song folder or `.sng`:

```sh
dotnet run --project tools/chartexport -c Release -- <song folder or .sng>... --out <folder> [--format chart|mid|sng]
```

It writes every part, difficulty and marker in the tables above (forced flags only where the target format's natural rule would read a note differently, Expert+ kicks, cymbals, dynamics, flams, fills, lanes, solos, disco flips, sections, time signatures) and keeps the song.ini keys that don't change how the notes read. The round trips are tested. Vocals and harmonies are written back to notes.mid whole; a notes.chart or .sng export carries the lead vocal's lyrics and phrases as `lyric` and `phrase_start` / `phrase_end` events (that format has no sung pitches). Tracks Riffover doesn't read (venue, 6-fret, pro guitar) aren't in the rewritten file; the original is untouched. See [tools/chartexport](../tools/chartexport/README.md).
