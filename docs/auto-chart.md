# AUTO CHART: where it stands and what to do next

AUTO CHART is never finished: it gets better a little with every round. This page is where a round starts and ends. It has the current numbers, the open problems in order, what has been tried, and how to turn a tester's complaint into a change. The full measurements are in [`tools/eval`'s README](../tools/eval/README.md). This page stays in the repository and isn't published on the site.

Last updated 2026-12-26, charter 1.5.0 (dev build #31).

## Scoreboard

Measured against hand-made charts of 84 songs (a private set, not distributed), mean of the four difficulties. Bass counts the songs that have a hand-made bass part.

| Part | Right notes (F1) | Frets move the right way (chance is 0.50) | Returning riffs on the same frets, expert (hand-made) | Notes on expert, against hand-made |
| --- | --- | --- | --- | --- |
| Guitar | 0.625 | 0.556 | 0.64 (0.68) | 1.24× |
| Bass | 0.625 | 0.719 | 0.45 (0.79) | 1.31× |
| Drums | 0.672 (kick 0.317, snare 0.414) | | | 1.17× |

In plain words: the notes mostly land where the music has them. Bass goes up and down with the song. Guitar barely does, and that's the biggest thing wrong with it. Hand-made charts are one person's taste, so 1.0 isn't the target.

**What these numbers can't say:** whether a chart is fun. Nobody but us has played the bass parts yet. The bass settings were also chosen on the same songs they're scored on, so expect a little less on other music.

## Open problems, in order

Take the top one that a round can finish. Move or strike items as we learn.

1. **Hear from players.** Collect complaints about real songs from build #31 (see [From a complaint to a change](#from-a-complaint-to-a-change)). They may reorder everything below.
2. **Bass riffs change from one pass to the next** (0.45 against 0.79). Copying more bars raises it but costs fret direction: matching looser took moves from 0.742 to 0.709. Worth trying: average the pitch over every pass of a riff before placing frets, instead of copying the first pass.
3. **Too many notes on expert**, on bass and guitar alike. Raising the strength cut loses more right notes than wrong ones, so it needs a better sign of which onsets belong to the part.
4. **Extra bass notes under the kick.** When a bass note rings through a kick drum, the kick can start a second note. The drum charter already knows where the kicks are, and the bass charter doesn't ask it.
5. **Few chords on guitar.** Hard and expert have 0.23 and 0.22 against 0.36 and 0.38, and which notes get one is a guess from loudness.
6. **Snares.** Under half are found. About a fifth of the hand-made ones are never heard as a snare at all.
7. **Easy and medium guitar hold most of their notes** (0.75 and 0.50, against 0.25 and 0.21 on this set). The free songs hold far more, so this is a style choice: ask players.
8. **Guitar frets that follow the guitar.** The big one. On a clean guitar track the same code gets the direction right 0.650 of the time, so what's missing is hearing the guitar on its own. No separation model we may ship gets close, so it takes one of our own, trained on audio we have the rights to. That's a project, not a round.
9. **A second set to score on**, with bass and drum parts, that no setting was chosen on.

## Tried and dropped

Don't repeat these without a new idea. Details are in the eval README, under the heading named.

| Tried | Result | Where |
| --- | --- | --- |
| Learned odds for how frets move; ignoring big pitch jumps | No better than the planner | Lanes: the signal is the limit |
| Spleeter and Demucs stems for guitar | Small gain in direction, worse notes; Demucs' weights can't be shipped | Separation models on the larger set |
| Clean drum stems | Only 0.672 → 0.711, not worth shipping a model | Drums: separation isn't worth it either |
| Fewer kicks on easy and medium | Loses more than it gains | Drums: separation isn't worth it either |
| A small learned model choosing guitar notes (19 cues) | 0.632 against 0.625 | Generator 1.5.0 |
| The bass's pitch steering guitar frets | No change | Generator 1.5.0 |

## A round of work

1. Write down the numbers now: run the eval with nothing, with `--bass`, and with `--drums`.
2. Change one thing. Rules (`ChartRules`) re-score in seconds from the cache. Changes to listening (`ChartGenerator.Analyze`, `BassCharter`, `DrumCharter`) need `--fresh`: run it in shards (`--shard=1/12` and so on) and the larger set takes about 80 seconds.
3. Keep it only if the number it was meant to move goes up and the others don't fall. Check the free songs too: they're a different style.
4. Play a chart it made, on Medium and on Expert.
5. If the notes changed, bump `GeneratorVersion`. Older charts then offer AUTO CHART again.
6. Add what was tried, kept or not, to the eval README. Update the scoreboard, the open problems and the log here, and the patch notes if a player would notice.

**Rights.** The hand-made charts and songs we don't own are for measuring and for choosing settings. Never ship weights trained on them, and never commit them.

## From a complaint to a change

Ask a tester for:

- the song and artist, and the instrument and difficulty;
- roughly where in the song (minutes and seconds);
- which of these it was: notes that aren't in the music, missing notes, late or early, frets that go the wrong way, the same riff charted differently, too hard or too easy, holds or chords that feel wrong;
- what the chart was made from: AUTO CHART listening to a music app, or a song with its own audio.

**REPORT A PROBLEM** in the game (F1 on the main menu) reaches us with what they typed. Never ask for the audio: get the song ourselves, or use one that has the same problem. Then find the number that shows it, or add one to the eval, before changing anything.

## Log

| Charter | What changed | Guitar F1 | Bass F1 | Drums F1 |
| --- | --- | --- | --- | --- |
| 1.4.0 | Beats lined up with the hits, frets planned by phrase, better kicks and snares | 0.625 (reported as 0.544: a bug in the eval) | none | 0.672 |
| 1.5.0, 2026-12-26 | Bass parts | 0.625 | 0.625 | 0.672 |
