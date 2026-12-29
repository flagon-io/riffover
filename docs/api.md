---
title: REST API
description: "The Riffover REST API at api.riffover.com: conventions, versioning, errors and resources."
section: Developers
order: 3
---

# Riffover API

`https://api.riffover.com` is the Riffover REST API. The website's Next.js app (`web/`) serves it: `next.config.ts` rewrites the `api.` host to the app's `/api` routes, and `www.riffover.com/api/…` redirects to the API host, so every resource has one address. Locally, it answers at both `http://localhost:3000/api` and `http://api.localhost:3000`. Everywhere except production, the site links to `/api`. URLs inside responses are built from the request's own host (`ctx.url(path)` in a handler), so a local response links to local URLs.

It serves Explore, Riffover's official [source](search-protocol.md), and players: game sign-in, verified scores, profiles, leaderboards and follows ([accounts and scores](accounts-and-scores.md)).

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
- **The root lists the API's resources**, one absolute `*_url` per entry point, like `https://api.github.com`. It lists API resources only, never the website's pages. Today that's `explore_url`, `device_authorizations_url`, `device_tokens_url`, `current_user_url`, `share_url`, `following_shares_url`, `friends_url`, `presence_url`, `invites_url`, `replays_url`, `player_url`, `leaderboards_url`, `weekly_leaderboard_url` and `leaderboard_url` (the last few as URI templates).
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

  `errors` appears only for field-level failures (`422`), keyed by dot paths. A `code` (snake_case) appears where a client acts on one particular failure, such as `finish_a_run`.
- **Every response carries a `Request-Id`** (UUID v7). Log it, and include it in bug reports.
- **Methods:**
  - A method a resource doesn't support gets a `405`, with `Allow` listing the ones it does.
  - `OPTIONS` answers CORS preflights.
  - CORS is open to any origin. The API never reads cookies: signed-in calls carry a bearer token, so another site can't act as a visitor.

## Resources

| Method | Path | Returns |
| --- | --- | --- |
| `GET` | `/` | The API's entry points |
| `GET` | `/explore` | The source manifest |
| `GET` | `/explore/songs` | Search: `q`, `artist`, `title`, `part`, `difficulty`, `min_sec`, `max_sec`, `delivers`, `sort`, `cursor`, `limit`, `ids` |
| `GET` | `/explore/match` | Listings for one recording: `artist`, `title`, `duration_sec`, `album` |
| `GET` | `/explore/suggest` | Up to 10 "Artist — Title" suggestions for `q` (2 letters or more) |
| `GET` | `/explore/browse` | Explore's front-page rows |
| `GET`, `PUT`, `DELETE` | `/explore/{id}/rating` | A listing's 👍/👎 counts and your vote; vote or take it back (bearer, `scores:write`) |
| `POST` | `/devices/authorizations` | Start game sign-in: `device_name`, `platform` |
| `POST` | `/devices/tokens` | Poll for, or refresh, the game's tokens |
| `DELETE` | `/sessions/current` | Sign this device out (bearer) |
| `GET` | `/me` | The signed-in player's profile and stats (bearer) |
| `GET` | `/me/friends/ghosts/{fingerprint}` | A friend's best run to race: its score over time, for the one just above `above` (bearer) |
| `GET` | `/me/following`, `/me/followers`, `/me/friends` | Who they follow; who follows them; who both (bearer), with friends' presence |
| `PUT`, `DELETE` | `/me/following/{username}` | Follow, unfollow (bearer) |
| `GET`, `PUT`, `DELETE` | `/me/presence` | What the player is doing, for friends; say it; sign off (bearer, `friends:read`) |
| `GET`, `POST` | `/me/invites` | Room invites from friends; invite a friend into your room (bearer, `friends:read`) |
| `DELETE` | `/me/invites/{id}` | Dismiss or accept an invite you got; take back one you sent (bearer, `friends:read`) |
| `GET` | `/me/following/shares` | People they follow who share their songs with followers (bearer, `friends:read`) |
| `GET`, `PATCH` | `/me/share` | Their shared songs: code, address, name, followers; rename or switch followers (bearer, `profile:read`) |
| `POST` | `/me/share/code` | A new share code; the old one stops working (bearer, `profile:read`) |
| `GET` | `/me/songlists` | Every favorite and songlist (bearer, `library:write` or `profile:read`) |
| `POST` | `/me/songlists/sync` | Send what changed, get what changed since `since` (bearer, `library:write`) |
| `GET`, `POST` | `/me/charts` | Charts you published from STUDIO; publish a version, or update the one you published (bearer, `charts:write`) |
| `DELETE` | `/me/charts/{id}` | Take a chart you published off Explore (bearer, `charts:write`) |
| `POST` | `/replays` | Upload a run's replay; answers the server's score (bearer, `scores:write`) |
| `GET` | `/players/{username}` | A profile (a private one answers only the name) |
| `GET` | `/players/{username}/plays` | `sort`: `top`, `recent` or `personal` |
| `GET` | `/leaderboards` | A song's ranked parts with their top five: `song` (`official:<id>` or `community:<id>`) |
| `GET` | `/leaderboards/week` | This week's song (one free song for everyone, Monday to Monday UTC) and the week's top runs on any part |
| `GET` | `/leaderboards/{fingerprint}` | One chart part's board: `limit`, `scope=friends` (bearer) |

