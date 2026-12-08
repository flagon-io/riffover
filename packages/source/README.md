# @riffover/source

The [Riffover source protocol](../../docs/search-protocol.md), implemented once. Riffover's own Explore (the free CC catalog and community uploads at `api.riffover.com/explore`) and the song server players run to share their song folders both answer from this code: the same Song objects, the same search, the same endpoints. A fix here fixes both.

How to run the song server and let friends reach it is in [docs/song-server.md](../../docs/song-server.md).

## Layout

- `src/protocol.ts`: the protocol's Song, query parsing and cursors, and the search-index row (`SearchDoc`) built from a Song.
- `src/song-index.ts`: the search: free text (prefix words, then typos), filters, sorts, `/match`, `/suggest` and `/browse`, in memory. Typo tolerance is pg_trgm's (`src/trigram.ts`), with the thresholds Riffover's own source used when it searched in Postgres.
- `src/endpoints.ts`: each endpoint as a function of the query and an index (the website's routes call these), and `sourceHandler`, a fetch handler serving a whole source with the same JSON, errors and CORS as api.riffover.com.
- `src/folders.ts`: song folders on disk as a source. Each folder with a `notes.mid` or `notes.chart` is a song, and each `.sng` is a song sent whole. A folder with stems the protocol has no role for (`drums_1`…`drums_4`, `crowd`) is sent whole too, as a zip built the same way every time (`src/zip-writer.ts`), so its sha256 holds. sha256s are cached by path, size and modification time.
- `src/server.ts`, `src/main.ts`: the song server program.
- `src/formats/`, `src/chart-stats.ts`, `src/track-keys.ts`, `src/ratings.ts`, `src/licenses.ts`: the readers for charts, `song.ini`, `.sng` and zips, and the helpers the website and the server share. They match the game's own readers.
- `tests/`: the search contract, the song server end to end over HTTP, and the shared test fixtures (the website's tests use them too).

The website depends on this package as `@riffover/source` (`"file:../packages/source"`), and Next.js compiles it (`transpilePackages`). It has no runtime dependencies.

## Develop

Node 26 and [Bun](https://bun.sh):

```sh
npm ci
npm test
npm run typecheck
npm start -- ~/Music/Songs          # the song server, on http://localhost:8642
node scripts/build.mjs windows-x64  # one executable in dist/ (all five platforms with no argument)
```

The dev build workflow builds the executables for Windows (x64), Linux (x64, arm64) and macOS (x64, arm64), attaches them to the `dev` release, and lists each one's URL and sha256 under `songServer` in `latest.json`. The game downloads its own only when a player turns sharing on.
