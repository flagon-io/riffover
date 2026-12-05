# Accounts, Discover listings and uploads (website)

The website (`web/`) has accounts and **Discover** (`/discover`): Riffover's official listings. It lists the game's free catalog (`catalog/v1/catalog.json`, fetched on the server and cached for about ten minutes; if it can't be read, community uploads still list) next to approved community uploads. Signed-in players share a song or chart in the formats the rhythm-game community already uses, with its attribution; an admin reviews it, and approved uploads are listed in the format they were uploaded in. Every listing has a public, indexable page with a share card, and an **Open in Riffover** button that opens it in the game.

## Pieces

| Where | What |
| --- | --- |
| `web/lib/server/auth.ts` | Better Auth: email + password, usernames, two-factor (TOTP + backup codes), database rate limiting. Endpoints at `/auth/*` (not `/api`, which redirects to the API host). |
| `web/lib/account-rules.ts` | Password, username and country rules, shared by the forms and the server |
| `web/lib/server/db/` | Drizzle schema; migrations in `web/drizzle/` |
| `web/lib/server/storage.ts` | S3-compatible storage (R2) with presigned URLs; a filesystem driver for development |
| `web/lib/server/email.ts` | Pluggable email sender: Resend, the dev console, or none |
| `web/lib/discover/` | What an upload is (`package.ts`), the byte-level checks (`validate.ts`), the community format readers (`formats/`: `midi.ts`, `dotchart.ts`, `ini.ts`, `sng.ts`, `zip.ts`, and `folder.ts` for song folders and the archive rules), the upload form's preview (`read-upload.ts`), listing summaries (`song-summary.ts`, `chart-stats.ts`), catalog.json parsing (`catalog.ts`), listings, deep links and formats (`listings.ts`), what listings share (`norms.ts`), the filter config (`filters.ts`) and the source-protocol mapping (`protocol.ts`, `source-song.ts`) |
| `web/lib/server/catalog.ts` | Loading the catalog and approved uploads as listings |
| `web/lib/server/submissions.ts` | Upload, finalize, list and review |

Pages: `/sign-up`, `/sign-in`, `/sign-in/two-factor`, `/forgot-password`, `/reset-password`, `/account`, `/discover`, `/discover/songs/<catalog id>`, `/discover/<submission id>`, `/discover/upload`, `/admin/review`, `/content-policy`, `/terms` and `/privacy` (both drafts pending legal review).

## What to upload

Songs in the community's own formats, the ones charting tools save and other rhythm games read. No conversion: what's uploaded is stored and served as it is. Pick one of two ways on the form:

**A song folder's files**, one of each:

| File | What | Limit |
| --- | --- | --- |
| `notes.mid` or `notes.chart` (required) | The chart. Any name works; it's stored as `notes.mid` / `notes.chart`. | 2 MB |
| `song.ini` | Metadata and settings (below). Stored and sent to the game with the chart. | 256 KB |
| `song.ogg`, `guitar.ogg` | Backing track and guitar stem, Ogg Vorbis | 40 MB each |
| Cover art | PNG or JPEG, at most 4096×4096 | 2 MB |
| `license.txt`, `readme.txt` | The license text or notice; credits | 64 KB each |

**One file**: a `.sng` (the single-file song container community tools write) or a `.zip` of a song folder (`song.ini`, `notes.mid` or `notes.chart`, audio stems such as `song.ogg`, `guitar.ogg`, `drums_1.ogg`…, `album.png`), with the files at the top of the zip or inside one folder. A zip may also hold a single `.sng`. Cover art, a license file and a readme can go next to the package. Up to 90 MB in all.

A package already holds the chart, `song.ini` and audio, so an upload has either the loose files or a package, never both.

### How the files are checked

Everything is read again on the server once it's in storage (`validate.ts`), the way the game's readers read it, so a listing never offers something the game can't import:

- **`notes.mid`**: a Standard MIDI File with at least one part the game plays, by track name: `PART GUITAR` (or `T1 GEMS`, or `PART GUITAR COOP`), `PART BASS`, `PART RHYTHM`, `PART KEYS`, `PART DRUMS` (or `PART DRUM`). Notes 60/72/84/96 and up are Easy to Expert; drum note 95 is Expert+'s double kick. A file with no `PART` tracks is read whole, as guitar (older packs). Same rules as `game/src/Charts/MidiChart.cs`.
- **`notes.chart`**: a `[Song]` or `[SyncTrack]` section and at least one instrument section with notes: `[ExpertSingle]` … `[EasySingle]` (or `DoubleGuitar`), `DoubleBass` (or `SingleBass`), `DoubleRhythm`, `Keyboard`, `Drums`; `N 32` on drums is Expert+. UTF-8, UTF-16 or Latin-1. Same rules as `DotChart.cs`.
- **`.sng`**: the `SNGPKG` header, version, XOR mask, metadata block, file index and file data, per the community SngFileFormat spec. Every file must sit inside the data block without overlapping another, and its bytes are unmasked and checked like a zip's.
- **`.zip`**: the archive rules from [the source protocol](search-protocol.md), the same ones the game unpacks with (`PackageArchive.cs`): at most 64 files and 300 MB unpacked (counted as the bytes come out, so a zip bomb stops early); only song-folder file types (`.ini`, `.chart`, `.mid`, `.sng`, `.ogg`, `.opus`, `.mp3`, `.wav`, `.flac`, `.png`, `.jpg`, `.txt`), anything else rejects the upload; no absolute paths, `..`, links or duplicate names; nothing executable, ever; stored or deflated entries only, CRC-checked; no zip64 or encryption.
- **Inside a package**: it needs `notes.mid` or `notes.chart` (`notes.mid` wins when there are both, as in the game, and `notes.chart` is used when the MIDI has nothing playable). Each file must be what its name says (Ogg, MP3, WAV, FLAC, PNG and JPEG by their headers; Ogg Vorbis checked page by page, which also gives the song's length).
- **Loose audio** is a single Ogg Vorbis stream with valid page checksums, up to 20 minutes. Covers are real PNG or JPEG; text files are UTF-8.

### How song.ini is read

`song.ini` (loose, inside a zip, or a `.sng`'s metadata) is read the way `SongIni.cs` reads it: `key = value` lines under `[song]`, keys in any case, the first value wins, rich-text tags stripped. When there's no `song.ini`, a `notes.chart`'s own `[Song]` section stands in.

| Key | Used for |
| --- | --- |
| `name`, `artist` | Prefill the title and artist on the form |
| `charter` (or `frets`) | Prefills the chart author |
| `album` | The listing's Album row and the protocol Song's `album` |
| `song_length` | The listing's length when there's no audio to measure |
| `diff_guitar`, `diff_drums`… | Read, with `-1` meaning not charted; the listing's parts come from the chart itself |
| `delay` and everything else | Kept: the file goes to the game with the chart |

The form reads the files in the browser as soon as they're picked (`read-upload.ts`): it fills in the fields it can, says where they came from, and shows what it found ("notes.mid · Guitar (Easy, Medium, Hard, Expert) · Drums (Expert, Expert+)"; for a package, which audio files it holds). Anything it filled in can be changed before submitting; fields someone has typed in are never overwritten.

## Upload flow

1. `POST /uploads` (signed in, same origin, rate limited) with the attribution and the file list (role, name, size). Roles: `chart`, `ini`, `package`, `song`, `guitar`, `cover`, `license`, `readme`. The server validates them, records a submission as `uploading`, and answers with one presigned PUT URL per file, signed for that key, size and content type and valid for 10 minutes. Storage credentials never leave the server.
2. The browser PUTs each file straight to the bucket, under `submissions/<id>/` and its community name: `notes.mid` / `notes.chart`, `song.ini`, `song.sng` / `song.zip`, `song.ogg`, `guitar.ogg`, `cover.png`, `license.txt`, `readme.txt`.
3. `POST /uploads/<id>/finalize`: the server reads every file back and checks it (above), records each sha256, and moves the submission to `pending`. A package with audio in it is held to the audio rules here, whatever the form said. Any failure deletes the whole upload.
4. An admin approves or rejects (with a reason the uploader sees) at `/admin/review`. Admin tools need the `admin` role and two-factor auth turned on.
5. Approved uploads show on `/discover` with full credits. Downloads go through `/discover/<id>/files/<role>`, which redirects to a presigned GET URL valid for 5 minutes and keeps the community file name. Pending and rejected files are visible only to their uploader and admins.

### Copyright first

The upload page opens with the rules before the form: charts (notes and timing, no audio) are welcome for any song, including commercial ones and charts generated with LEARN; audio is only accepted when it's the uploader's own work or released under CC0, CC BY, CC BY-SA or MIT (public domain as CC0), never ripped audio or tracks from commercial releases. For a copyrighted song, share the chart on its own: `notes.mid` or `notes.chart` (with its `song.ini` if you like), or a package without audio. The page links the [content policy](https://www.riffover.com/content-policy) and the takedown address, and notes that artist verification (letting artists upload their own recordings) is planned, without a date.

The form has three required checkboxes, unticked by default, and Submit stays off until each is ticked: the uploader owns what they upload or it's licensed for redistribution; the license picked is accurate; infringing uploads are removed and repeat infringers lose upload access. An upload with audio needs a fourth (the audio is their own or openly licensed and not from a commercial release), an open license, and a license file. **A `.sng` or zip with any audio file in it counts as an upload with audio**: the form asks for the fourth confirmation as soon as it sees audio in the package, and the server reads the package itself and refuses it if the rules aren't met (its license file may be inside the package or next to it). Short reminders sit next to the license picker, the audio fields and the package picker. The server enforces the same (`uploadRequestSchema`, `audioIssues`) and records each confirmation on the submission. The uploader also says whether the chart was made by hand or generated by Riffover's LEARN; generated charts are listed as "Generated by Riffover". "Chart only, no audio" uploads can't include audio. The review page and the rejection reasons put copyright first.

## Listings and Open in Riffover

- `/discover` lists everything, newest first. One filter config (`lib/discover/filters.ts`: key, label, single/multi/range, options, URL parameter, predicate) drives the type switch (All / Songs / Charts), the filter panel (type, instrument, difficulty, license, chart origin, listed in, length, tempo), the removable chips and the URL (`?type=song&inst=guitar&diff=expert&license=cc&origin=authored&len=mid&bpm=fast&sort=title&view=list&page=2`). Parts, difficulties, note counts and tempo come from reading each chart or package once (cached by its sha256).
- **Formats:** every listing has a format, from its files (the protocol's `role` and `format`): **Song folder (notes.mid)**, **notes.chart**, **.sng package** or **Song folder (zip)**. Listing pages have a Format row with what's inside: the chart, `song.ini`, and "Chart only" or "Chart + audio stems: song, guitar, drums" (for a package, read from the package). What almost every listing in view shares (kind, parts, difficulties, chart origin, format; `lib/discover/norms.ts`) is said once above the results, and cards only mention where they differ, so a `.sng` among notes.mid folders says ".sng" and the rest say nothing.
- **Difficulties** come from the chart: Easy to Expert per part, plus Expert+ for drums with the double kick.
- Listing pages: `/discover/songs/<catalog id>` and `/discover/<submission id>` (approved only; pending and rejected pages are visible to their uploader and admins, and never indexed). Each has an Open Graph image, and both kinds are in the sitemap.
- Creative Commons, CC0 and public-domain listings say "Creative Commons: free to download and keep" (or public domain), linked to the license. This comes from the license id only.
- **Open in Riffover** links are `riffover://song/<catalog id>` and `riffover://community/<submission id>`. The game opens links to uploads with a `notes.mid` and a backing track; everything else (notes.chart, packages, chart only) installs from DISCOVER in the game. Next to it, **Get Riffover** goes to `/download`, with a note on what to do if nothing happens.
- **Source protocol:** the API at `api.riffover.com/discover` ([api.md](api.md)) lists approved uploads as [source-protocol](search-protocol.md) Songs whose `files` say what was uploaded: `chart` + `mid` or `chart` + `chart` for a song folder (with `ini` + `ini` when it has a `song.ini`, and `song` / `guitar` + `ogg` for stems), or `package` + `sng` / `zip`. `album` comes from the `song.ini`. The game installs all of them (`game/src/Discover/DiscoverInstaller.cs`): `notes.mid` + Ogg through the catalog installer; song folders (with their `song.ini`, stems and cover) and packages into `user://discover/packages` for the importer.
- Entry routes, for the game: `GET /discover/<submission id>/entry` answers an approved upload with a `notes.mid` and backing track as a Song, with absolute, short-lived signed file URLs and `cache-control: private, no-store`; anything else is a 404. `GET /discover/songs/<catalog id>/entry` answers a catalog song the same way, with its public content.riffover.com URLs (503 while the catalog can't be read).

Differences from the protocol's Song as written: `license` carries an extra `name`; `chartOrigin` on uploads is what the uploader said, not something the site can check; a song folder's `song.ini` is a file with role `ini`, which the protocol doesn't list yet (older builds ignore it).

## Configuration

Every variable is listed in [`web/.env.example`](../web/.env.example). Production needs `BETTER_AUTH_SECRET`, `BETTER_AUTH_URL`, `DATABASE_URL` (+ `DATABASE_URL_UNPOOLED` for migrations) and the `S3_*` variables. Email is optional: without a provider, sign-up doesn't wait for email verification and password reset by email is switched off. Pages read the email setting at build time, so redeploy after adding a provider.

The bucket stays private. Its CORS rules must allow `PUT`, `GET` and `HEAD` from the site's origins (and `http://localhost:3100` for testing against it locally), with the `content-type` request header allowed.

## Database migrations

`npm run build` runs `scripts/migrate.mjs` first, which applies `web/drizzle/*.sql` to `DATABASE_URL_UNPOOLED` (or `DATABASE_URL`), so each Vercel deployment migrates its database. Without either variable it does nothing. After changing `lib/server/db/schema.ts`, run `npm run db:generate` and commit the new migration. Locally, PGlite migrates itself on first use.

## Making the first admin

1. Sign up on the site as usual.
2. Give the account the admin role, either with the script (`DATABASE_URL_UNPOOLED` set, from `web/`):
   ```sh
   npm run admin:grant -- <username or email>
   ```
   or with SQL in the database console:
   ```sql
   update "user" set role = 'admin' where username = '<username>';
   ```
   Usernames are stored lowercase. `--revoke` (or `role = 'user'`) takes it away.
3. Turn on two-factor auth in account settings. `/admin/review` works once both are in place.

## Not done yet

- Opening chart-only uploads, notes.chart uploads and packages from a link (they install from DISCOVER in the game).
- Zip64 and encrypted zips, and loose stems other than `song` and `guitar` (put them in a zip or `.sng`).
- Cover art from inside a package: upload it next to the package to show it on the listing.
- Publishing approved songs into the game's `catalog/v1/catalog.json`. The catalog is built by `tools/catalog/publish.py` from `songs.json`, which would overwrite entries a website action added, and its files live in another bucket. A reviewer can copy an approved upload (files and sha256s are on its page) into `songs.json` and publish as usual.
- Sending email: no provider is configured. Set `RESEND_API_KEY` and `EMAIL_FROM` (or add another sender in `email.ts`).
- Bot protection on sign-up: `lib/server/challenge.ts` and `components/account/ChallengeSlot.tsx` are the hooks for a challenge widget.
- Cleanup of abandoned uploads runs when the same user starts another upload; a scheduled sweep (and an R2 lifecycle rule on `submissions/`) would catch the rest.
- Removing an approved listing other than by rejecting it, banning uploaders, and deleting an account from settings.
