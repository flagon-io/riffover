# Security policy

Thanks for helping keep Riffover and its players safe.

## Reporting a vulnerability

**Please don't open a public issue.** Report it privately through GitHub instead:

1. Go to the [Security tab](https://github.com/flagon-io/riffover/security) of this repository.
2. Choose **Report a vulnerability**.
3. Describe the problem, how to reproduce it, and what someone could do with it.

Only the maintainers can see the report. We'll acknowledge it within a few days, keep you posted while we fix it, and credit you in the advisory if you'd like.

## What's in scope

- **The game** (`game/`): anything that lets a song source, a download, a chart file, a deep link (`riffover://`), or another program on the PC run code, read or write files outside Riffover's folders, or crash the game on purpose.
- **The website and API** (`web/`, www.riffover.com and api.riffover.com): authentication and sessions, account takeover, access to other people's data, upload handling, cross-site scripting, request forgery, and similar.
- **Downloads**: anything that gets the game to accept a file that doesn't match what its listing declared (size and SHA-256), or to unpack an archive outside its folder.
- **Scores**, once online scores exist: ways to get a score accepted that the server didn't verify.

Out of scope: problems that need someone to already control your computer or account, missing security headers with no real impact, rate limits on endpoints that don't do anything sensitive, and reports from automated scanners without a working example.

## Supported versions

Riffover is pre-alpha. Fixes go into the latest development build and `main`; there are no older releases to patch.

## How Riffover treats outside input

Every song source, catalog listing and download is treated as untrusted. [docs/search-protocol.md](docs/search-protocol.md) describes the checks the game runs (HTTPS only, size and checksum limits, archive rules, nothing executable ever extracted or run), and [docs/works-without-riffover.md](docs/works-without-riffover.md) covers what still runs without our servers.
