# Riffover

Play any song. Bring the band.

Riffover is an open-source rhythm game for the music you already love, and the people you play it with. If your music app plays a song, Riffover can chart it in one listen. Play it on a guitar controller, a drum kit or your keyboard, with up to four players on one PC or online with friends, and make charts of your own.

- **Your music.** AUTO CHART any song your music app plays: guitar and drums at four difficulties, made on your computer, and the audio is thrown away once the chart is built. PLAY IT plays along with your music app. Or play free, openly licensed songs from EXPLORE and the song folders and `.sng` files you already have.
- **Your band, on one PC.** Up to four players, each on their own highway with their own part, difficulty, score, Surge and crowd meter. Guitar, bass, drums and vocals (a microphone or the virtual singer), any mix.
- **Your band, online.** PLAY ONLINE opens a room for up to four PCs: friends join with its code or invite link, as guests if they like, or from FRIENDS in one press. The host picks the song, and a friend who doesn't have it gets it while the room waits. Play as one BAND or HEAD TO HEAD. Each PC judges its own players, so the network never touches timing. Rooms are for friends and never public.
- **Your charts.** RECORD a chart by playing along, fix any note in the chart editor, keep every chart as a version, and PUBLISH to Explore.
- **Friends.** See who's online, playing or in a room, invite them to yours, and share your songs folders with them through Riffover's relay (SHARE MY SONGS).
- **Yours to keep.** No account needed to play and no online check to launch. A free account adds verified scores from re-judged replays, leaderboards, profiles, friends and opening online rooms. The game keeps working if our servers go away, and your files stay plain files on your PC.

> **Pre-alpha.** Unstable dev builds for Windows, macOS and Linux, earlier than early access. Following your music app is Windows-only for now and coming to macOS and Linux. [Report what breaks.](https://github.com/flagon-io/riffover/issues)

No music-service APIs or logins: on Windows, Riffover reads the "now playing" state apps publish to the system media controls and listens to that app's audio locally. Riffover is an independent game by Flagon, Inc., not affiliated with or endorsed by any music service or app.

## Download

Free, and the whole game: [riffover.com/download](https://www.riffover.com/download), or straight from the [dev release](https://github.com/flagon-io/riffover/releases/tag/dev). The download page suggests $10 to support development, with Download free right beside it; support unlocks nothing in the game. The Windows installer updates itself from the main menu.

## Docs

The docs are in [`docs/`](docs/README.md) and at [riffover.com/docs](https://www.riffover.com/docs).

- [Getting started](docs/getting-started.md): install, your first song, controls, local and online multiplayer, timing.
- [Make songs and charts](docs/creating-content.md) and [importing community charts](docs/importing-charts.md).
- [Development](docs/development.md): build from source, the repository's layout, the website, CI and dev builds.
- [Architecture](docs/architecture.md), the [chart format](docs/chart-format.md) and the [REST API](docs/api.md).

## Build from source

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) and [Godot 4.7 .NET](https://godotengine.org/download).

```sh
git clone https://github.com/flagon-io/riffover
cd riffover
dotnet build game/Riffover.csproj
dotnet test game/tests/Riffover.Tests
```

Then open `game/project.godot` in Godot and run it, or press F5 in VS Code. The website is in `web/` (`npm install`, then `npm run dev`). Everything else is in [Development](docs/development.md).

## Roadmap

- [x] Vocals: microphone, scored on pitch
- [x] Crash reports, with a switch to turn them off
- [x] Results with per-section accuracy
- [x] Practice: slow a song down, loop a section, start from any section
- [x] Online multiplayer: rooms for up to four PCs, with friends and online status
- [x] Harmony vocals: sing the lead or any harmony line
- [ ] Harmonies with more than one singer (online, since a PC has one microphone input)
- [ ] Better notes from the charter, and tighter sync from the song's own audio
- [ ] Tested microphones and drum kits, and Xbox One/Series guitars off Windows
- [ ] Signed builds and a stable release channel
- [ ] Follow your music app on macOS and Linux (`game/src/Platform/Capabilities.cs`), and `riffover://` links on macOS

## License

The code is [MIT](LICENSE). The Riffover name, logo and brand art are not covered by the license: forks and modified builds need their own name and logo. See [TRADEMARKS.md](TRADEMARKS.md). The bundled fonts in `game/assets/fonts/` are under the SIL Open Font License, each with its `OFL-*.txt`.
