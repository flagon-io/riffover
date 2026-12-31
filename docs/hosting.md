---
title: "Hosting: ours and yours"
description: "Where Riffover's own services run and how we deploy each one, and what to change to run your own."
section: Developers
order: 5
---

# Hosting: ours and yours

You don't need any of this to play, or to build the game: Riffover [works without our servers](works-without-riffover.md). This page is for anyone curious about what we run, or who wants to run their own copy.

## What we run

| Service | Address | Where | How it's deployed |
|---|---|---|---|
| Website and API ([`web/`](../web/)) | `www.riffover.com`, `api.riffover.com` | Vercel, with a Postgres database | By itself, on every push to `main` |
| Online rooms and song sharing ([`services/rooms`](../services/rooms/README.md)) | `rooms.riffover.com` | Cloudflare Worker and Durable Objects | By a [GitHub workflow](../.github/workflows/deploy-rooms.yml), when a push to `main` changes it and its tests pass |
| Usage counts ([`services/usage`](../services/usage/README.md)) | `counts.riffover.com` | Cloudflare Worker and Analytics Engine | By a [GitHub workflow](../.github/workflows/deploy-usage.yml), when a push to `main` changes it and its tests pass |
| Free songs ([`tools/catalog`](../tools/catalog/README.md)) | `cdn.riffover.com` | Cloudflare R2 | By hand, with its publish script |
| Game builds | [The `dev` release](https://github.com/flagon-io/riffover/releases/tag/dev) | GitHub Releases | By a [GitHub workflow](../.github/workflows/dev-build.yml) that we start by hand |
| Crash reports | | Sentry | Nothing to deploy |

Each service's settings are in the repository, in its own folder. Passwords and tokens never are: they're in Vercel's settings, GitHub's secrets or a folder git ignores.

## Running your own

Each service stands alone, so you can run one and leave the rest. Its README has the steps:

- **Rooms:** [the relay's README](../services/rooms/README.md#hosts), on Cloudflare or any computer that runs Node.
- **Usage counts:** [the counter's README](../services/usage/README.md#run-your-own).
- **Website and API:** [Development](development.md#the-website) to run it on your PC, and [`web/.env.example`](../web/.env.example) for everything a public one can be given.
- **Songs:** the [song server](song-server.md), which needs none of the above.

To try a service with the game, you don't have to change any code. Set the address before starting it:

| Variable | Points the game at |
|---|---|
| `RIFFOVER_API` | Your API |
| `RIFFOVER_RELAY` | Your rooms, such as `ws://localhost:8787/rooms` |
| `RIFFOVER_SHARES_URL` | Your rooms' song sharing, such as `http://localhost:8787/shares` |
| `RIFFOVER_USAGE` | Your counter, or `0` for none |
| `SENTRY_DSN` | Your Sentry project (`RIFFOVER_SENTRY=0` for none) |

## Publishing your own version of the game

Builds you make on your own PC never send us counts or crash reports, and never offer updates. **Builds made by the dev build workflow do, even in a fork,** because the game treats them as published. Before you give those to anyone, change these to yours, or your players' counts and crashes come to us, and the game offers them our builds as updates:

| What | Where |
|---|---|
| Usage counts | `DefaultUrl` in [`UsageCounts.cs`](../game/src/Platform/UsageCounts.cs) |
| Crash reports | `Dsn` in [`CrashReports.cs`](../game/src/Platform/CrashReports.cs) |
| Updates and the download page | `ManifestUrl` and `DownloadPage` in [`Updater.cs`](../game/src/Update/Updater.cs) |
| The song server download | `ManifestUrl`, and the address check below it, in [`SongServerHost.cs`](../game/src/Online/SongServerHost.cs) |

These can stay as they are if you're happy for your version to use our services:

| What | Where |
|---|---|
| Accounts and scores | `DefaultApiBase` in [`AccountClient.cs`](../game/src/Online/AccountClient.cs) |
| Rooms | `DefaultRelay` in [`Main.Room.cs`](../game/src/Main.Room.cs) |
| Song sharing | `DefaultRelay` in [`SongShare.cs`](../game/src/Explore/SongShare.cs) |
| Explore's listings | `OfficialUrl` in [`SourceList.cs`](../game/src/Explore/SourceList.cs) |
| Free songs | `CatalogUrl` in [`SongCatalog.cs`](../game/src/Catalog/SongCatalog.cs) |
| Links to the website | `DefaultSite` in [`SourceSong.cs`](../game/src/Catalog/SourceSong.cs) |
