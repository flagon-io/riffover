# Chart evaluation

Scores the game's charter against songs that come with **hand-made charts**, so changes to how notes are placed can be measured instead of eyeballed.

It compiles in the charter sources from `game/src/Charts/Learn` (the same code the game ships), so it measures exactly what players get.

## What it does

For each song folder it:

1. Mixes every `.ogg` stem (song, guitar, rhythm and so on) to mono, the way a player hears the song.
2. Runs `ChartGenerator.Analyze` and `BuildChart`.
3. Reads the hand-made `notes.mid`.
4. Compares the two, per difficulty.

The analysis (the slow, listening half) is cached per song in `bin/.../analysis-cache`. Changing the charting rules and running again takes a few seconds; `--fresh` re-analyzes.

## Songs

Any folder of songs in the Frets on Fire / Guitar Hero layout works: one folder per song, with `notes.mid` and `.ogg` audio. `notes.mid` notes 60–64 are Easy, 72–76 Medium, 84–88 Hard and 96–100 Expert, green to orange.

We use the two freely licensed Frets on Fire song packs from Debian:

| Pack | Songs | License |
| --- | --- | --- |
| `fretsonfire-songs-muldjord` | Armygeddon, Chaos God, Internal Degeneration, Mutilated Mime | CC BY-SA 3.0, by Muldjord |
| `fretsonfire-songs-sectoid` | Escape from Chaosland, Feelings, Metal Madness, War of Freedom | MIT (Expat), © 2007 Sectoid |

