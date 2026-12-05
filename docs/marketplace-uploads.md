# Accounts and marketplace uploads (website)

The website (`web/`) has accounts and a community marketplace: signed-in players upload a song package with its attribution, an admin reviews it, and approved packages are listed at `/marketplace`. The game client doesn't read these listings yet.

## Pieces

| Where | What |
| --- | --- |
| `web/lib/server/auth.ts` | Better Auth: email + password, usernames, two-factor (TOTP + backup codes), database rate limiting. Endpoints at `/auth/*` (not `/api`, which redirects to the API host). |
| `web/lib/account-rules.ts` | Password, username and country rules, shared by the forms and the server |
| `web/lib/server/db/` | Drizzle schema; migrations in `web/drizzle/` |
| `web/lib/server/storage.ts` | S3-compatible storage (R2) with presigned URLs; a filesystem driver for development |
| `web/lib/server/email.ts` | Pluggable email sender: Resend, the dev console, or none |
| `web/lib/marketplace/` | What a package is (`package.ts`) and the byte-level checks (`validate.ts`) |
| `web/lib/server/submissions.ts` | Upload, finalize, list and review |

Pages: `/sign-up`, `/sign-in`, `/sign-in/two-factor`, `/forgot-password`, `/reset-password`, `/account`, `/marketplace`, `/marketplace/upload`, `/marketplace/<id>`, `/admin/review`, `/content-policy`, `/terms` and `/privacy` (both drafts pending legal review).

## Upload flow

1. `POST /uploads` (signed in, same origin, rate limited) with the attribution and the file list (role, name, size). The server validates them, records a submission as `uploading`, and answers with one presigned PUT URL per file, signed for that key, size and content type and valid for 10 minutes. Storage credentials never leave the server.
2. The browser PUTs each file straight to the bucket.
3. `POST /uploads/<id>/finalize`: the server reads every file back, checks its size, type and contents (MIDI parses with notes in the Frets on Fire layout, or the chart JSON matches `docs/chart-format.md`; audio is a single Ogg Vorbis stream with valid page checksums; covers are real PNG/JPEG; text files are UTF-8), records each sha256, and moves the submission to `pending`. Any failure deletes the whole upload.
4. An admin approves or rejects (with a reason the uploader sees) at `/admin/review`. Admin tools need the `admin` role and two-factor auth turned on.
5. Approved packages show on `/marketplace` with full credits. Downloads go through `/marketplace/<id>/files/<role>`, which redirects to a presigned GET URL valid for 5 minutes. Pending and rejected files are visible only to their uploader and admins.

Audio is only accepted under CC0, CC BY, CC BY-SA or MIT, with a license file and a checkbox confirming the uploader may share it under that license. "Chart only, no audio" uploads can't include audio.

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

- Publishing approved songs into the game's `catalog/v1/catalog.json`. The catalog is built by `tools/catalog/publish.py` from `songs.json`, which would overwrite entries a website action added, and its files live in another bucket. A reviewer can copy an approved package (files and sha256s are on its page) into `songs.json` and publish as usual.
- Sending email: no provider is configured. Set `RESEND_API_KEY` and `EMAIL_FROM` (or add another sender in `email.ts`).
- Bot protection on sign-up: `lib/server/challenge.ts` and `components/account/ChallengeSlot.tsx` are the hooks for a challenge widget.
- Cleanup of abandoned uploads runs when the same user starts another upload; a scheduled sweep (and an R2 lifecycle rule on `submissions/`) would catch the rest.
- Removing an approved listing other than by rejecting it, banning uploaders, and deleting an account from settings.
