# Chart export

Converts songs between the community chart formats with the game's own readers and exporter (`game/src/Charts/Import` and `Export`, compiled in by link like [`tools/eval`](../eval/README.md)), so what it writes is exactly what the game would.

## Run

```sh
dotnet run --project tools/chartexport -c Release -- <song folder or .sng>... --out <folder> [--format chart|mid|sng]
```

Rewrites a song folder (the game keeps learned songs as song folders in `%APPDATA%\Riffover\charts\`) or a `.sng` as `<folder>/<Artist> - <Title>/` with `song.ini` and `notes.chart` (`--format mid`: `notes.mid`), or as `<folder>/<Artist> - <Title>.sng`: the way to turn a `notes.mid` into a `notes.chart` or pack a folder as a `.sng`. Every part, difficulty and marker Riffover reads is written back (see [importing community charts](../../docs/importing-charts.md#exporting-charts)); song.ini keys other than the ones that would change how the notes read are kept. Only charts are written, never audio. Tracks Riffover doesn't read (vocals, venue, 6-fret, pro guitar) are left out of the rewritten file; the original is untouched.