Download the `.orig.tar.gz` sources from [packages.debian.org](https://packages.debian.org/source/sid/fretsonfire-songs-muldjord) (and the `-sectoid` equivalent), and unpack them anywhere outside the repository. The songs aren't committed here.

## Run

```sh
dotnet run --project tools/eval -c Release -- <songs folder>
```

| Option | What it does |
| --- | --- |
| `--song=name` | Only songs whose folder name contains this |
| `--diff=expert` | Only one difficulty |
| `--stats` | Note spacing in beats, notes per second, sustain share and lane spread: hand-made vs ours |
| `--detail` | Timeline of the first 40 s, hand-made vs ours, lanes as GRYBO |
| `--pitch` | Whether the analysis' pitch moves with the hand-made lanes |
| `--stem=guitar` | Analyze one stem alone |
| `--part=guitar` | Analyze the full mix with that stem as the separated charted part: tempo from the mix, notes and pitch from the part. What a perfect source-separation model would give |
| `--fresh` | Ignore the analysis cache |
| `--pct=0.98`, `--delta=0.07` | Onset peak-picking knobs (implies `--fresh`) |
| `--set=SameRiff=0.8` | Set a numeric `ChartRules` or `ChartGenerator` setting (`SameRiff`, `RiffRhythm`, `SameSound`, `SustainMinSec`, `SustainMinBeats`, `SustainDropDb`, `PitchMethod`, `PartWeight`, `MixOnlyMinPart`); analysis settings re-analyze |
| `--spec=easy:0:0:0.9:0.26:3` | Override one difficulty: `name:maxLevel:minStrengthPct:minGapBeats:minGapSec:lanes` |

## The numbers

| Column | Meaning |
| --- | --- |
| `ref`, `ours` | Note events (a chord counts once) |
| `dens` | ours ÷ hand-made count |
| `P`, `R`, `F1` | Precision, recall and F1 of our notes within ±60 ms of a hand-made note |
| `F1*` | The same within ±120 ms |
| `off ms` | Median timing of matched notes, ours minus hand-made |
| `lane` | Matched notes on the same lane (0.2 is chance) |
| `contour` | Consecutive matched notes moving the same way, up, down or same (about 0.33 is chance) |
| `chord r/o`, `sus r/o` | Share of chords and sustains, hand-made / ours |
| `same r/o` | Consecutive notes on the same lane, hand-made / ours |
| `riff r/o` | When an 8-note rhythm repeats one heard earlier, the share whose frets repeat too. Hand-made charts play a returning riff the same way |

Hand-made charts are one charter's taste, not ground truth. Use the numbers to catch regressions and find what's systematically off, not to chase a perfect score.

## Where it stands (generator 1.2.0)

Mean over the 8 songs:

| | Before (1.1.0) | 1.2.0 |
| --- | --- | --- |
| Overall F1 (±60 ms) | 0.37 | 0.50 |
| Overall F1* (±120 ms) | 0.45 | 0.60 |
| Tempo right (not half) | 6 of 8 | 8 of 8 |
| Easy density | 0.28× | 0.57× |
| Expert density | 0.64× | 1.23× |

What changed, found with this harness:

- **Tempo octave.** Fast songs were heard at half tempo. When the off-beats are as busy and loud as the beats, or there are more than about 3 onsets per slow beat, the beat grid is doubled.
- **Missed notes.** Onset peaks were scaled by the single loudest frame, so in a dense mix most notes fell under the threshold. They're now scaled by the 98th percentile.
- **Late notes.** Notes landed 20–45 ms late. The onset envelope peaks after the attack, so 30 ms is now subtracted before snapping to the grid.
- **Spacing in beats.** Minimum gaps were in seconds, which banned quarter notes on easy in any song over 133 BPM. They're now in beats, with a floor in seconds.
- **Layered difficulties.** Each difficulty keeps the easier one's notes and adds to them.

## Generator 1.3.0: repeated riffs, holds, chords

Mean over the 8 songs, hand-made / 1.2.0 / 1.3.0:

| | Hand-made | 1.2.0 | 1.3.0 |
| --- | --- | --- | --- |
| Riff repeats (hard / expert) | 0.70 / 0.69 | 0.00 / 0.00 | 0.61 / 0.65 |
| Same-lane repeats (expert) | 0.49 | 0.23 | 0.44 |
| Held notes (easy / medium / hard) | 0.67 / 0.59 / 0.41 | 0.30 / 0.15 / 0.03 | 0.46 / 0.36 / 0.19 |
| Chords (expert) | 0.14 | 0.00 | 0.10 |
| Overall F1 | | 0.501 | 0.495 |

- **Repeated riffs.** The analysis now keeps a pitch-class profile for each onset. Bars (four beats) whose rhythm and harmony match an earlier bar are repeats of it, and copy that bar's notes outright: timing, frets, chords and holds. The detected notes vary from one pass of a riff to the next, so copying only the frets wasn't enough.
- **Same sound, same fret.** Two notes in a row with the same pitch-class profile stay on one lane, like a repeated chug.
- **Holds.** The analysis keeps the loudness of the sustained (harmonic) sound; a note is held while it rings, up to a short release before the next note.
- **Chords.** The strongest on-beat hits become two-note chords: about 4% of notes on easy up to 15% on expert.

## 1.3.1: root-note pitch, and what separation would buy

Pitch used to be the magnitude-weighted average of the three loudest CQT bins after each onset. With distorted power chords that lands on overtones, so it moved with the hand-made lanes only about as often as a coin flip. It's now a harmonic sum: the bin whose harmonics (octave, 12th, two octaves and so on) are loudest together, which is the chord's root.

How often the pitch moves the same way as the hand-made lanes (`--pitch`, expert), and the resulting lane contour:

| | Full mix | Separated guitar (`--part=guitar`) |
| --- | --- | --- |
| Pitch direction, top bins (1.3.0) | 0.54 | 0.56 |
| Pitch direction, harmonic sum (1.3.1) | 0.60 | 0.68 |
| Contour, overall, 1.3.0 → 1.3.1 | 0.39 → 0.42 | 0.38 → 0.44 |

Charting from a perfectly separated guitar part (the songs' own stems), with tempo still from the mix, lifts overall F1 from 0.495 to 0.538, most of it on easy (0.46 → 0.56). A source-separation model would get part of that, depending on how clean its guitar is.

## 1.4.0: beat grid aligned to the hits

The beat tracker's beats sat 25-45 ms off the actual hits (its frames are coarse and it smooths the tempo), so notes snapped to the grid on easy and medium landed late, often outside the 60 ms match window. The grid is now shifted by the median offset of the strong onsets from the nearest 8th note. On the synthetic test songs, beats moved from about 30 ms to about 12 ms from the true beats.

| | 1.3.1 | 1.4.0 |
| --- | --- | --- |
| Easy F1 | 0.46 | 0.77 |
| Medium F1 | 0.38 | 0.61 |
| Hard F1 | 0.53 | 0.64 |
| Expert F1 | 0.58 | 0.61 |
| Overall F1 | 0.495 | 0.641 |

More notes now land on the grid, so medium needs a higher strength cut (65th percentile) to stay near the hand-made density. One song (War of Freedom) still reads 35-40 ms late; its hand-made chart seems to be offset itself.

Still weak, and the next things to work on:

- **Lanes are close to chance.** The pitch we read at each onset barely follows the guitar. It's mostly the bass or a held chord. Even the isolated guitar stem agrees with the hand-made lanes only about 60% of the time. Better pitch (source separation, or tracking the lead line) is the big open problem. Repeats now make the patterns consistent, but which frets a riff gets is still mostly arbitrary.
- **Few holds on expert.** Notes are close together, so few can ring long enough.
- **Precision on easy and medium.** We pick the strongest onsets, but those are often drums, not the guitar part.