## Explore

`/explore` is Riffover's official source: it implements the [source protocol](search-protocol.md), which the game reads from every source a player adds. It searches Riffover's catalog and approved community uploads together.

- **Its own conventions.** Bodies follow the protocol, not the conventions above: camelCase Song fields, and lists as `{ "items": [...], "next": "<cursor>" }` with an opaque cursor instead of a `Link` header. Any source can be written against the protocol, and the game reads them all with one parser, so the official source speaks it exactly. Errors, `Request-Id` and `Api-Version` are the same as everywhere else.
- **Search** runs in Postgres: a weighted full-text index (title, then artist, then album and charter) with prefix matching as you type, plus `pg_trgm` similarity so typos still find the song. Listings live in a search table (`explore_song`) that each server instance refreshes from the catalog and the approved uploads at most once a minute; if one of them can't be read, its last rows stay.
- **Match** compares names with the same normalization as the game's track keys (`web/lib/explore/track-keys.ts`, checked against `tools/fixtures/track-keys.json`), within ±2 seconds, then tries a looser pass.
- **Caching and limits.** Listings send `Cache-Control: public, max-age=60, s-maxage=300, stale-while-revalidate=600`. Requests are rate limited per IP (300 a minute) with the database limiter; over it gets a `429` with `Retry-After`.
- **File URLs** for community uploads point at the website's stable `/explore/<id>/files/<role>` redirects, so a cached response never holds an expired signed URL.
- **Updates.** A chart published from the game's STUDIO is updated in place by its publisher ([publishing charts](#publishing-charts)): its Song keeps its `id`, gains a higher `version` (the publisher's own version number), a new `updatedAt` and new file `sha256`s. `/explore/songs?ids=<id>,<id>` (up to 100 ids, comma-separated; ids the source doesn't list are left out) answers just those Songs, so the game can check what it installed: a chart file whose `sha256` differs from the one it installed is an update.

The website's own [Explore page](https://www.riffover.com/explore) ranks its search with the same query.

### Rating a chart

Players rate an Explore listing of Riffover's own source 👍 or 👎 from the game, once they've finished a run of it. `{id}` is the listing as plays name it: `official:<catalog id>` or `community:<listing id>` (a Song's `id` with its source in front), URL-encoded (`official%3Asectoid-feelings`) or not.

- **`PUT /explore/{id}/rating`** with `{ "vote": "up" }` or `{ "vote": "down" }` and a bearer token (`scores:write`). One vote per player and listing: voting again replaces it. It answers `200` with `{ "id": "official:sectoid-feelings", "up": 197, "down": 13, "vote": "up" }`.
- **`DELETE /explore/{id}/rating`** takes the vote back (fine when there was none) and answers the same shape with `"vote": null`.
- **`GET /explore/{id}/rating`** answers the same shape: with a bearer token, `vote` is the caller's own (or null); without one it's always null.
- **Only after a finished run.** The server needs a verified play of that listing by the caller, played to the end and not removed by review, so the game uploads the replay first and votes after. Without one: `403` with `"code": "finish_a_run"` and the message "Finish a run of this chart to rate it." The vote keeps the chart fingerprint of that latest finished run.
- **Errors:** `401` without a valid token (an invalid token on `GET` too), `404` for an id that isn't listed on Explore, `422` for a vote that isn't `up` or `down`, `415`/`400` for a body that isn't JSON. Votes are limited to 120 an hour per player (reads to 600).
- **On listings.** `/explore/songs`, `/explore/match` and `/explore/browse` carry each Song's `rating` (`{ "up": 197, "down": 13 }`), counted when the response is made; cached responses may be a few minutes behind. `sort=popular` ranks by the lower bound of the Wilson score interval (95%) on the 👍 share (`web/lib/explore/ratings.ts`).

## Players and scores

How it fits together, and why, is in [accounts and scores](accounts-and-scores.md). The wire details:

- **Sign-in is the OAuth 2.0 device flow (RFC 8628).** `POST /devices/authorizations` with `{ "device_name": "Riffover on Windows", "platform": "windows" }` answers `201` with `device_code`, `user_code` (`XXXX-XXXX`), `verification_uri` (`https://www.riffover.com/link`), `verification_uri_complete` (code filled in), `expires_in` (600) and `interval` (5). The game polls `POST /devices/tokens` with `{ "grant_type": "urn:ietf:params:oauth:grant-type:device_code", "device_code": "…" }`; until the player approves it gets `400` with `error: "authorization_pending"` (or `slow_down`: wait 5 seconds longer), then `access_denied` or `expired_token` end it. Approval answers `{ access_token, token_type: "Bearer", expires_in, refresh_token, scope }`; `GET /me` then says who signed in. A user code works once and lives ten minutes; starting is limited to 10 per IP per 10 minutes.
- **Tokens.** Access tokens (`rva_…`) last an hour. `{ "grant_type": "refresh_token", "refresh_token": "rvr_…" }` returns a new pair and retires the old refresh token; presenting a retired one again signs that device out (`invalid_grant`), because only a copied token gets reused. A session unused for 90 days ends. The scope is `scores:write profile:read friends:read library:write charts:write`, nothing else: a game token can't change a password, an email or a profile. A refresh sets the session's scope to the current one, so a scope added later reaches signed-in games at their next refresh. The server stores only hashes of tokens.
- **Bearer calls** send `Authorization: Bearer rva_…`. An unknown, expired or signed-out token gets a `401` with `WWW-Authenticate: Bearer error="invalid_token"`; the game then refreshes once, and if that fails it shows itself signed out.
- **`POST /replays`** takes the replay JSON described in [the replay format](accounts-and-scores.md#the-replay), optionally gzipped (`Content-Encoding: gzip`), up to 4 MB. It answers the play the server recorded: `201` when new, `200` when the same replay (by `id`) came before, so retrying is safe. The body has the server's `score`, `accuracy`, `full_combo`, `notes_hit`, `notes`, `misses`, `overstrums`, `ghost_inputs`, `ranked`, `status` (`ok` or `flagged`), `flags`, plus `rank` and `personal_best`. A chart whose fingerprint doesn't match its notes gets a `422`. 120 uploads an hour per player.
- **Profiles** (`GET /players/{username}`, `GET /me`) carry `badges`, in display order, when the profile is public (or it's your own): `[{ "id": "supporter", "name": "Supporter", "description": "Chipped in to support Riffover's development.", "awarded_at": "2026-12-05T18:00:00.000Z" }]`. Ids are `supporter`, `pre-alpha` and `publisher` today; treat unknown ids as new badges, not errors. A private profile answers no badges. Support amounts and emails never appear in the API.
- **Leaderboard entries** are plays with a `rank`: `player` (`username`, `display_name`, `avatar_url`, `url`), `song`, `chart`, `score`, `accuracy`, `full_combo`, `notes_hit`, `notes`, `misses`, `overstrums`, `ghost_inputs`, `device`, `no_fail`, `leniency` and `played_at`. Public boards are cached for 30 seconds. `avatar_url` (in a player, a profile or a person) is the website's 512 px WebP of the player's avatar (`https://www.riffover.com/avatars/<id>/512`; 128 and 48 also exist), or null: it never changes for a given URL, so cache it as long as you like.

### Favorites and songlists

The game keeps favorites and songlists locally and syncs them with one call ([why and how](accounts-and-scores.md#favorites-and-songlists)). A song is the game's track key (`"muldjord|armygeddon|198"`, up to 300 characters), with its title and artist for display. A list's `id` is `"favorites"` or one the client makes (`^[a-z0-9-]{1,64}$`).

**`POST /me/songlists/sync`** (bearer, `library:write`):

```json
{
  "since": 1042,
  "lists": [{ "id": "road-trip", "name": "Road trip", "updated_at": "2026-12-05T18:04:11.250Z", "deleted": false }],
  "items": [
    {
      "list": "favorites",
      "key": "muldjord|armygeddon|198",
      "title": "Armygeddon",
      "artist": "Muldjord",
      "added_at": "2026-12-05T18:03:59.120Z",
      "updated_at": "2026-12-05T18:03:59.120Z",
      "deleted": false
    }
  ]
}
```

- **`since`** is the highest `rev` the client has (0 for everything). `lists` and `items` are optional: send only what changed. `deleted` defaults to false, an item's `added_at` to its `updated_at`.
- **Last write wins.** Lists are applied first, then items, in one transaction. A row is written only when it's new or its `updated_at` is strictly later than the stored one; anything else is ignored. Timestamps more than 5 minutes ahead of the server's clock are pulled back to that, so a wrong clock can't win forever.
- **Tombstones.** `"deleted": true` keeps the row as a tombstone, and a later write undeletes it. Deleting a list leaves its items alone: clients hide the items of deleted lists.
- **Favorites** is always named `Favorites` (its `name` is ignored) and can't be deleted (`deleted: true` is ignored). It's created when an item names it. An item on any other list that doesn't exist is skipped.
- **Limits:** at most 100 live lists besides Favorites, and 5,000 live items on a list. Writes past them are skipped and counted in `skipped`. One request carries at most 500 lists and 5,000 items (more is a `413`) and 4 MB.
- **Validation.** `name` is 1 to 60 characters after trimming, `key` 1 to 300, `title` and `artist` up to 200, and times are ISO 8601. Anything else is a `422` with `errors` keyed like `items.3.key`.

It answers `200` with every row written after `since`, with the same fields as the request, times as ISO strings with milliseconds:

```json
{ "rev": 1047, "lists": [{ "id": "road-trip", "name": "Road trip", "updated_at": "2026-12-05T18:04:11.250Z", "deleted": false }], "items": [], "skipped": 0 }
```

`rev` is the player's highest rev now (or `since` when they have nothing); store it and send it as the next `since`. Every write, from any device or the website, takes the next number from one sequence shared by lists and items, so rows the client wrote itself come back too: apply them by the same rule. A `since` ahead of anything the server has (another server, a restored database) answers everything. Edits on the website (Settings → Songlists) are writes with the server's time, a millisecond past the stored one at least, so they win against what they changed.

**`GET /me/songlists`** (bearer, `library:write` or `profile:read`) answers the same shape as a sync from 0 that sends nothing. Both share a limit of 600 calls an hour per player.

## Sharing songs

A signed-in player can share the songs on their PC with friends: Riffover's song server runs on their PC and connects out to the rooms relay, which serves it as an ordinary [source](search-protocol.md) at `https://rooms.riffover.com/shares/<code>` (the base is `RIFFOVER_SHARES_URL` on the website). Friends add the code in EXPLORE; people who follow the player see the share without it, unless the player turns that off. The player manages it in the game or at Settings → Sharing on the website.

- **`GET /me/share`** (bearer, `profile:read`) answers the caller's share, made on the first call. The relay calls it with the sharer's token to learn which code it serves.

  ```json
  { "code": "K7Q2MXW4", "display_code": "K7Q2-MXW4", "url": "https://rooms.riffover.com/shares/K7Q2MXW4", "name": "Sam's songs", "followers": true }
  ```

  - `code` is 8 characters from `23456789ABCDEFGHJKMNPQRSTUVWXYZ` (no 0, O, 1, I or L), random, and unique; `display_code` is how to show it.
  - `name` is what friends see the source as: 1 to 40 characters, `<display name>'s songs` to start with.
  - `followers`: people who follow the player see the share automatically (`true` to start with).
- **`PATCH /me/share`** (bearer, `profile:read`) takes `{ "name": "Late night set", "followers": false }`, either field optional, and answers the same shape. The name is trimmed first. An empty or too-long name, a `followers` that isn't a boolean, or any other field is a `422` with `errors`.
- **`POST /me/share/code`** (bearer, `profile:read`) replaces the code and answers the same shape. The old code stops working at once, so friends who added it need the new one. 10 an hour per player (shared with the website's "Get a new code").
- **`GET /me/following/shares`** (bearer, `friends:read`) answers the people the caller follows whose share has `followers` on, by display name, never the caller. Each has the fields of `/me/following` and the share:

  ```json
  {
    "items": [
      {
        "username": "sam",
        "display_name": "Sam",
        "avatar_url": null,
        "friend": true,
        "since": "2026-12-05T18:00:00.000Z",
        "url": "https://api.riffover.com/players/sam",
        "share": { "name": "Sam's songs", "url": "https://rooms.riffover.com/shares/K7Q2MXW4", "code": "K7Q2MXW4", "display_code": "K7Q2-MXW4" }
      }
    ]
  }
  ```

  A listed share is only an address: whether the player's PC is on and sharing right now is for the relay to answer.

## Friends and presence

Following is one-way; two players who follow each other are friends. The game's FRIENDS page reads `/me/following` and `/me/followers` and merges them; following and removing are `PUT` and `DELETE /me/following/{username}` (a `404` with a message for a player who doesn't exist; removing a friend unfollows them, and they aren't told).

While the game runs and the player is signed in, it tells friends what they're doing:

- **`PUT /me/presence`** (bearer, `friends:read`) takes `{ "activity": "menu" | "playing" | "room", "room": "K7Q2MX" }` and answers `204`. The game sends it about once a minute, and when the activity changes, while someone is at it (it stops after ten minutes with nothing pressed in the menus) and they follow anyone. `room` counts only with `room`, and only while the player's room has a free place (otherwise `null`); dashes and case don't matter. Anything else is a `422` with `errors`. 30 a minute per player.
- **`DELETE /me/presence`** signs off: offline now, last seen now. The game sends it when it closes, and when the player turns off SHOW FRIENDS I'M ONLINE (after which it sends nothing).
- **`GET /me/presence`** answers the caller's own, in the shape below.

Friends' presence comes in each friend's entry in the three lists; someone who isn't a friend has no `presence` field:

```json
"presence": { "online": true, "activity": "room", "room_code": "K7Q2MX", "last_seen_at": "2026-12-07T18:00:00.000Z" }
```

A player is online for 150 s after the game last said something, unless it signed off. Offline, `activity` and `room_code` are `null` and `last_seen_at` says when they were last on (`null`: never).

**Invites.** A player in an online room can invite a friend into it; the friend's game shows the invite for 10 minutes (bearer, `friends:read` for all three):

- **`POST /me/invites`** takes `{ "to": "<username>", "room": "K7Q2MX" }` and answers `201` with the invite. `room` is normalized like presence's (dashes and case don't matter); anything else is a `422` with `errors`. Only to a friend: a player who doesn't exist or isn't a friend is a `404` ("No friend by that name."), yourself a `422`. There's one live invite per sender and friend: inviting again replaces it (a new `id`, new times, shown again even if dismissed). 20 a minute per player.
- **`GET /me/invites`** answers `{ "items": [...] }`: invites to the caller that haven't expired or been dismissed, from people who are still friends, newest first.
- **`DELETE /me/invites/{id}`** answers `204`: the recipient dismisses it (also when they accept and join), the sender takes it back. Anyone else, or an `id` that doesn't exist, gets a `404`.

```json
{ "id": "0193f2c4-…", "from": { "username": "amy", "display_name": "Amy", "avatar_url": null, "url": "https://api.riffover.com/players/amy" }, "room_code": "K7Q2MX", "created_at": "2026-12-07T18:00:00.000Z", "expires_at": "2026-12-07T18:10:00.000Z" }
```

## Publishing charts

STUDIO → PUBLISH in the game puts one version of a player's chart for a song on Explore, signed in ([creating content](creating-content.md#publish)). It's an Explore upload like the website's (it waits for review, shows in Settings → Uploads, and is listed as a community chart once approved), with these rules:

- **Chart only.** `notes.mid` or `notes.chart` and the `song.ini`, sent in the request; the listing's license is "Chart only, no audio". There's no field for audio, and a body carrying `audio`, `song`, `guitar`, `files` or `package` is refused. A chart on its own is welcome for any song: players play along with their own copy in their music app.
- **One listing per player and song**, by the game's track key. Publishing again updates that listing: its files are replaced (stored per revision), `revision` goes up, and Explore's Song gets the new `version`. An approved listing stays on Explore through updates; a rejected one goes back to review with the new chart; publishing the version that's already there changes nothing.
- **The player's own charts only.** `how` is how the version was made: `take` (RECORD) or `edit` (the chart editor). Everything else is refused with `422` and a message saying why:
  - AUTO CHART versions (`how: "auto"`, or a `song.ini` with `riffover_origin = generated`): "AUTO CHART versions stay private: Explore lists charts people made. RECORD OVER IT or EDIT IT, then publish that version."
  - `hand-made` versions, which in the game are charts that came with a download: someone else's to share.
  - edits of a chart got from Explore (the `song.ini` still has `riffover_listing`): someone else shared it.
- **The published `song.ini`** is the game's own with `name`, `artist` and `charter` set from the listing (the charter is the player's display name) and `riffover_source_app` and `riffover_listing` left out.

**`POST /me/charts`** (bearer, `charts:write`), up to 4 MB:

```jsonc
{
  "track_key": "muldjord|armygeddon|198",   // the game's track key
  "title": "Armygeddon",
  "artist": "Muldjord",
  "duration_sec": 197.6,
  "version": 5,                             // the publisher's version number (STUDIO → VERSIONS)
  "version_sha256": "…",                    // that version's fingerprint, as the game's ChartVersions computes it
  "how": "take",                            // "take" or "edit"
  "rights_confirmed": true,                 // the player made this chart; no audio
  "chart": { "format": "mid", "data": "<base64>" },  // "mid" or "chart", up to 2 MB
  "ini": { "data": "<base64>" }             // optional song.ini, up to 256 KB
}
```

It answers `201` for a new listing and `200` for an update (or no change), with the published chart:

```jsonc
{
  "id": "6f1c…",                  // the listing (riffover.com/explore/<id>) and its Song id on Explore
  "track_key": "muldjord|armygeddon|198",
  "title": "Armygeddon", "artist": "Muldjord",
  "status": "pending",            // "pending", "approved" or "rejected"
  "reject_reason": null,
  "version": 5, "version_sha256": "…", "how": "take",
  "revision": 2,                  // 1, then one more per update
  "published_at": "2026-12-05T18:00:00.000Z",
  "updated_at": "2026-12-05T19:30:00.000Z",
  "url": "https://www.riffover.com/explore/6f1c…",
  "changed": true,                // false when that version was already published
  "previous_version": 3           // what was published before, or null
}
```

Errors: `422` with field `errors` for a bad body, a chart the game couldn't play or an AUTO CHART version; `429` when five of the player's uploads already wait for review (a first publish only) or past 30 publishes an hour.

**`GET /me/charts`** (bearer, `charts:write`) answers `{ "charts": [ … ] }`, the same shape without `changed` and `previous_version`, newest change first: the game reads it to mark the PUBLISHED version and to say when a newer one is waiting. **`DELETE /me/charts/{id}`** takes one off Explore for good (`204`; `404` when it isn't the caller's).

## Old game builds

The game names its build in its `User-Agent` (`Riffover/0.1.0-dev.14`; a local build sends `Riffover/0.1.0 (local)`). When a build is older than the oldest one we still want players on, every API response tells it so. Nothing is refused: an old build keeps working, and the game tells the player which build to update to.

- `Deprecation: @1767225600` ([RFC 9745](https://www.rfc-editor.org/rfc/rfc9745)): since when that build has been deprecated, in unix seconds.
- `Sunset: Sun, 01 Mar 2026 00:00:00 GMT` ([RFC 8594](https://www.rfc-editor.org/rfc/rfc8594)): when riffover.com may stop serving it, if a date has been set.
- `Riffover-Minimum-Build: 14`: the oldest build that is still supported.
- `Link: <https://www.riffover.com/download>; rel="successor-version", <…/docs/api.md#old-game-builds>; rel="deprecation"; type="text/html"`.

The site sends these from three environment variables (`web/lib/game-support.ts`, applied by `route()`). Set them on Vercel, then redeploy:

| Variable | Meaning |
| --- | --- |
| `RIFFOVER_GAME_MIN_BUILD` | The oldest supported build. Unset or `0` sends nothing. |
| `RIFFOVER_GAME_DEPRECATED_AT` | An ISO date for `Deprecation`. If it's unset, the time of the request is used. The game tells the player again only when the build to get to or the sunset changes, never for a new `Deprecation` date. |
| `RIFFOVER_GAME_SUNSET` | An ISO date for `Sunset`. Optional. |

The game reads these headers on every call it makes to riffover.com (`game/src/Online/ServerSupport.cs`). Once per launch it shows a toast saying which build it needs. The main menu's UPDATE entry is marked NEEDED. After the sunset date the wording gets firmer ("online features on this build may stop working"). Play is never blocked.

A dev build can also set the floor with no deploy: run the Dev build workflow with `-f minimum_build=14`. That writes `minimumBuild` into `latest.json`, and the game reads it the same way.

## Adding a resource

The handlers live in `web/app/api/`, and the helpers live in `web/lib/api.ts`. Wrap every exported method in `route()`, which adds the shared headers, the version and `Accept` checks, and the JSON `500`. Return `json(...)` or `error(...)`. Then list the resource in the root (`web/app/api/route.ts`) and in the table above.
