---
title: Works without our servers
description: "What Riffover needs from its servers (almost nothing), what happens if they're down or gone, and how your songs stay yours."
section: Guides
order: 4
---

# Riffover keeps working without us

We plan to run Riffover for a long time. Even so, your game should never depend on that. We agree with [Stop Killing Games](https://www.stopkillinggames.com/): a game you have should keep working after the people who made it stop supporting it, so Riffover is built that way from the start. If Riffover's servers are down for an afternoon, or gone for good, the game keeps working. Where it can't reach us, it says so plainly instead of breaking.

## What runs on your PC

Everything you need to play stays on your PC:

- **Playing** a song along with your music app.
- **LEARN:** the charter runs on your PC, from the audio your PC is playing.
- **Your setlist:** learned charts, songs you've downloaded, and charts imported from a songs folder.
- **Scores and settings.**

None of this needs an account, a login or a connection. Your files sit in the game's data folder:

| System | Folder |
|---|---|
| Windows | `%APPDATA%\Riffover\` |
| macOS (planned) | `~/Library/Application Support/Riffover/` |
| Linux (planned) | `~/.local/share/Riffover/` (or `$XDG_DATA_HOME/Riffover/`) |

What's inside:

| Folder or file | What's in it |
|---|---|
| `charts/` | Songs you learned, as community song folders: `song.ini` + `notes.mid` ([chart format](chart-format.md)) |
| `imported/` | `index.json`: a listing of the songs in your songs folders, which are read where they are and never copied |
| `songs/` | Songs you downloaded, each with its audio, chart, license and credits |
| `catalog/` | The last copy of Riffover's song list, so it shows even offline |
| `explore/` | What you got from other sources (songs, charts, unpacked packages), and the last copy of each source's rows |
| `scores.json`, `settings.json` | Your scores and settings |
| `replays/` | A replay of each run, waiting to upload (or uploaded) if you sign in |
| `account.bin` | Your sign-in, if you signed the game in, encrypted for your Windows user |

They're plain files: back them up, move them to another PC, or open them in a text editor.

## What uses the internet

Only these things, and all are optional:

- **Explore's sources.** Explore asks Riffover's listings (`api.riffover.com/explore`) and any other sources you've added, and downloads the free song list from `cdn.riffover.com`. If one can't be reached, Explore says so ("RIFFOVER'S LISTINGS UNREACHABLE"), shows its saved copy, and the other sources keep working. You can turn Riffover's own source off in Settings → EXPLORE SOURCES. Songs you've already downloaded keep playing.
- **Your account**, if you sign the game in. It uploads replays of your runs in the background so they show on your profile and the leaderboards ([accounts and scores](accounts-and-scores.md)). Your scores on this PC never depend on it: if the upload fails, Settings → ACCOUNT says so and the replays wait. If Riffover goes away, they just stay on your PC.
- **This week's song.** The game works out which song it is from its own copy of the song list. Only the week's leader comes from our servers, and without them that line isn't there.
- **Update checks** (dev builds). If the check fails, the game carries on with the version you have.
- **Crash reports and usage counts**, each with a switch in Settings → PRIVACY ([what they send](getting-started.md#crash-reports)). If they can't be sent, nothing happens.

## If Riffover goes away

- **The game keeps launching and playing.** There's no online check at startup and nothing to expire.
- **Explore isn't tied to us.** Explore browses sources, and Riffover's own listings are only one of them. Anyone can run a source using the open [source protocol](search-protocol.md), and you can add whichever sources you like. Community chart folders work too ([importing community charts](importing-charts.md)).
- **The code is yours too.** Riffover is open source under the MIT License at [github.com/flagon-io/riffover](https://github.com/flagon-io/riffover). Anyone can build it, fork it and keep it going, services included ([how to run your own](hosting.md)).

## What we still have to do

We're working toward this; it isn't all built yet:

- [x] **More sources in Explore.** Done: Explore reads any source that speaks the [source protocol](search-protocol.md), and Riffover's own is just the one it ships with.
- [ ] **Signed song lists and updates.** These would mean that if one of our domains ever lapsed, nobody else could use it to push files to your game. Until then, every download is checked against the size and checksum the song list declares. Downloads are only charts, audio, images and text; nothing from the song list is ever run.
