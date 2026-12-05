# Ranked chart fingerprints

Writes [`web/lib/scores/ranked-charts.json`](../../web/lib/scores/ranked-charts.json): the chart parts that get leaderboards, by fingerprint. It reads Riffover's catalog, loads each song's chart with the game's own readers (exactly as the game loads a downloaded song), takes each part's canonical judge chart (`game/src/Online/JudgeChart.cs`) and records its SHA-256.

```sh
dotnet run --project tools/fingerprints                      # the published catalog
dotnet run --project tools/fingerprints -- path/to/catalog.json --out ranked.json
```

Re-run it and commit the result whenever the catalog changes, or when the game's chart readers or the judge chart change (fingerprints change with them). Approved Discover uploads can be ranked by an admin from the scores review page. How fingerprints and verification work: [docs/accounts-and-scores.md](../../docs/accounts-and-scores.md).
