# Chart generation for catalog songs

Charts the free catalog songs that don't come with a hand-made chart. It runs the game's own charter (`game/src/Charts/Learn`, the same code the game ships, compiled in by link like [`tools/eval`](../eval/README.md)) on a song's audio and writes the four difficulties to `notes.mid`, the Frets on Fire layout the game reads for every catalog song.

## Run

```sh
dotnet run --project tools/chartgen -c Release -- <song folder>... [--force]
```

Each folder holds `song.ogg` and, when the song has one, `guitar.ogg` (a separated guitar stem). With a stem, the charter takes the tempo from the mix and the notes from the stem (the part-aware `ChartGenerator.Analyze` overload); without one, everything comes from `song.ogg`. An existing `notes.mid` is kept unless `--force` is given, so a hand-made chart is never overwritten by accident.

It writes, next to the audio:

| File | What it is |
| --- | --- |
| `notes.mid` | Notes 60-64 Easy, 72-76 Medium, 84-88 Hard, 96-100 Expert, green to orange. A chord is notes that start together, a hold is the note's length. The tempo map follows the charter's beat grid, one tempo change per beat, so bar lines and the count-in match the song |
| `chartgen.json` | The charter id and version, the tempo, and per difficulty: notes, notes per second, chords, holds, lane use, the longest gap |

After writing, the file is read back with `MidiChart`, exactly as the game reads it, and the tool fails if any note was lost. `MidiChartWriterTests` checks the same round trip (generate, write, read back, same notes).

## Export charts to the community format

```sh
dotnet run --project tools/chartgen -c Release -- export <song folder or .sng>... --out <folder> [--format chart|mid|sng]
```

Rewrites a song folder (the game keeps learned songs as song folders in `%APPDATA%\Riffover\charts\`) or a `.sng` as `<folder>/<Artist> - <Title>/` with `song.ini` and `notes.chart` (`--format mid`: `notes.mid`), or as `<folder>/<Artist> - <Title>.sng`: the way to turn a `notes.mid` into a `notes.chart` or pack a folder as a `.sng`. Every part, difficulty and marker Riffover reads is written back (see [importing community charts](../../docs/importing-charts.md#exporting-charts)); song.ini keys other than the ones that would change how the notes read are kept. Only charts are written, never audio.

## Before publishing

Skim the `chartgen.json` numbers. The batch in `docs/catalog-sources.md` dropped songs where:

- Easy had under about 0.8 notes per second, or a gap of over 20 s;
- Easy, Medium and Hard came out identical;
- over 70% of Expert notes sat on one lane (the charter's pitch read was flat).

Then record the chart in `tools/catalog/songs.json` as `"chart": { "origin": "generated", "generator": "riffover-learn-cs", "version": "<version>" }`, so the game and the catalog say who made it.

Audio for the catalog is Ogg Vorbis, 44.1 kHz stereo, quality 5, peaks under 0 dBFS after encoding (`ffmpeg -i in -ar 44100 -ac 2 -c:a libvorbis -q:a 5 song.ogg`, lowering the level first if the decoded file still clips).
