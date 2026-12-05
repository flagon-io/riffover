---
title: REST API
description: "The Riffover REST API at api.riffover.com: conventions, versioning, errors and resources."
section: Developers
order: 2
---

# Riffover API

`https://api.riffover.com` is the Riffover REST API. The website's Next.js app (`web/`) serves it: `next.config.ts` rewrites the `api.` host to the app's `/api` routes, and `www.riffover.com/api/…` redirects to the API host, so every resource has one address. Locally, it answers at both `http://localhost:3000/api` and `http://api.localhost:3000`. Everywhere except production, the site links to `/api`. URLs inside responses are built from the request's own host (`ctx.url(path)` in a handler), so a local response links to local URLs.

Its one resource so far is Discover, Riffover's official [source](search-protocol.md). More will arrive with accounts, leaderboards and shared charts.

## Conventions

These follow the [syntaqx.com playbook](https://www.syntaqx.com/docs/api-design/principles), and GitHub's API for the root.

- **JSON only.** Every response is `application/json; charset=utf-8`, errors and server failures included, apart from bodiless `204`s. A request whose `Accept` header rules out JSON gets a `406`, and its body is JSON too.
- **Bodies are the resource.** An object for one resource, an array for a list, and no envelope. Metadata goes in headers: `Link` for pagination, `Request-Id` and `Api-Version`.
- **Naming:**
  - Paths are plural kebab-case nouns with no trailing slash (`/line-items`). A path with a trailing slash is a `404`.
  - Query parameters and JSON fields are snake_case.
  - Timestamps end in `_at` and use RFC 3339.
  - Booleans start with `is_`, `has_` or `can_`.
  - IDs are UUID v7 strings.
- **The root lists the API's resources**, one absolute `*_url` per entry point, like `https://api.github.com`. It lists API resources only, never the website's pages. Today it's `{ "discover_url": "https://api.riffover.com/discover" }`.
- **No version in the path.** Clients pin a dated version with the `Api-Version` request header, and the response echoes it. A request without the header is served by the oldest supported version. An unknown version gets a `400` that lists the supported ones. A breaking change ships as a new dated version, never in place.
  - Supported versions: `2026-12-04`.
- **Errors** are always the same shape, and the status code carries the outcome:

  ```json
  {
    "message": "The given data was invalid.",
    "errors": {
      "email": ["The email field is required."]
    }
  }
  ```

  `errors` appears only for field-level failures (`422`), keyed by dot paths.
- **Every response carries a `Request-Id`** (UUID v7). Log it, and include it in bug reports.
- **Methods:**
  - A method a resource doesn't support gets a `405`, with `Allow` listing the ones it does.
  - `OPTIONS` answers CORS preflights.
  - CORS is open to any origin while the API is public and read-only.

## Resources

| Method | Path | Returns |
| --- | --- | --- |
| `GET` | `/` | The API's entry points |
| `GET` | `/discover` | The source manifest |
| `GET` | `/discover/songs` | Search: `q`, `artist`, `title`, `part`, `difficulty`, `min_sec`, `max_sec`, `delivers`, `sort`, `cursor`, `limit` |
| `GET` | `/discover/match` | Listings for one recording: `artist`, `title`, `duration_sec`, `album` |
| `GET` | `/discover/suggest` | Up to 10 "Artist — Title" suggestions for `q` (2 letters or more) |
| `GET` | `/discover/browse` | Discover's front-page rows |

## Discover

`/discover` is Riffover's official source: it implements the [source protocol](search-protocol.md), which the game reads from every source a player adds. It searches Riffover's catalog and approved community uploads together.

- **Its own conventions.** Bodies follow the protocol, not the conventions above: camelCase Song fields, and lists as `{ "items": [...], "next": "<cursor>" }` with an opaque cursor instead of a `Link` header. Any source can be written against the protocol, and the game reads them all with one parser, so the official source speaks it exactly. Errors, `Request-Id` and `Api-Version` are the same as everywhere else.
- **Search** runs in Postgres: a weighted full-text index (title, then artist, then album and charter) with prefix matching as you type, plus `pg_trgm` similarity so typos still find the song. Listings live in a search table (`discover_song`, migration `0002_discover_search`) that each server instance refreshes from the catalog and the approved uploads at most once a minute; if one of them can't be read, its last rows stay.
- **Match** compares names with the same normalization as the game's track keys (`web/lib/discover/track-keys.ts`, checked against `tools/fixtures/track-keys.json`), within ±2 seconds, then tries a looser pass.
- **Caching and limits.** Listings send `Cache-Control: public, max-age=60, s-maxage=300, stale-while-revalidate=600`. Requests are rate limited per IP (300 a minute) with the database limiter; over it gets a `429` with `Retry-After`.
- **File URLs** for community uploads point at the website's stable `/discover/<id>/files/<role>` redirects, so a cached response never holds an expired signed URL.

The website's own [Discover page](https://www.riffover.com/discover) ranks its search with the same query.

## Adding a resource

The handlers live in `web/app/api/`, and the helpers live in `web/lib/api.ts`. Wrap every exported method in `route()`, which adds the shared headers, the version and `Accept` checks, and the JSON `500`. Return `json(...)` or `error(...)`. Then list the resource in the root (`web/app/api/route.ts`) and in the table above.
