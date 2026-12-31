# Riffover usage counts

Counts how many copies of the game are opened and play a song, without knowing whose. The game sends this to `https://counts.riffover.com/`, at most twice a day (once when it's opened, once when a song is played to its end):

```json
{ "event": "played", "build": 46, "os": "windows", "first": ["day", "week"] }
```

`first` says what this is that PC's first such ping of: the day, the week (from Monday) or the month, in UTC. The game remembers that itself, so adding them up gives the number of copies per day, week and month with no ID for a player or a PC. The cost is that nothing can say whether the same copy came back.

The Worker refuses anything but exactly those four fields, then writes them to Cloudflare Analytics Engine, which keeps them for three months. It stores nothing about the request. Cloudflare sees the sender's address, as with any request, and uses it to allow 20 pings a minute; request logs are off. It never touches the website's database.

If this is down, or gone, the game doesn't notice: it tries once, says nothing, and tries again next launch. Offline play isn't counted. Anyone can send made-up pings, so read the counts as a good guess.

The game's side is `game/src/Platform/UsageCounts.cs` and `game/src/Main.Usage.cs`.

## Read the counts

Put a Cloudflare API token that has **Account Analytics: Read** in `.private/cloudflare.txt` at the top of the repository (git ignores that folder), then:

```sh
npm run counts
```

From the top of the repository, that's `npm --prefix services/usage run counts`. A token in `CLOUDFLARE_API_TOKEN` is used instead of the file's.

## Run it locally

```sh
npm ci
npm run dev        # http://localhost:8787; local pings aren't kept
npm run typecheck
npm test
```

Point a game built from source at it with `RIFFOVER_USAGE=http://localhost:8787/`. Without that, only published builds send; `RIFFOVER_USAGE=0` stops any build.

## Deploy

By hand; pushes don't deploy it. The first deploy creates `counts.riffover.com`.

```sh
npx wrangler login
npx wrangler deploy
```
