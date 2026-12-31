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

## How ours is deployed

It has been live at `https://counts.riffover.com/` since 2026-12-31, on the Cloudflare account that holds riffover.com's DNS. Everything about it is in [`wrangler.toml`](wrangler.toml): the address, the dataset (`riffover_usage`), the limit of 20 pings a minute from one address, and request logs turned off. There are no secrets.

A push to `main` that changes this folder deploys it, once its tests pass: [Deploy usage counts](../../.github/workflows/deploy-usage.yml), which can also be started from the Actions tab. It uses the `CLOUDFLARE_API_TOKEN` secret, the same one the room relay deploys with, and checks afterwards that the counter answers.

The first deploy made the address and its certificate, and the first ping made the dataset, so there was nothing to set up in Cloudflare's dashboard. The address took a couple of minutes to answer everywhere.

The token that [reads the counts](#read-the-counts) is separate, and can't deploy or change anything: a Cloudflare API token with only **Account Analytics: Read**, on that one account.

## Run your own

Cloudflare's free plan is enough: it takes [100,000 pings a day](https://developers.cloudflare.com/analytics/analytics-engine/pricing/). In `wrangler.toml`:

1. Set `account_id` to your account's.
2. For an address on your own domain, put it in `routes`; the domain has to be on that same Cloudflare account. Without one, delete the `routes` line and set `workers_dev = true` for a free `workers.dev` address.
3. If your account already has a rate limit with `namespace_id` 4601, pick another number.

Then deploy it from this folder:

```sh
npm ci
npx wrangler login
npx wrangler deploy
```

Make yourself a token to [read the counts](#read-the-counts).

Try it with `RIFFOVER_USAGE=https://your-address/` set when you start the game. To have your own published builds use it, change `DefaultUrl` in `game/src/Platform/UsageCounts.cs`, or they'll send their counts to us ([what else to change](../../docs/hosting.md#publishing-your-own-version-of-the-game)).
