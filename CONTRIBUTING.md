# Contributing to Riffover

Thanks for helping. Riffover is a rhythm game you play along to the music on your own computer, and it's made in the open. Bug reports, charts, code, docs and accessibility feedback all count.

## Ways to help

- **Report a bug or ask for something:** open an [issue](https://github.com/flagon-io/riffover/issues/new/choose). The forms ask what we need: the build number (the title screen shows it), your music app and controller, and what happened.
- **Accessibility:** if something doesn't work with your setup, use the accessibility form. See [ACCESSIBILITY.md](ACCESSIBILITY.md).
- **Share charts:** upload hand-made charts on [riffover.com/discover](https://www.riffover.com/discover). Read [creating content](docs/creating-content.md) and the upload rules first: only share what you have the right to share.
- **Code and docs:** pull requests are welcome. For anything bigger than a fix, open an issue first so we can agree on the shape before you spend the time.
- **Security problems** go to [SECURITY.md](SECURITY.md), never a public issue.

Questions and chat: see [SUPPORT.md](SUPPORT.md).

## Getting set up

The [README](README.md#getting-it-running) covers the tools and how to build and run the game, and [Website](README.md#website) covers the site in `web/`. [docs/architecture.md](docs/architecture.md) explains how the pieces fit.

## Before you open a pull request

Run the checks for what you changed. CI runs the same ones, and a red check blocks the merge.

**Game (`game/`)**

```powershell
dotnet build game/Riffover.csproj
dotnet test game/tests/Riffover.Tests
```

For anything visual, attach a screenshot. The game can capture any screen without clicking through it:

```powershell
godot --path game -- --shot=playing --out=C:/temp/playing.png --size=1280x720
```

`game/src/Main.Shots.cs` lists every screen it knows.

**Website (`web/`)**

```bash
npm run lint
npm run typecheck
npm test
npm run test:a11y   # axe, WCAG 2.2 AA, desktop and phone
npm run build
```

Keep changes focused: one pull request per change, with a title that says what changed ("Game: fix the count-in when a song is paused"). Fill in the template: what a player notices, and how you checked it.

## What we hold to

These come from what Riffover promises its players, so reviews check them.

- **It keeps working without us.** No account is needed to play, and there are no online checks. A feature that talks to our servers must say plainly when it can't reach them, and everything else carries on. See [works without Riffover](docs/works-without-riffover.md).
- **Your audio stays home.** The learn pass analyzes audio in memory and throws it away. Never write captured audio to disk or send it anywhere.
- **Every platform is the goal.** Windows is where it runs today, not what it is. Keep platform code behind its interfaces (the media bridge, audio capture), and don't word copy as if Riffover were a Windows game.
- **No music services by name.** Riffover works with whatever is playing. Code, copy, docs and commit messages don't name music apps, streaming services or stores.
- **Only free audio ships.** Songs in the catalog are openly licensed, with hand-made charts that are licensed too. See [catalog sources](docs/catalog-sources.md).
- **Accessible by default.** Every game screen works with a guitar or gamepad alone, color is never the only signal, and the website passes the axe checks. More in [ACCESSIBILITY.md](ACCESSIBILITY.md).
- **The site mirrors the game.** The website's stage (`web/components/stage/`) shows what the game shows. A visual change to one goes to both.
- **Readable at a glance.** Muted text stays at `white/60` or brighter. Anything that fills on hover, focus or selection switches its text to stay readable on that fill.

## Style

- Formatting follows [.editorconfig](.editorconfig). C# follows the existing code: nullable on, records for data, and comments that say *why*.
- Copy is plain and specific: short sentences, no hype, and no promises about things that don't exist yet.
- Use the **Riffover** name for new things (projects, packages, branches).

## License

Riffover's code is [MIT](LICENSE). By contributing, you agree your contribution is released under the same license. The Riffover name and logo aren't covered: see [TRADEMARKS.md](TRADEMARKS.md). Everyone taking part follows the [code of conduct](CODE_OF_CONDUCT.md).
