---
title: Development
description: "Build and run Riffover from source: what you need, the repository's layout, the game and the website, tests, CI and dev builds."
section: Developers
order: 1
---

# Development

Riffover is a Godot 4 game written in C#, plus a Next.js website, in one repository. This page gets both running and explains how builds are made. How the game works inside is in [Architecture](architecture.md).

## What you need

| Tool | Version | Notes |
| --- | --- | --- |
| Windows, macOS or Linux | Windows 10 (2004+) or 11; macOS 11+; Linux x86_64 | Following the music app (the media bridge and audio capture) is Windows-only for now (`game/src/Platform/Capabilities.cs`); the game builds and runs everywhere |
| [Godot .NET](https://godotengine.org/download) | **4.7.x** | Must be the **.NET** build. See [Godot version](#godot-version) |
| [.NET SDK](https://dotnet.microsoft.com/download/dotnet/11.0) | 11.0 | `winget install Microsoft.DotNet.SDK.11` on Windows |
| [Node.js](https://nodejs.org/) | 22+ | Only for the website |
| [Python](https://www.python.org/downloads/) | 3.x | Optional: only to publish the song catalog (`tools/catalog`) |
| [VS Code](https://code.visualstudio.com/) | | Optional, but the repo is set up for it |

## Repository layout

```
game/              Godot 4 (.NET / C#) game
  src/Bridge/      Media bridge: picks a media session, reads it, sends play/pause/skip (Windows SMTC); the in-game player for songs with their own audio
  src/Catalog/     The free song catalog: fetch, download (SHA-256 checked), install, decode for charting
  src/Audio/       Learn-pass audio capture (per-app WASAPI loopback), crowd audio, synthesized sounds
  src/Charts/      Chart model, track keys, song library, the charter (Charts/Learn: audio -> chart), community chart import (Charts/Import)
  src/Explore/     Explore's sources: browse, search, saved copies
  src/Game/        Song clock, input (keyboard, guitars, drum kits), judging and scoring, seats and the lobby, settings, scores
  src/Online/      Accounts: sign-in with a code, replays and their background upload
  src/Platform/    Per-OS capabilities, riffover:// links, single instance, token storage
  src/Stage/       The 3D stage (highways, gems, crowd, band, lights, Surge)
  src/UI/          HUD and menus
  src/Update/      Build info and the dev-build updater
  src/Main*.cs     The show runner (state machine), split by area
  tests/           xUnit tests for the engine-free code
tools/installer/   Inno Setup script for RiffoverSetup.exe
tools/eval/        Scores the charter against hand-made charts (see tools/eval/README.md)
tools/catalog/     The free song catalog on cdn.riffover.com and its publish script
tools/chartexport/ Converts songs between notes.chart, notes.mid and .sng with the game's own readers and exporter
web/               The website and API (Next.js App Router), deployed on Vercel
services/rooms/    The online room relay (Cloudflare)
services/usage/    The usage counter (Cloudflare), and the script that reads the counts
docs/              These docs (also published at riffover.com/docs)
```

## The game

### Build and test

```sh
git clone https://github.com/flagon-io/riffover
cd riffover
dotnet build game/Riffover.csproj
dotnet test game/tests/Riffover.Tests
```

Warnings fail the build in CI (`-warnaserror`), and nullable warnings fail it everywhere, so keep it at zero.

The first build also downloads Sentry's native libraries for crash reports (about 40 MB, checked against a pinned SHA-256, into the git-ignored `game/addons/sentry/bin`). Open the Godot editor once afterwards, or run `godot --headless --path game --import`, so Godot registers the extension. Builds you make yourself don't send crash reports; set `RIFFOVER_SENTRY=1` to try them (see [Crash reports](architecture.md#crash-reports-gamesrcplatformcrashreportscs-crashscrubcs)).

The game charts songs itself, in C# (`game/src/Charts/Learn/`). That code is the one and only charter: improve it there, and measure it against hand-made charts with [`tools/eval`](https://github.com/flagon-io/riffover/blob/main/tools/eval/README.md). [AUTO CHART: where it stands](auto-chart.md) says what to work on next.

### Run it from VS Code

Open the repository with `code .` and install the recommended extensions when prompted (C#, C# Dev Kit, godot-tools). Point the `GODOT4` environment variable at your Godot .NET executable, then restart VS Code so it picks it up:

```powershell
setx GODOT4 "C:\Tools\Godot\Godot_v4.7.2-stable_mono_win64.exe"
```

- **F5 → "Play (Godot .NET)"** builds the C# project and runs the game with the debugger attached. Breakpoints work.
- **"Open Godot editor"** opens the project in the editor.
- **Ctrl+Shift+B** runs `dotnet build` only.

### Or from the Godot editor

Run Godot (.NET), click **Import**, select `game/project.godot`, then press **Build** (the hammer, top right) and **Run** (F5).

### Godot version

`game/Riffover.csproj` pins `Godot.NET.Sdk/4.7.2`, which has to match your editor's version exactly. On a different 4.x .NET build, edit that line to match. The game targets .NET 11 (`net11.0`), which Godot 4.7+ loads fine: the engine uses whatever runtime the project's build asks for.

### First run against real hardware

What's most likely to need a look the first time the game meets a new PC or music app:

1. **The bridge sees your app.** Press `F3`: the debug line should say `Windows media controls` with no error and show the app id. If nothing shows up, play something once so the app registers a media session.
2. **Pause, skip and play work.** The app must honor pause and play from Windows' media controls. Seeking is optional: if it's unsupported or ignored, restarting falls back to Previous (and Next, if Previous went back a track).
3. **The WinRT projection loads inside Godot.** On Windows the project targets `net11.0-windows10.0.19041.0`. If the editor complains about `Microsoft.Windows.SDK.NET` or `WinRT.Runtime`, check that both DLLs end up in `game/.godot/mono/temp/bin/Debug/`.
4. **Timing.** Run CALIBRATE once, and set the app's start delay in Settings if the song comes in late. The debug line shows the media position, the clock position and the last drift correction.
5. **Charts look right.** If charting fails, Godot's output panel shows why. To debug the charter on a real song, set `"keepRecordings": true` in `settings.json` (it isn't in the settings menu): each pass's audio is also saved to `%TEMP%\Riffover\recordings\`.

### Online rooms

PLAY ONLINE uses `wss://rooms.riffover.com/rooms` unless the game is given another relay. To try a room on one PC, run the relay locally and start two copies of the game, each with its own data folder so they don't share settings:

```sh
cd services/rooms && npm install && npm start   # ws://localhost:8787/rooms, no account needed to open a room
```

```powershell
$env:APPDATA = "$env:TEMP\riffover-a"; & $env:GODOT4 --path game -- --room=open --relay=ws://localhost:8787/rooms
# its output says "[room] in K7Q2MX"; then, in another terminal:
$env:APPDATA = "$env:TEMP\riffover-b"; & $env:GODOT4 --path game -- --room=K7Q2MX --relay=ws://localhost:8787/rooms
```

For a room on this network instead of the relay, start the first copy with `--room=lan` and the second with `--room=lan-join` (it joins the first room it finds); no relay needs to run.

To try a full room with nobody at the controllers, add these to each copy (source builds only): `--bot` hits every note for this PC's players, `--guests=N` seats N more players on this PC, `--watch` makes this PC watch, `--start-when=N` has the host pick its first song and start it once N PCs are in (add `--list=N` to play its N shortest songs as a room songlist instead, or `--tour` to take the room on tour), and `--sing` makes this PC's player 1 sing with the virtual singer on a line nobody else has (`--sing=N` for line N: 0 the lead, 1-3 a harmony), and `--snap-dir=<folder>` (with `--snap-every=<seconds>`, default 10) saves screenshots as it goes. `--smoke-play=<seconds>` works in exported builds too: the game writes a song of its own (a generated chart over silence), seats two players, plays that long with the bot and quits with `[smoke] PASS` (exit 0) or `[smoke] FAIL …` (exit 1). The dev-build workflow plays every build this way before publishing it, headless, with a throwaway user folder and `RIFFOVER_SENTRY=0` (which turns crash reports off in any build). To try harmonies across PCs, run the host with `--sing=0 --start-when=3`, a second copy with `--sing` and a third with `--bot`, on a song that has harmonies. For example, four copies on one PC: the host with `--room=lan --bot --guests=1 --start-when=4`, two with `--room=lan-join --bot`, and one with `--room=lan-join --watch`. Give each copy its own `APPDATA` folder so their settings and saves don't collide.

Put a song with its own audio in each folder's `Riffover/songs` (or download the same free song in both). Add `--net-delay=120,30` to either copy to play as if far apart: 120 ms more on every round trip to the relay, plus up to 30 ms of jitter. `--room=` and `--net-delay=` only work in builds you run from source; players join with the code or a `riffover://room/CODE` link. `RIFFOVER_TEST_RELAY=ws://localhost:8787/rooms` also runs the game's `RoomRelayTests` against it.

`--setup` opens the first-time setup, which doesn't open by itself when the game is started with flags. `--tutorial` opens LEARN TO PLAY (`--tutorial=drums` for the drum lessons); add `--bot` and it plays itself through. `RIFFOVER_SENTRY=0` keeps test runs from sending crash or problem reports.

A relay with `RIFFOVER_API` set (as on Cloudflare) only lets signed-in players open rooms. To test that, and friends, against the website on `localhost:3100`:

- Start the relay with `PORT=8789 RIFFOVER_API=http://localhost:3100/api node src/node/main.ts`, and each game with `RIFFOVER_API=http://localhost:3100/api`.
- `--sign-in` starts signing in at launch and writes the code to the log (`[account] sign-in code …`) instead of opening a browser; approve it at `localhost:3100/link` as that game's test account.
- `--friends-shot=<png>` opens FRIENDS and saves a screenshot once the lists are in; `--join-friend=<username>` joins that friend's room as JOIN THEIR ROOM would. Like `--room=`, these only work in builds you run from source.
- `RIFFOVER_TEST_RELAY_TOKEN` (an access token) lets `RoomRelayTests` open rooms on such a relay. `FriendsLiveTests` runs with `RIFFOVER_TEST_API`, `RIFFOVER_TEST_TOKEN_A`/`_B` and `RIFFOVER_TEST_USER_A`/`_B` (two accounts' tokens and usernames) and follows, reports presence and unfollows between them.

## The website

The site, its accounts and the API are a Next.js App Router app in `web/`. Locally it needs no configuration: it uses a PGlite database in `.data/pglite`, files in `.data/storage`, and prints emails to the console.

```sh
cd web
npm install
npm run dev     # http://localhost:3000
npm run lint
npm test
npm run build
```

- Copy (features, steps, FAQ, requirements) is in `web/lib/content.ts`, the changelog's overview of everything so far in `web/lib/changelog.ts` (what changed per build is in `game/patch_notes.json`, see [Patch notes](#patch-notes)), and the shop's gear list in `web/lib/shop.ts`.
- The download page reads the newest dev build's `latest.json` from GitHub (`web/lib/builds.ts`, cached for a minute), so new builds show up without a deploy.
- The hero and gameplay scenes are a real-time three.js stage in `web/components/stage/`. It mirrors the game's look, loads after the page is interactive (until then a still of it shows, from `web/assets/stage`; when the stage's look changes, run `npm run dev` and then `npm run posters` to capture new ones), pauses offscreen, and shows one still frame to visitors who prefer reduced motion. Phones keep one live stage at a time (one scrolled well away is dropped and rebuilt on the way back), and a stage whose WebGL context the browser takes back stays on its poster and reports it to Sentry. `?phone=1` runs the stages as on a phone in development.
- Errors go to Sentry (`flagon-io/riffover-web`, `web/lib/sentry.ts`) from Vercel deploys only; set `NEXT_PUBLIC_SENTRY_DSN` to send from `npm run dev`. "Report a bug" in the footer opens Sentry's feedback form. Builds upload source maps when `SENTRY_AUTH_TOKEN` is set.
- Production configuration is listed in `web/.env.example`; accounts and uploads are in [Accounts and Explore uploads](https://github.com/flagon-io/riffover/blob/main/docs/explore-uploads.md), support payments in [Supporting Riffover](https://github.com/flagon-io/riffover/blob/main/docs/payments.md), and what's left to switch on in production in the [Go-live checklist](go-live.md).

**Deploys:** the Vercel project builds `web/` on every push. Pushes to `main` go to production at [www.riffover.com](https://www.riffover.com), and the bare domain redirects there; other branches get preview URLs behind Vercel Authentication. DNS is on Cloudflare, with the records pointing at Vercel kept DNS-only so Vercel can issue and renew the certificate.

## CI

`.github/workflows/ci.yml` runs on pushes to `main` and on pull requests:

- **Game:** `dotnet build` and the xUnit tests on Windows, and again on Linux (no `WINDOWS` symbol, a case-sensitive file system), both with `-warnaserror`. Godot's SDK restores from NuGet, so the C# compiles without the editor. The tests chart synthesized songs and check the charter against golden results in `game/tests/Riffover.Tests/Learn/Golden/`. CI also builds `tools/eval`.
- **Website:** `npm ci`, ESLint, the tests and `next build`, then an accessibility pass (axe, WCAG 2.2 AA) over the public pages.

GitHub sometimes has no macOS runner free and cancels the Mac job after 15 minutes, before it starts. When that's all that went wrong with a CI or dev-build run on `main`, `.github/workflows/retry-mac.yml` runs the cancelled jobs again, up to three times. A job that ran and failed is never retried.

## Dev builds

`.github/workflows/deploy-rooms.yml` deploys the room relay to Cloudflare (`rooms.riffover.com`) whenever a push to `main` changes `services/rooms`, after running its tests; it needs the `CLOUDFLARE_API_TOKEN` secret. See [its README](../services/rooms/README.md).

`.github/workflows/deploy-usage.yml` does the same for the usage counter (`counts.riffover.com`) when `services/usage` changes, with the same secret. See [its README](../services/usage/README.md).

`.github/workflows/dev-build.yml` cuts a dev build, only when started by hand (Actions → Dev build → Run workflow, or `gh workflow run dev-build.yml`):

1. Stamps one version, build number (the run number), commit and time for every platform.
2. On Windows, macOS and Linux runners: downloads Godot .NET and that OS's export templates (cached), writes `game/build_info.json` so the game knows which build it is, and exports with the `Windows Desktop`, `macOS` or `Linux` preset in `game/export_presets.cfg`. Windows first builds with `-warnaserror` and runs the tests, then packages a portable zip and an Inno Setup installer (`tools/installer/riffover.iss`); macOS signs the universal app ad hoc (not notarized) and zips it; Linux tars the x86_64 build with its executable bit.
3. A publish job writes `latest.json`: the build number, the last ten builds' patch notes (`whatsNew`), Windows' `installer` and `portable` (where the game's updater reads them), and `downloads`, one entry per file with its `platform`, `kind`, name, URL, size and SHA-256.
4. Updates the `dev` pre-release in place: new title and notes, then every file, then `latest.json` last, so it never points at a file still uploading. The links stay the same from build to build. With `-f publish=false` it skips this step: a dry run that keeps the files as workflow artifacts.

### Windows signing

The Dev build workflow signs `Riffover.exe`, its crash handler and `RiffoverSetup.exe` with Azure Artifact Signing. It signs in with GitHub OIDC, so no certificate or password is stored. Signing is off until the `SIGNING_PROFILE` variable exists, and only runs on `main`.

In Azure, once Flagon's identity validation is complete:

1. Create a **Public Trust** certificate profile. Leave **Include street address** and **Include postal code** off: the certificate is public, inside every signed file.
2. Register an app in Microsoft Entra ID, with no client secret. Add a federated credential:
   - Issuer: `https://token.actions.githubusercontent.com`
   - Subject: `repo:flagon-io@298083117/riffover@1484411589:ref:refs/heads/main` (with the IDs: GitHub's format for repositories made after July 15, 2026)
   - Audience: `api://AzureADTokenExchange`
3. Give that app the **Artifact Signing Certificate Profile Signer** role on the signing account.

In the repository's Settings → Secrets and variables → Actions, with `SIGNING_PROFILE` last, as it switches signing on:

| Kind | Name | Value |
| --- | --- | --- |
| Secret | `AZURE_CLIENT_ID` | The app's application (client) ID |
| Secret | `AZURE_TENANT_ID` | The directory (tenant) ID |
| Secret | `AZURE_SUBSCRIPTION_ID` | The subscription the signing account is in |
| Variable | `SIGNING_ENDPOINT` | The account's region, such as `https://wus2.codesigning.azure.net/` |
| Variable | `SIGNING_ACCOUNT` | The signing account's name |
| Variable | `SIGNING_PROFILE` | The certificate profile's name |

Then try it without publishing: `gh workflow run dev-build.yml --ref main -f publish=false`. The workflow checks each signature, its timestamp, its signer and its root before anything ships.

Publishing a signed build is one-way: a signed copy only takes signed updates. Don't remove `SIGNING_PROFILE` after that.

### How many people play

```sh
npm --prefix services/usage run counts
```

Prints how many copies of the game were opened, and played a song, by day, week and month. It needs Riffover's own Cloudflare token in `.private/cloudflare.txt`; see [Read the counts](../services/usage/README.md#read-the-counts).

### Patch notes

`game/patch_notes.json` is the one place they're written, newest build first. The game carries the file (WHAT'S NEW once after an update, F2 on the main menu, Settings → HELP → PATCH NOTES), the workflow puts it into `latest.json` and the release's text, and the site renders it on `/changelog`.

- The top entry has no `build` or `date` while it's being worked on. Add to it in the same commit as the change, in a player's words: what they can do now, not how it's built.
- The build that's published takes that entry. Afterwards write its number and date into the file, and start a new entry on top with the next change.
- An area has at most six changes and 620 characters, so it stays quick to read; a test checks that.

The game checks `latest.json` at launch and every four hours; the installed build shows **UPDATE** on the main menu when a newer one is out. See [Updates](architecture.md#updates-gamesrcupdate).
