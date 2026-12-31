# Riffover docs

The Markdown here is Riffover's documentation. It reads on GitHub as it is, and the public pages are also published on the website at [riffover.com/docs](https://www.riffover.com/docs), built from these same files.

## Guides

- [Getting started](getting-started.md): start here. What Riffover is, installing it, your first song, and the basics of playing: parts, difficulties, controls, local and online multiplayer, friends, Surge, the crowd meter and timing.
- [Make songs and charts](creating-content.md): make a chart, package a song, license and credit it, and share it on Explore through Riffover's listings or a source of your own.
- [Importing community charts](importing-charts.md): play `song.ini` + `notes.chart` / `notes.mid` folders and `.sng` files from a songs folder.
- [Riffover keeps working without us](works-without-riffover.md): what's local, what's online, and what happens if Riffover's servers are down or gone.
- [Share your songs with friends](song-server.md): turn on SHARE MY SONGS and people who follow you, or anyone with your code, get your songs in EXPLORE through Riffover. Or run the song server yourself.
- [Graphics and requirements](graphics.md): what Riffover needs, the GRAPHICS presets and settings, and what we've measured on real hardware.

## Reference

- [Chart format](chart-format.md): the community song folder Riffover keeps charts in, the `song.ini` keys it adds, and its charter's rules.
- [Source protocol](search-protocol.md): the HTTP protocol for running your own source of songs and charts.
- [Catalog sources](catalog-sources.md): where every free song in the catalog comes from, its license and credit, and the sourcing policy.
- [Accounts and verified scores](accounts-and-scores.md): profiles, leaderboards and friends; how replays are re-judged, what's checked, and game sign-in.

## Developers

- [Development](development.md): build and run Riffover from source, the repository's layout, the website, tests, CI and dev builds.
- [Architecture](architecture.md): how the game is put together.
- [REST API](api.md): the API at api.riffover.com.
- [Accounts and Explore uploads](explore-uploads.md): how the website's accounts, uploads (community song folders, .sng and zipped song folders), review, listings and Open in Riffover links work, and how to run them. Not published on the site.
- [Supporting Riffover](payments.md): the optional tip under the free download, Stripe Checkout and its webhook, donations and the SUPPORTER badge, what happens with no key, and how to set Stripe up. Not published on the site.
- [Online multiplayer: design](online-multiplayer.md): playing a song together from several PCs (four players at a time, up to eight PCs, the rest watching): rooms, agreeing on the song, starting together, the relay, and the build order. Live in the pre-release; not published on the site.
- [AUTO CHART](auto-chart.md): how good its charts are, the open problems in order, what's been tried, and how to improve it. Not published on the site.
- [Next up](next-up.md): where development stands and what comes next, in order: the online playtest checklist, AUTO CHART, Windows signing, and the known gaps. Not published on the site.
- [Go-live checklist](go-live.md): the dashboard steps (Stripe, Vercel, email) still to do before features work in production, and the switches to flip when pre-alpha ends.
- [Hosting: ours and yours](hosting.md): where our services run, how each is deployed, and how to run your own.

## Publishing a doc on the website

A doc is published at `/docs/<file name>` when it starts with a YAML frontmatter block. **A doc without frontmatter stays in the repository only**, which is the right place for operational notes (configuration, admin steps, SQL). To keep a doc that has frontmatter off the site for a while, add `publish: false`.

```yaml
---
title: Chart format           # short name for the sidebar and the browser tab
description: "One sentence for the docs index, search results and link previews."
section: Reference            # sidebar group: Guides, Reference or Developers
order: 1                      # position within the section (lower first)
---
```

`title`, `description` and `section` are required, and a malformed block fails the website's build with the file's name. The page's heading is the doc's own `# Heading`.

Write for GitHub first, and the site follows:

- Link to other docs with relative paths (`[Chart format](chart-format.md#notes)`). On the site, links to published docs go to their pages; links to anything else in the repository (code, unpublished docs) go to GitHub.
- Put images in [`images/`](images/) and link them relatively (`![…](images/chart-notes.svg)`), with alt text.
- Code blocks are highlighted by language (` ```jsonc `, ` ```sh `…), and ` ```mermaid ` diagrams are drawn on both. After adding or editing a diagram, run `npm run diagrams` in `web/` and commit what it writes to `web/content/diagrams/`: the site serves those drawings, so a diagram shows at its final size as the page loads. The web tests fail until every diagram has one.
- Heading anchors match GitHub's, so `#links` work in both places.

The website's loader is [`web/lib/docs.ts`](../web/lib/docs.ts), and the pages are in [`web/app/docs/`](../web/app/docs/).
