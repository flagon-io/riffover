# Riffover rooms

The relay for online rooms: every PC in a room connects to it over a WebSocket at `/rooms`, and it forwards each message to the other PCs. It checks room codes, membership and limits, and holds no game logic and stores nothing once a room closes. The design and the wire format are in [docs/online-multiplayer.md](../../docs/online-multiplayer.md).

A PC whose socket closes without `bye` stays in its room as away for three minutes (`AWAY_MS`), so a game that crashed can rejoin as the same PC, host included, with the `rejoin` secret from its last `room` message. Away PCs whose time is up are removed the next time the relay handles anything for their room (on Cloudflare, the room's object also sets an alarm for it). The room outlives its host: when the host leaves, runs out of time or has been away 30 seconds (`HOST_AWAY_MS`), it passes to the first PC that joined among the signed-in ones, and the host can pass it on with `host` ([design](../../docs/online-multiplayer.md#wire-format)).

## Layout

- `src/core/`: the relay itself (codes, `hello`, membership, forwarding, limits, token checks), with no Node or Cloudflare APIs. A host turns its sockets into `Connection`s (`send`, `close`) and calls `open`, `message` and `close` on a `Relay`.
- `src/node/`: the Node host, a `ws` server holding every room in memory.
- `src/worker/`: the Cloudflare host, a Worker plus one Durable Object per room (named by its code, with WebSocket hibernation). The Worker reads the PC's `hello` to find the room, then passes frames between the PC and the room's object. Each socket keeps its PC and rejoin secret as its attachment, and the object stores the room's code, host, next id and away PCs, so a room that hibernated is rebuilt as it was.
- `tests/`: unit tests for the core with fake connections, and the same integration tests run against both hosts with real WebSocket clients (the Cloudflare one runs locally in workerd through wrangler, so no account is needed).

## Run it locally

Node 26:

```sh
npm ci
npm run dev          # Node host on ws://localhost:8787/rooms, restarts on changes
npm run dev:worker   # or the Cloudflare host, locally (wrangler dev)
npm run typecheck
npm test
```

Point the game at it with the relay URL `ws://localhost:8787/rooms`.

## Environment

| Variable | Default | Meaning |
|---|---|---|
| `PORT` | `8787` | The Node host's port. |
| `RIFFOVER_API` | none | The Riffover API (`https://api.riffover.com`, or `http://localhost:3102/api` for a local website). With it set, a `hello` token is checked with `GET $RIFFOVER_API/me` and signed-in PCs show their display names, and opening a room needs a signed-in account. Without it every PC is a guest and anyone may open a room. |
| `RIFFOVER_TRUST_PROXY` | off | `1` when the Node host is behind a proxy that says who the client is (Fly.io): room-code limits then count per `Fly-Client-IP` (else the last `X-Forwarded-For` entry). Off, they count per socket address and those headers are ignored. `fly.toml` sets it. |

`fly.toml` and `wrangler.toml` set `RIFFOVER_API` to the production API. Neither host needs any secret.

Trying room codes is limited per client address (`src/core/limit.ts`): 10 failed joins and 20 room opens in ten minutes, then `slow-down`. An IPv6 address counts by its /64, and its /48 also counts with four times the budget (40 and 80), so a connection with many /64s can't multiply its guesses. On Cloudflare the counts live in a `LimitObject` Durable Object per address group (an IPv4 address, or an IPv6 /48 holding its /64s' counts too), added by migration `v3` in `wrangler.toml`. When a `LimitObject` can't be reached, the Worker counts in the isolate instead (`takeSlot`, tested in `tests/limit.test.ts`).

## Hosts

Both hosts run the same core and pass the same tests. Ours, `rooms.riffover.com`, is the Cloudflare one. To run your own, use either: neither needs a secret, and with `RIFFOVER_API` left out the relay lets anyone open a room. Try it with `RIFFOVER_RELAY=wss://your-address/rooms` set when you start the game ([more on running your own](../../docs/hosting.md)).

**Fly.io (Node):** one always-on machine holds every room, built from the `Dockerfile`.

```sh
fly launch --no-deploy --copy-config   # once, to create the riffover-rooms app
fly deploy
```

**Cloudflare (Worker + Durable Objects):** works on Cloudflare's free plan, within its [daily limits](https://developers.cloudflare.com/durable-objects/platform/pricing/), because the objects use SQLite storage. For your own, set `account_id` and `routes` in `wrangler.toml` to yours. `rooms.riffover.com` deploys by itself: the [Deploy room relay](../../.github/workflows/deploy-rooms.yml) workflow tests and deploys whenever a push to `main` changes `services/rooms` (it needs the `CLOUDFLARE_API_TOKEN` secret, a token from the "Edit Cloudflare Workers" template), and it can be run by hand from the Actions tab. Pushes that don't touch the relay don't deploy it, since a deploy restarts every room's Durable Object and drops its sockets (games rejoin by themselves). By hand:

```sh
npx wrangler login
npx wrangler deploy
```
