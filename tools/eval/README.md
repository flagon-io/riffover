# Chart evaluation

Where AUTO CHART stands and what to work on next is in [docs/auto-chart.md](../../docs/auto-chart.md). This page is the tool and every measurement.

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
| `--drums` | Also score the drum part against the hand-made one (`PART DRUMS`): hit F1, kick and snare F1 (snare precision, recall and share), kick share |
| `--bass` | Score the bass part (`PART BASS`) instead of the guitar's |
| `--snarediag` | With `--drums`: what we did with each hand-made expert snare, summed over the songs (charted red, heard as a snare but charted on another lane or dropped, or never heard as a snare) |
| `--stats` | Note spacing in beats, notes per second, sustain share and lane spread: hand-made vs ours |
| `--detail` | Timeline of the first 40 s, hand-made vs ours, lanes as GRYBO |
| `--pitch` | Whether the analysis' pitch moves with the hand-made lanes: up/same/down agreement and the full confusion |
| `--pitchlab` | Scores several ways of reading pitch (root, top line, centroids, what's newly struck) against the hand-made expert lanes, without charting. Add `--stem=guitar` for the clean guitar |
| `--stem=guitar` | Analyze one stem alone |
| `--part=guitar` | Analyze the full mix with that stem as the separated charted part: tempo from the mix, notes and pitch from the part. What a perfect source-separation model would give |
| `--partdir=DIR` | With `--part=NAME`, read the part from `DIR/<song>/NAME.wav` (a separation model's output) instead of the song's stem |
| `--drumsfrom=stems` | Hear the drums from the song's own drum stems (`drums*.ogg`, summed) instead of the mix: what a perfectly separated drum track would give. `--drumsfrom=DIR` reads `DIR/<song>/drums.wav` (a separation model's output) |
| `--writemix=DIR` | Write each song's mix, as the charter hears it, to `DIR/<song>/mix.wav` for a separation model, and stop |
| `--shard=1/8` | Only every eighth song, starting from the first. Run the eight at once with `--fresh` to fill the cache, then once without either for the numbers |
| `--fresh` | Ignore the analysis cache. The cache knows the audio, not the code: use it after changing the analysis |
| `--pct=0.98`, `--delta=0.07` | Onset peak-picking knobs (implies `--fresh`) |
| `--set=SameRiff=0.8` | Set a numeric `ChartRules`, `ChartGenerator` or `DrumCharter` setting (`KickPeakRatio`, `DecayingKickRatio`, `KickDecayDb`, `PeakWindowSec`, `OffBackbeatSnarePct`, `MinFlatness`, `SnareDelta`, `SameRiff`, `RiffRhythm`, `RiffNoteMatch`, `SameSound`, `LaneWrongWay`, `LaneMissedMove`, `LaneSameMove`, `LaneStepError`, `LaneRangePull`, `SustainMinSec`, `SustainMinBeats`, `SustainDropDb`, `PitchMethod`, `PartWeight`, `MixOnlyMinPart`); analysis settings (`ChartGenerator`'s, `MinFlatness`, `SnareDelta`) re-analyze and aren't cached |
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
| `moves` | (Means only.) Of consecutive matched notes where both charts move, the share moving the same way (0.5 is chance). Unlike `contour`, staying put can't raise it |
| `chord r/o`, `sus r/o` | Share of chords and sustains, hand-made / ours |
| `same r/o` | Consecutive notes on the same lane, hand-made / ours |
| `riff r/o` | When an 8-note rhythm repeats one heard earlier, the share whose frets repeat too. Hand-made charts play a returning riff the same way |
| `holdF1` | (Mean only.) On matched notes, F1 of holding (over 0.2 s) the notes the hand-made chart holds |
| `against` | (Mean only.) Of our consecutive notes where both the fret and the pitch we heard move, the share moving opposite ways: notes going down the neck while the riff goes up |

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
- **Snares.** We put a snare on 60-70% of hits, hand-made charts on 35-46%, and only a quarter of ours matched one. Guitar and cymbal noise rise in the snare band too, and the strongest rises were no surer than the rest (keeping only snares near the strongest nearby left precision under 0.4). Where they fall is what tells them apart: the snare lives on the backbeat. The beats that carry more snare, odd or even, are the backbeat, and a snare anywhere else must be stronger than 80% of the song's snares (`OffBackbeatSnarePct`). Snare F1 0.335 → 0.393 (precision 0.23 → 0.42 on expert), drum F1 0.652 → 0.661, and expert's note count falls from 1.53 to 1.17 times the hand-made one. On the synthetic songs snare precision goes from 73% to 100%.

Fewer kicks on easy and medium, to match the hand-made share, lowered drum F1 (0.652 → 0.636 when matched): our easy kicks land on real hits, which hand-made easy parts play on a pad instead. They stay.

**Chords.** The strongest on-beat hits become two-note chords: about 4% of notes on easy up to 15% on expert.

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

## Lanes follow the music

Mean over the 8 songs, before / after (`riff` hand-made in brackets). The charter version stays 1.4.0 while nothing has shipped:

| | Easy | Medium | Hard | Expert | Overall |
| --- | --- | --- | --- | --- | --- |
| F1 | 0.77 / 0.77 | 0.61 / 0.61 | 0.64 / 0.63 | 0.61 / 0.63 | 0.641 / 0.645 |
| Contour | 0.40 / 0.50 | 0.39 / 0.47 | 0.42 / 0.46 | 0.44 / 0.46 | 0.415 / 0.469 |
| Against the pitch | 0.38 / 0.23 | 0.35 / 0.20 | 0.32 / 0.16 | 0.30 / 0.12 | |
| Riff repeats (0.80 / 0.73 / 0.70 / 0.69) | 0.66 / 0.61 | 0.70 / 0.53 | 0.71 / 0.56 | 0.80 / 0.56 | |

Contour rose on 7 of the 8 songs (Mutilated Mime 0.47 → 0.60, Metal Madness 0.49 → 0.56; War of Freedom 0.45 → 0.44).

- **Pitch was not the bottleneck.** `--pitchlab` tried the top line (the lead), the spectrum's centroid, a salience centroid, the root above the bass octave, the root without HPSS, and the root of only what's newly struck (the spectrum after the onset minus the one before). The shipped root was best on the mix: up/same/down agreement 0.50, and when both move, the right direction 0.62. On the clean guitar stem the root reaches 0.67, so a separation model would add little to lanes. These hand-made lanes follow pitch only loosely, so much of a chart's fret choice is the charter's taste.
- **Repeats were.** Every bar that sounded like an earlier one was replaced by a copy of it, timing and frets. With copying off, contour went from 0.42 to 0.50 and F1 from 0.641 to 0.657: copying spread one take's mistakes to every repeat, and the bar matcher was loose. Now the harmony must match more closely (`SameRiff` 0.8 → 0.9), and a repeat is copied only when its notes already fall on at least half the same 16ths (`RiffNoteMatch`). Riff repeats drop from 0.70-0.80 to 0.53-0.61, against the hand-made 0.69-0.80. That's the trade: fewer, surer repeats.
- **Lanes are planned, not walked.** `AssignLanes` was greedy: at the top or bottom fret it bounced the opposite way to the music, and easy and medium were planned on five frets and then rounded down to three or four, which merged moves away. The planner now looks at the whole phrase (Viterbi over the frets) on each difficulty's own frets, with costs for moving against the pitch, standing still while it moves, moving on the same sound struck again, a jump the wrong size, and straying from the note's place in its local range. On its own it changed contour little (0.415 → 0.417); its weights barely matter. With repeats fixed, it's what keeps notes moving with the music.

Still weak:

- **Lanes still agree with the hand-made ones under half the time.** Contour 0.47, with 0.33 for chance. Better pitch won't close that; matching a charter's taste (patterns, how often to move) might, but that's overfitting one person's charts.
- **Too many same-fret repeats on hard and expert** (0.62-0.69, hand-made 0.47-0.49). The root really doesn't move under a chugging riff; hand-made charts move anyway.
- **Holds.** 1.4.0's beat alignment cut easy holds from 0.46 to 0.20 (hand-made 0.67); see the next section.
- **Drums aren't scored.** The eval reads guitar notes only, and these packs have no drum charts. (Now scored with `--drums`; see [Drums and chords on a bigger set](#drums-and-chords-on-a-bigger-set).)

## Holds back

The beat alignment that lifted F1 also cut easy holds from 0.46 to 0.20: with the grid on the hits, easy got about twice the notes, and at one note a beat most gaps were shorter than a hold's 0.25 s minimum plus its release. The loudness test, meanwhile, barely tells which notes ring. Holding every note that has room scores better than it on easy (the hand-made easy charts hold two-thirds of their notes), so a hold is mainly about room, with loudness keeping fading notes (palm mutes) short.

Mean over the 8 songs, held share hand-made / before / after, and `holdF1` before / after:

| | Easy | Medium | Hard | Expert |
| --- | --- | --- | --- | --- |
| Held | 0.67 / 0.20 / 0.73 | 0.59 / 0.32 / 0.55 | 0.41 / 0.09 / 0.18 | 0.27 / 0.05 / 0.11 |
| Hold F1 | 0.28 / 0.67 | 0.40 / 0.60 | 0.21 / 0.34 | 0.14 / 0.23 |

`SustainMinSec` 0.25 → 0.2, `SustainMinBeats` 0.5 → 0.35, `SustainDropDb` 12 → 8. Note F1 and lanes are unchanged.

Still weak:

- **Hard and expert hold half as often as hand-made.** Our hard has 1.25× the hand-made note count, so gaps are short. That's note selection, not the hold rule.
- **Which notes ring is mostly guessed.** The loudness of the harmonic part doesn't separate held notes from short ones well; on easy, holding everything with room would match the hand-made holds better (hold F1 0.81), but every note becoming a sustain plays badly.

## Drums and chords on a bigger set

The two free packs have eight songs and no drum charts. A larger private set (84 songs in the Guitar Hero layout, hand-charted with separate guitar, bass, drums and vocals parts; not distributed) scores the guitar part from its own MIDI track and, with `--drums`, the drum part. Its baseline: guitar F1 0.544, drum F1 0.629, kick F1 0.210, snare F1 0.335.

**Kicks.** We found a kick on 11% of expert hits; the hand-made charts have one on 47%. Bass notes rise in the kick band too, so a kick had to reach 85% of the strongest kick within 1.5 s, and most real kicks didn't. Lowering that bar alone let the synthetic songs' bass notes through as kicks (twice the kicks, precision 50%). A kick dies away and a bass note rings, so each kick now records how far its band falls in the 0.15 s after it: one that falls 6 dB or more needs only 40% of the strongest (`DecayingKickRatio`, `KickDecayDb`), the rest still 85%. Detection now keeps every rise and the charting step filters, so these settings tune from the cache.

**Expert hats and spacing.** Expert dropped hats off the 8th-note grid (`HatMaxLevel` 2 → 1) and both hard and expert space notes on a lane further apart (`MinGap` 0.11 → 0.15 and 0.07 → 0.1): our hard and expert parts had many more hits than the hand-made ones, mostly fast hats. Expert still has about 1.5 times the hand-made hits.

| | Before | After |
| --- | --- | --- |
| Drum F1 (mean of difficulties) | 0.629 | 0.661 |
| Kick F1 | 0.210 | 0.317 |
| Expert kick share, hand-made 0.47 | 0.11 | 0.35 |
| Snare F1 | 0.335 | 0.393 |

**Chords.** Ours had chords on 0.05 / 0.08 / 0.15 of medium / hard / expert notes, against the hand-made 0.25 / 0.36 / 0.38. `ChordShare` goes to 0.15 / 0.22 / 0.25, giving 0.19 / 0.23 / 0.22; note F1 and lanes are unchanged. Easy stays at 0.04.

**Guitar settings checked on the bigger set.** Tuned on the eight free songs, they hold up on the 84: the lane planner's weights move contour by under 0.005 either way, and denser or sparser difficulties (each difficulty's strength percentile and minimum gap, up and down) score 0.520-0.547 against 0.544 now. Our charts have 1.24-1.42 times the hand-made notes, but cutting them loses more right notes than wrong ones: guitar F1 is limited by what the analysis hears, not by these settings.

**Backbeat snares on every difficulty.** Each difficulty drops its weakest hits per drum (easy keeps the top 60%), and that cut real backbeat snares on easy and medium along with the noise. A snare on the backbeat now skips it: easy snare F1 0.38 → 0.43, medium 0.37 → 0.39, drum F1 0.661 → 0.672, snare F1 0.393 → 0.414. Expert, which keeps everything, is unchanged.

Still weak:

- **Snare recall is under half.** `--snarediag` breaks down the 30,385 hand-made expert snares: 42% charted red, 13% heard as a snare and dropped (off the backbeat and not loud enough), 21% heard as a snare but charted on another lane (mostly yellow), and about 21% never heard as a snare at all, only as kick, hat or tom. Loosening detection trades evenly: `MinFlatness` 0.2 → 0.1 takes expert snare recall 0.44 → 0.49 and precision 0.42 → 0.39, F1 unchanged; `SnareDelta` 0.14 → 0.08 is worse (0.40). Letting off-backbeat snares through when the low mids rise with them (the drum's body) was no better. What's left needs a better signal than band energy, such as a separated drum stem.
- **Easy and medium have more kicks than hand-made** (0.38 / 0.35 of hits, hand-made 0.07 / 0.18). See above: they're right hits on another drum.
- **Easy and medium hold more than hand-made** (0.75 / 0.50 of notes, hand-made 0.25 / 0.21 here; the eight free songs hold far more, 0.67 / 0.59). The two sets disagree, so this is a style choice and stays as it is.

## Lanes: the signal is the limit

Lanes on the larger set were the next charter work (`contour` 0.445). `contour` counts staying on a fret as agreeing when the hand-made chart stays too, and hand-made charts stay about half the time, so a planner that moves less scores higher without following the music better. `moves` asks only about the pairs where both charts move: does ours go the same way?

**What hand-made charts do after what we heard.** Over the 84 songs on five frets, moving down / staying / moving up:

| What we heard | Down | Same | Up |
| --- | --- | --- | --- |
| Pitch falls 8+ semitones | 0.31 | 0.45 | 0.24 |
| Pitch falls under 3.5 | 0.37 | 0.36 | 0.27 |
| Pitch rises under 3.5 | 0.26 | 0.36 | 0.38 |
| Pitch rises 8+ semitones | 0.25 | 0.44 | 0.31 |
| The same sound struck again | 0.21 | 0.57 | 0.22 |

Small moves carry a little direction; big jumps carry almost none (they're mostly the pitch read jumping between bass, chords and octaves).

**Tried, none kept** (`moves`, with the share of repeated frets; hand-made repeat 0.46):

| | moves | same |
| --- | --- | --- |
| Shipped planner | 0.548 | 0.56 |
| Big jumps (4+ or 8+ semitones) treated as noise | 0.553-0.561 | 0.63-0.71 |
| Move odds learned from half the songs (by pitch change, same sound and gap), scored on the other half, with a cost on staying so repeats stay near the hand-made share | 0.529-0.538 | 0.48-0.60 |

Distrusting big jumps buys a point of `moves` with far more repeated frets: a stiller chart, not a better one. The learned odds are worse: the most likely move is nearly always to stay, and what's left of the direction signal is too weak to plan on.

**With a clean guitar** (`--part=guitar`: the songs' own guitar stem as the charted part):

| | Full mix | Separated guitar |
| --- | --- | --- |
| moves | 0.548 | 0.650 |
| contour | 0.445 | 0.494 |
| same (hand-made 0.46) | 0.56 | 0.49 |
| Guitar F1 | 0.544 | 0.571 |

On the clean guitar the shipped planner moves the right way two times in three and repeats frets about as often as the hand-made charts, and learned odds still don't beat it (0.641-0.642). So the planner is fine; what it's missing is the guitar heard on its own. This revises the eight-song finding above that separation would add little to lanes: on the larger set, and measured by `moves`, it's the one thing that helps. The next lane work is source separation, which would also help snares (see above).

## Separation models on the larger set

Which models we could ship was checked first (2026-12-09, from each project's license, model card and paper). Only **Spleeter 4-stem** has weights its authors call MIT, trained on their own catalogue rather than MUSDB18 (whose terms are research-only); it has no guitar stem, only drums, bass, vocals and "other". Demucs v4's weights are "not clear" in its author's words (htdemucs_6s, the one with a guitar stem, "likely CC-NC-BY"); Open-Unmix's large model is CC BY-NC-SA; the community RoFormer guitar models state no license. The Demucs models were measured below as a ceiling only.

Each song's mix (`--writemix`) was separated outside the game: Spleeter through a community ONNX export on 8 CPU threads (365 minutes of audio in 30 minutes, 12× real time; its stems add back up to the mix at −154 dB), Demucs on a GPU. Then charted with `--partdir`:

| Charted from | moves | same (hand-made 0.46) | Guitar F1 |
| --- | --- | --- | --- |
| The mix (shipped) | 0.548 | 0.56 | 0.544 |
| Spleeter "other" | 0.561 | 0.46 | 0.482 |
| Demucs htdemucs "other" | 0.575 | 0.47 | 0.515 |
| Demucs htdemucs_6s guitar | 0.586 | 0.47 | 0.501 |
| The songs' own guitar stems | 0.650 | 0.49 | 0.571 |
| Spleeter "other", pitch only (notes from the mix) | 0.540 | 0.45 | 0.543 |
| htdemucs_6s guitar, pitch only | 0.563 | 0.47 | 0.543 |

A separated part as the charted part lifts `moves` a little and costs note timing: separation artifacts become notes, and expert riff repeats fall from 0.63 to 0.35-0.37. Taking only pitch from the part keeps the timing but loses most of the gain (Spleeter's `moves` drops below the mix's): the gain came from which notes were picked, not from better pitch. No model we may ship comes near the clean stems, so separation isn't worth its download (about 80 MB of models plus ONNX Runtime) for lanes today. A model of our own, trained on audio we have the rights to, is the only route to a shippable guitar stem.

## Drums: separation isn't worth it either

Measured 2026-12-10 on the 84 songs, with the drum charter unchanged (`--drums --drumsfrom=stems`):

| Drums from | Drum F1 | Kick F1 | Snare F1 |
|---|---|---|---|
| The mix (shipped) | 0.672 | 0.317 | 0.414 |
| The songs' own drum stems | 0.711 | 0.369 | 0.501 |

A perfectly clean drum track lifts drum F1 by 0.04, most of it on snares, and Spleeter's drum stem (the only one we may ship) would get only part of that, for about 80 MB of models and ONNX Runtime. Not worth it.

Easy and medium chart far more kicks than hand-made charts (kick share 0.38 against 0.07 on easy, 0.42 against 0.18 on medium), but every rule tried for that loses more than it gains: kicks only where no pad plays (drum F1 0.671), lone kicks moved to the hi-hat and the rest dropped (0.670, kick F1 0.23), or kicks only on a bar's first beat (0.658). The kicks we chart on easy do land on real kicks often enough that dropping them costs hits. The drum charter stays as it is.

## Generator 1.5.0: bass parts, and a fix to this tool

**The numbers were too low.** The MIDI reader misread the length of a SysEx event, which threw off the time of every note after one (tap markers in the larger set). With that fixed, the shipped guitar scores F1 **0.625** on the 84 songs, not 0.544, and moves 0.556. Drums are unchanged (0.672). Figures for the larger set in the sections above are from before the fix: the comparisons between methods hold, the absolute guitar numbers don't.

**Bass.** The bass is nearly alone below 260 Hz, so its pitch can be followed in the full mix, which the guitar's can't. `BassCharter` runs an autocorrelation pitch follower on that band and takes a note where the band gets louder, where a steady pitch moves, or at an onset of the mix with a pitch under it. A low sound with no pitch, or whose pitch keeps falling, is the kick drum and is dropped. Against the hand-made bass parts (`--bass`):

| | F1 | Moves |
| --- | --- | --- |
| Notes heard in the low band alone (29 songs) | 0.599 | 0.789 |
| With the mix's onsets (29 songs) | 0.616 | 0.779 |
| Our guitar chart, used as the bass part (29 songs) | 0.638 | 0.587 |
| **Shipped** (all songs with a hand-made bass part) | **0.625** | **0.719** |

The shipped version gives up a little of the lanes' accuracy to play a returning riff on the same frets: that happens 0.45 of the time on expert instead of 0.08 (hand-made 0.79). It writes no chords, as hand-made bass has next to none, and holds a note only when it rings for three quarters of a beat. With the guitar's shorter limit 78% of easy's notes were holds, against 19% by hand.

**Tried and dropped.** Choosing guitar notes with a small model (logistic, 19 cues, fitted on the free songs) reaches 0.632 against 0.625, and 0.637 even when fitted on the songs it's scored on. Steering the guitar's lanes with the bass's pitch doesn't help either (moves 0.551 and 0.541 against 0.541).
