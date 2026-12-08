---
title: Share your songs with friends
description: "Share the songs in your song folders with friends: turn on SHARE MY SONGS in Riffover, give them your code, or run the song server yourself."
section: Guides
order: 5
---

# Share your songs with friends

Your song folders can be a source for your friends. Their EXPLORE then shows your songs next to everything else, under your share's name. They can search, browse and download them, the same as Riffover's own songs. It's the same code: Riffover's own EXPLORE runs on the Riffover song server too.

**Only share songs you have the rights to share.** Sharing covers everything in the folders you share, and anyone who has your code or address can download from it. You're responsible for what you share.

## Share from Riffover (easiest)

1. Sign in to your Riffover account (**Settings → ACCOUNT**).
2. Turn on **Settings → SONGS & MUSIC → SHARE MY SONGS**. The first time, Riffover asks before it downloads the song server, then checks the download before running it.
3. That's it. People who follow you on riffover.com see your songs in their EXPLORE automatically. To share with anyone else, give them **YOUR SHARE CODE** (like `3DCH-MPMW`). They don't need an account.

Your songs go through Riffover's relay, so nobody has to change their router or install anything. Sharing runs only while Riffover is open. To stop, turn SHARE MY SONGS off.

On [riffover.com/settings/sharing](https://riffover.com/settings/sharing) you can change the name friends see, choose whether people who follow you see your songs, or get a new code. A new code stops the old one working.

If you share from a second computer on the same account, it takes over and the first one stops.

## Add a friend's songs

- **People you follow:** when they share, they show in **Settings → EXPLORE SOURCES**, online with their song count or with when they were last on. Their songs show in EXPLORE while their computer is on. Press Enter on one to hide them.
- **Anyone with a code:** in **Settings → EXPLORE SOURCES → ADD A SOURCE**, type or paste the code. If their computer is off right now, you can still add it, and their songs show when they're back.

## What it shares

Point it at one or more song folders, the kind Riffover imports:

- Every folder with a `notes.mid` or `notes.chart` is a song. Its `song.ini`, audio and album art go with it.
- Every `.sng` file is a song.
- Hidden folders are skipped, and so is anything that isn't part of a song (programs especially). Songs Riffover can't read are skipped and listed in the server's log, with the reason.

It reads your songs and never changes them. When you add or change songs, it notices within five minutes (`--rescan` sets how often).

## Run it yourself

To share all the time, for example from a home server that stays on, run the song server on its own. Download it for your computer from the [latest dev build](https://github.com/flagon-io/riffover/releases/tag/dev) (`riffover-song-server-windows-x64.exe`, `-darwin-arm64` for Apple silicon Macs, `-darwin-x64` for Intel Macs, `-linux-x64` or `-linux-arm64`). It's one file with nothing to install. Run it with your songs folder:

```sh
riffover-song-server-windows-x64.exe --name "Sam's songs" "C:\Users\Sam\Music\Songs"
```

It listens on port 8642. The first start reads every song once, which takes a while for a big library; after that it starts in a second or two.

To share through Riffover's relay like the game does, with your share code and no network setup, add `--share`. The first time, it shows a code to approve at riffover.com/link, then remembers the sign-in. `--unlink` makes it forget the sign-in. Without `--share`, friends reach it at its own address (see below).

| Option | Default | What it does |
|---|---|---|
| `--name <text>` | `Songs` | What friends see your source as. |
| `--port <n>` | `8642` | The port to listen on. |
| `--host <address>` | `0.0.0.0` | The address to listen on. `127.0.0.1` keeps it to this computer (use that with a tunnel). |
| `--public-url <url>` | | The address friends use, when a tunnel or proxy sits in front. |
| `--rescan <seconds>` | `300` | How often to look for new or changed songs. `0` never does. |
| `--data <folder>` | `~/.riffover-source` | Where it keeps its cache and, with `--share`, its sign-in. |
| `--share` | | Share through Riffover's relay with your share code. |
| `--unlink` | | Forget the sign-in `--share` keeps. |

### In a container

For a home server or a NAS, the same server runs in a container. Mount your songs read-only:

```sh
docker build -t riffover-song-server packages/source
docker run -d --name riffover-songs --restart unless-stopped -p 8642:8642 \
  -v /path/to/songs:/songs:ro -v riffover-songs:/data riffover-song-server
```

The environment variables `RIFFOVER_SONGS`, `RIFFOVER_SOURCE_NAME`, `RIFFOVER_PUBLIC_URL`, `PORT` and `RIFFOVER_RESCAN_SEC` do the same as the options.

## Let friends reach it without the relay

With `--share`, skip this section: friends use your code. Without it, Riffover only fetches sources over HTTPS from the internet. Plain `http://` works only for addresses on your own network, added in Settings. Pick whichever of these fits; the first two need no router changes.

### Friends on your network

On the same Wi-Fi or LAN, a friend adds `http://<your computer's address>:8642` (for example `http://192.168.1.20:8642`) in **Settings → EXPLORE SOURCES**. Your computer's address is in its network settings.

### Tailscale: friends anywhere, nothing public (recommended)

[Tailscale](https://tailscale.com) puts your computer and your friends' on one private network. Nothing is opened to the internet, and only people you invite can reach it.

1. Install Tailscale on your computer and sign in. Invite your friends to your tailnet, or [share the machine](https://tailscale.com/kb/1084/sharing) with them; they install Tailscale too.
2. Run the song server with `--host 127.0.0.1`, then give it an HTTPS address on your tailnet:
   ```sh
   tailscale serve --bg 8642
   ```
   Tailscale prints the address, like `https://sams-pc.tail1234.ts.net`.
3. Start the song server with `--public-url https://sams-pc.tail1234.ts.net`, and send friends that address to add in **Settings → EXPLORE SOURCES**.

### Cloudflare Tunnel: a public HTTPS address

[Cloudflare Tunnel](https://developers.cloudflare.com/cloudflare-one/connections/connect-networks/) gives your server an HTTPS address on the internet without opening ports. Anyone with the address can browse your songs, so share it only with friends.

- **To try it:** run the song server with `--host 127.0.0.1`, then
  ```sh
  cloudflared tunnel --url http://localhost:8642
  ```
  It prints an address like `https://quiet-river-1234.trycloudflare.com`. Friends add that address. It changes every time you start the tunnel.
- **To keep one address:** with a domain on Cloudflare, [create a named tunnel](https://developers.cloudflare.com/cloudflare-one/connections/connect-networks/get-started/) that points a hostname such as `songs.example.com` at `http://localhost:8642`, and start the song server with `--public-url https://songs.example.com`.

Cloudflare WARP isn't for this: it's a VPN for your own traffic and doesn't make your computer reachable.

### Port forwarding (last resort)

Forwarding a port on your router makes the server reachable from the internet at your home address. But Riffover only fetches internet sources over HTTPS, so you also need a certificate, usually from a reverse proxy such as [Caddy](https://caddyserver.com) in front of the server, plus a domain name pointing at your home address. The two options above are easier and safer. If you do forward a port, forward the proxy's HTTPS port, never 8642 directly.

## When your computer is off

Your songs are only there while sharing is on. A share through Riffover shows as offline, with when it was last on ("SEEN 3 H AGO"). A source at its own address shows as unreachable, and EXPLORE keeps its last answer on screen, marked as saved. Either way, songs friends already downloaded are theirs and keep working. Nothing breaks, and your songs come back the next time you share.

## Run your own source from scratch

The song server is the easy way to run a source. To serve songs from somewhere else, such as your own website or an existing chart index, implement the [source protocol](search-protocol.md) yourself, or build on the server's code in [`packages/source`](https://github.com/flagon-io/riffover/tree/main/packages/source).
