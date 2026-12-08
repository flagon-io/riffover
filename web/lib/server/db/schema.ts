import { sql } from "drizzle-orm";
import { bigint, boolean, check, index, integer, jsonb, pgSequence, pgTable, primaryKey, real, smallint, text, timestamp, uniqueIndex, uuid } from "drizzle-orm/pg-core";

/*
 * Tables for accounts (Better Auth core + username, two-factor and database rate limiting) and the
 * Explore's community uploads. TypeScript keys are the field names Better Auth uses; the columns are
 * snake_case. After changing this file: `npm run db:generate` writes a migration into ./drizzle.
 */

export const user = pgTable("user", {
  id: text("id").primaryKey(),
  name: text("name").notNull(),
  email: text("email").notNull().unique(),
  emailVerified: boolean("email_verified").notNull().default(false),
  image: text("image"),
  createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
  updatedAt: timestamp("updated_at", { withTimezone: true }).notNull().defaultNow(),
  // username plugin: `username` is the normalized (lowercase) handle, `displayUsername` as typed.
  username: text("username").unique(),
  displayUsername: text("display_username"),
  // twoFactor plugin
  twoFactorEnabled: boolean("two_factor_enabled").default(false),
  // "user" or "admin". Only ever set by hand (scripts/grant-admin.ts); Better Auth never accepts it as input.
  role: text("role").notNull().default("user"),
  /** ISO 3166-1 alpha-2 country or region, chosen at sign-up. */
  country: text("country"),
  /** Opted in to occasional product updates by email, and when (null when opted out). */
  marketingOptIn: boolean("marketing_opt_in").notNull().default(false),
  marketingOptInAt: timestamp("marketing_opt_in_at", { withTimezone: true }),
  // Player profile (riffover.com/u/<username>). Managed by lib/server/profiles.ts, not Better Auth.
  /** A line or two about the player, shown on their profile. */
  bio: text("bio"),
  /** "guitar", "drums", … (an open-ended part id), or null. */
  mainInstrument: text("main_instrument"),
  /** Public by default. Private hides everything on the profile but the name, and keeps scores off public leaderboards. */
  profilePublic: boolean("profile_public").notNull().default(true),
  // Avatars (lib/server/avatars.ts). `image` above holds the one to show: "/avatars/<id>", from these, or null.
  /** The uploaded avatar's content id, or null. */
  avatarId: text("avatar_id"),
  /** Show the email's Gravatar when there's no upload. On by default. */
  useGravatar: boolean("use_gravatar").notNull().default(true),
  /** Our cached copy of the Gravatar (content id), or null when there's none. */
  gravatarId: text("gravatar_id"),
  /** When we last asked Gravatar. */
  gravatarCheckedAt: timestamp("gravatar_checked_at", { withTimezone: true }),
});

/** Old usernames, so /u/<old name> keeps pointing at the player for a while after a rename. */
export const usernameRedirect = pgTable(
  "username_redirect",
  {
    oldUsername: text("old_username").primaryKey(),
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [index("username_redirect_user_id_idx").on(t.userId)],
);

export const session = pgTable(
  "session",
  {
    id: text("id").primaryKey(),
    expiresAt: timestamp("expires_at", { withTimezone: true }).notNull(),
    token: text("token").notNull().unique(),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    updatedAt: timestamp("updated_at", { withTimezone: true }).notNull().defaultNow(),
    ipAddress: text("ip_address"),
    userAgent: text("user_agent"),
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
  },
  (t) => [index("session_user_id_idx").on(t.userId)],
);

export const account = pgTable(
  "account",
  {
    id: text("id").primaryKey(),
    accountId: text("account_id").notNull(),
    providerId: text("provider_id").notNull(),
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    accessToken: text("access_token"),
    refreshToken: text("refresh_token"),
    idToken: text("id_token"),
    accessTokenExpiresAt: timestamp("access_token_expires_at", { withTimezone: true }),
    refreshTokenExpiresAt: timestamp("refresh_token_expires_at", { withTimezone: true }),
    scope: text("scope"),
    password: text("password"),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    updatedAt: timestamp("updated_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [index("account_user_id_idx").on(t.userId)],
);

export const verification = pgTable(
  "verification",
  {
    id: text("id").primaryKey(),
    identifier: text("identifier").notNull(),
    value: text("value").notNull(),
    expiresAt: timestamp("expires_at", { withTimezone: true }).notNull(),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    updatedAt: timestamp("updated_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [index("verification_identifier_idx").on(t.identifier)],
);

export const twoFactor = pgTable(
  "two_factor",
  {
    id: text("id").primaryKey(),
    secret: text("secret").notNull(),
    backupCodes: text("backup_codes").notNull(),
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    verified: boolean("verified").default(true),
    failedVerificationCount: integer("failed_verification_count").default(0),
    lockedUntil: timestamp("locked_until", { withTimezone: true }),
  },
  (t) => [index("two_factor_secret_idx").on(t.secret), index("two_factor_user_id_idx").on(t.userId)],
);

/** Better Auth's rate limiter (storage: "database"), shared by lib/server/rate-limit.ts with an "upload:" key prefix. */
export const rateLimit = pgTable("rate_limit", {
  id: text("id").primaryKey(),
  key: text("key").notNull().unique(),
  count: integer("count").notNull(),
  lastRequest: bigint("last_request", { mode: "number" }).notNull(),
});

/**
 * A song package someone uploaded to Explore.
 * uploading → (finalize checks every file) → pending → approved | rejected.
 * Nothing is public until an admin approves it.
 */
export const submission = pgTable(
  "submission",
  {
    id: text("id").primaryKey(),
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    status: text("status", { enum: ["uploading", "pending", "approved", "rejected"] }).notNull().default("uploading"),
    title: text("title").notNull(),
    artist: text("artist").notNull(),
    chartAuthor: text("chart_author").notNull(),
    licenseId: text("license_id").notNull(),
    credit: text("credit").notNull(),
    sourceUrl: text("source_url"),
    /** The uploader confirmed they made the chart or may share it. */
    rightsConfirmed: boolean("rights_confirmed").notNull().default(false),
    /** The uploader confirmed they may share the audio under the chosen license. Required whenever audio is included. */
    audioRightsConfirmed: boolean("audio_rights_confirmed").notNull().default(false),
    /** The uploader confirmed the license they picked is accurate. */
    licenseConfirmed: boolean("license_confirmed").notNull().default(false),
    /** The uploader acknowledged that infringing uploads are removed and repeat infringers lose upload access. */
    infringementAcknowledged: boolean("infringement_acknowledged").notNull().default(false),
    /** How the chart was made: "authored" (by hand) or "generated" (by Riffover's LEARN). */
    chartOrigin: text("chart_origin", { enum: ["authored", "generated"] }).notNull().default("authored"),
    durationSec: real("duration_sec"),
    /*
     * Charts published from the game's STUDIO (lib/server/published-charts.ts): one listing per player and song,
     * which each new PUBLISH updates in place. All null for uploads from the website.
     */
    /** The game's track key ("artist|title|seconds") of the song the chart is for. */
    trackKey: text("track_key"),
    /** The publisher's own version number of the chart (STUDIO → VERSIONS), and that version's fingerprint as the game computes it. */
    chartVersion: integer("chart_version"),
    chartSha256: text("chart_sha256"),
    /** How that version was made: "take" (RECORD), "edit" (the chart editor) or "hand-made". */
    chartHow: text("chart_how"),
    /** Goes up by one each time the chart is replaced; each revision's files are stored under their own keys. */
    revision: integer("revision").notNull().default(1),
    rejectReason: text("reject_reason"),
    reviewedBy: text("reviewed_by").references(() => user.id, { onDelete: "set null" }),
    reviewedAt: timestamp("reviewed_at", { withTimezone: true }),
    submittedAt: timestamp("submitted_at", { withTimezone: true }),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    updatedAt: timestamp("updated_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [index("submission_status_idx").on(t.status), index("submission_user_id_idx").on(t.userId), uniqueIndex("submission_user_track_idx").on(t.userId, t.trackKey)],
);

/** One file of a submission. `sha256` is filled in by the server once it has checked the stored bytes. */
export const submissionFile = pgTable(
  "submission_file",
  {
    id: text("id").primaryKey(),
    submissionId: text("submission_id")
      .notNull()
      .references(() => submission.id, { onDelete: "cascade" }),
    role: text("role").notNull(),
    filename: text("filename").notNull(),
    storageKey: text("storage_key").notNull(),
    contentType: text("content_type").notNull(),
    size: integer("size").notNull(),
    sha256: text("sha256"),
  },
  (t) => [uniqueIndex("submission_file_role_idx").on(t.submissionId, t.role)],
);

/*
 * Signing in from the game: the OAuth 2.0 device authorization flow (RFC 8628). See lib/server/devices.ts and
 * docs/accounts-and-scores.md. Linked identities (email today, Steam later) are Better Auth's `account` rows:
 * one user, many (provider_id, account_id) pairs, so adding Steam is a new provider, not a migration.
 */

/** A pending sign-in from a device: the code the player types (or scans) at riffover.com/link. Ten minutes, one use. */
export const deviceAuthorization = pgTable(
  "device_authorization",
  {
    id: text("id").primaryKey(),
    /** SHA-256 of the device_code the game polls with (the code itself is never stored). */
    deviceCodeHash: text("device_code_hash").notNull().unique(),
    /** What the player types: 8 letters from an unambiguous alphabet, stored without the dash. */
    userCode: text("user_code").notNull().unique(),
    /** "Riffover on DESKTOP-1234", as the game describes itself; shown on the approve page. */
    deviceName: text("device_name").notNull(),
    /** "windows", "macos", "linux" or "steam". */
    platform: text("platform").notNull(),
    status: text("status", { enum: ["pending", "approved", "denied", "consumed"] }).notNull().default("pending"),
    userId: text("user_id").references(() => user.id, { onDelete: "cascade" }),
    expiresAt: timestamp("expires_at", { withTimezone: true }).notNull(),
    intervalSec: integer("interval_sec").notNull().default(5),
    lastPolledAt: timestamp("last_polled_at", { withTimezone: true }),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [index("device_authorization_expires_idx").on(t.expiresAt)],
);

/**
 * A signed-in device (the game on one computer, later a Steam install): its own short-lived access token and
 * a refresh token that rotates on every use. Presenting an old refresh token again revokes the session (it was
 * copied). Listed at /settings/devices, where any one can be signed out.
 */
export const deviceSession = pgTable(
  "device_session",
  {
    id: text("id").primaryKey(),
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    name: text("name").notNull(),
    platform: text("platform").notNull(),
    /** "device" (signed in with a code) or "steam" (a Steam session ticket, later). */
    kind: text("kind").notNull().default("device"),
    /** What the tokens may do: DEVICE_SCOPE (lib/server/devices.ts), brought up to date whenever the tokens are refreshed. */
    scope: text("scope").notNull(),
    refreshHash: text("refresh_hash").notNull(),
    accessHash: text("access_hash").notNull(),
    accessExpiresAt: timestamp("access_expires_at", { withTimezone: true }).notNull(),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    lastUsedAt: timestamp("last_used_at", { withTimezone: true }).notNull().defaultNow(),
    /** "Berlin, DE": from the hosting platform's request headers when it sends them; never looked up. */
    lastLocation: text("last_location"),
    revokedAt: timestamp("revoked_at", { withTimezone: true }),
    /** "signed-out", "signed-out-remotely", "refresh-reuse" or "password-changed". */
    revokedReason: text("revoked_reason"),
  },
  (t) => [index("device_session_user_id_idx").on(t.userId)],
);

/*
 * Verified scores. The server re-judges every uploaded replay (lib/scores) and stores only what it computed.
 * Difficulty and instrument are open-ended text ids ("expert_plus" included), never enums.
 */

/** A chart part the server has seen, by fingerprint: the canonical judge chart (lib/scores/chart.ts), stored once. */
export const chart = pgTable("chart", {
  fingerprint: text("fingerprint").primaryKey(),
  instrument: text("instrument").notNull(),
  difficulty: text("difficulty").notNull(),
  canonical: text("canonical").notNull(),
  noteCount: integer("note_count").notNull(),
  createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
});

/**
 * Chart parts with leaderboards: catalog songs and approved Explore uploads, by fingerprint. Rows come from
 * lib/scores/ranked-charts.json (made from the published charts by tools/fingerprints) or an admin.
 */
export const rankedChart = pgTable(
  "ranked_chart",
  {
    fingerprint: text("fingerprint").primaryKey(),
    /** "official:<catalog id>" or "community:<listing id>", as Explore ids songs. */
    songRef: text("song_ref").notNull(),
    title: text("title").notNull(),
    artist: text("artist").notNull(),
    instrument: text("instrument").notNull(),
    difficulty: text("difficulty").notNull(),
    addedBy: text("added_by").notNull(),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [index("ranked_chart_song_idx").on(t.songRef)],
);

/** One verified play. */
export const play = pgTable(
  "play",
  {
    id: text("id").primaryKey(),
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    /** The replay's own id (made by the game), so uploading it twice keeps one play. */
    replayId: text("replay_id").notNull(),
    fingerprint: text("fingerprint")
      .notNull()
      .references(() => chart.fingerprint),
    instrument: text("instrument").notNull(),
    difficulty: text("difficulty").notNull(),
    /** As the game named it (ranked charts show the catalog's or listing's name instead). */
    songTitle: text("song_title").notNull(),
    songArtist: text("song_artist").notNull(),
    /** "official:<id>", "community:<id>", "imported" or "learned", as the game said. */
    songSource: text("song_source").notNull(),
    score: integer("score").notNull(),
    accuracy: real("accuracy").notNull(),
    hits: integer("hits").notNull(),
    misses: integer("misses").notNull(),
    perfects: integer("perfects").notNull(),
    overstrums: integer("overstrums").notNull(),
    maxStreak: integer("max_streak").notNull(),
    playable: integer("playable").notNull(),
    notes: integer("notes").notNull(),
    fullCombo: boolean("full_combo").notNull(),
    surgeActivations: integer("surge_activations").notNull(),
    /** Taps that hit nothing (tap mode and drums); strum mode's extras are overstrums. */
    ghostInputs: integer("ghost_inputs").notNull().default(0),
    /** Played to the end of the chart (not failed or quit). */
    completed: boolean("completed").notNull(),
    durationMs: integer("duration_ms").notNull(),
    leniency: text("leniency").notNull(),
    /** The controller: "guitar", "drums", "gamepad", "keyboard" or "mixed" (changed during the song). */
    device: text("device").notNull(),
    tapMode: boolean("tap_mode").notNull(),
    noFail: boolean("no_fail").notNull(),
    game: text("game").notNull(),
    /** Eligible for its chart's leaderboard: a ranked chart, completed from the first note, standard or strict timing, strummed. */
    ranked: boolean("ranked").notNull(),
    /** "ok", "flagged" (held for review: off public boards), "approved" (reviewed, fine) or "removed" (reviewed, not fine). */
    status: text("status", { enum: ["ok", "flagged", "approved", "removed"] }).notNull().default("ok"),
    flags: text("flags").array().notNull(),
    /** Timing statistics from the plausibility checks. */
    stats: jsonb("stats").notNull(),
    /** What the game itself showed: diagnostics only, never used. */
    claimed: jsonb("claimed"),
    /** Storage key of the replay, kept for personal bests and flagged or reported plays. */
    replayKey: text("replay_key"),
    playedAt: timestamp("played_at", { withTimezone: true }).notNull(),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    reviewedBy: text("reviewed_by").references(() => user.id, { onDelete: "set null" }),
    reviewedAt: timestamp("reviewed_at", { withTimezone: true }),
  },
  (t) => [
    uniqueIndex("play_user_replay_idx").on(t.userId, t.replayId),
    index("play_board_idx").on(t.fingerprint, t.score),
    index("play_user_played_idx").on(t.userId, t.playedAt),
    index("play_status_idx").on(t.status),
  ],
);

/** Someone thinks a score isn't real. Reported plays keep their replay and show up for review. */
export const scoreReport = pgTable(
  "score_report",
  {
    id: text("id").primaryKey(),
    playId: text("play_id")
      .notNull()
      .references(() => play.id, { onDelete: "cascade" }),
    reporterId: text("reporter_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    reason: text("reason").notNull(),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    resolvedAt: timestamp("resolved_at", { withTimezone: true }),
  },
  (t) => [uniqueIndex("score_report_once_idx").on(t.playId, t.reporterId)],
);

/** Following is one way; two people who follow each other are friends. */
export const follow = pgTable(
  "follow",
  {
    followerId: text("follower_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    followeeId: text("followee_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [primaryKey({ columns: [t.followerId, t.followeeId] }), index("follow_followee_idx").on(t.followeeId)],
);

/** A player reported someone's avatar; an admin keeps or removes it (/admin/scores). */
export const avatarReport = pgTable(
  "avatar_report",
  {
    id: text("id").primaryKey(),
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    reporterId: text("reporter_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    /** The avatar reported (it may have changed since). */
    avatarId: text("avatar_id"),
    reason: text("reason").notNull(),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    resolvedAt: timestamp("resolved_at", { withTimezone: true }),
  },
  (t) => [uniqueIndex("avatar_report_once").on(t.userId, t.reporterId, t.avatarId)],
);

/**
 * A player's 👍 (1) or 👎 (-1) on an Explore listing of Riffover's own source ("official:<id>" or
 * "community:<id>"), allowed once they've finished a run of it. One per player and listing; voting again
 * replaces it.
 */
export const chartVote = pgTable(
  "chart_vote",
  {
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    /** The listing's key in Explore's index ("official:<id>", "community:<id>"), as play.song_source names it. */
    songRef: text("song_ref").notNull(),
    vote: smallint("vote").notNull(),
    /** The chart of the voter's latest completed play of it, when they voted (for per-version ratings later). */
    fingerprint: text("fingerprint"),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    updatedAt: timestamp("updated_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [primaryKey({ columns: [t.userId, t.songRef] }), index("chart_vote_song_idx").on(t.songRef), check("chart_vote_vote_check", sql`${t.vote} in (-1, 1)`)],
);

/*
 * Favorites and songlists (lib/server/songlists.ts). The game keeps them on the player's computer and syncs
 * them through POST /me/songlists/sync: last write wins by the client's own `updated_at`, deletes are
 * tombstones, and every write takes the next `rev` from one sequence shared by both tables, so a client asks
 * for "everything after rev N" across lists and songs at once.
 */
export const songlistRev = pgSequence("songlist_rev");

/** A player's list: "favorites" (one per player, never deleted) or one they made, with a client-made id. */
export const songlist = pgTable(
  "songlist",
  {
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    /** "favorites", or the client's own id (/^[a-z0-9-]{1,64}$/). */
    id: text("id").notNull(),
    name: text("name").notNull(),
    /** "favorites" or "list". */
    kind: text("kind").notNull().default("list"),
    /** The client's logical time of the last change (last write wins), or the server's for website edits. */
    updatedAt: timestamp("updated_at", { withTimezone: true }).notNull(),
    /** A tombstone: deleted lists stay as rows so the delete reaches every device. */
    deleted: boolean("deleted").notNull().default(false),
    /** Server write order, from songlist_rev. */
    rev: bigint("rev", { mode: "number" })
      .notNull()
      .default(sql`nextval('songlist_rev')`),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [primaryKey({ columns: [t.userId, t.id] }), index("songlist_user_rev_idx").on(t.userId, t.rev)],
);

/** A song on a list, by the game's track key, with its title and artist for display. */
export const songlistItem = pgTable(
  "songlist_item",
  {
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    listId: text("list_id").notNull(),
    /** The game's TrackKey ("artist|title|seconds"). */
    songKey: text("song_key").notNull(),
    title: text("title").notNull(),
    artist: text("artist").notNull(),
    addedAt: timestamp("added_at", { withTimezone: true }).notNull(),
    updatedAt: timestamp("updated_at", { withTimezone: true }).notNull(),
    deleted: boolean("deleted").notNull().default(false),
    rev: bigint("rev", { mode: "number" })
      .notNull()
      .default(sql`nextval('songlist_rev')`),
  },
  (t) => [primaryKey({ columns: [t.userId, t.listId, t.songKey] }), index("songlist_item_user_rev_idx").on(t.userId, t.rev)],
);

/*
 * Badges (lib/badges.ts is the catalogue; lib/server/badges.ts awards them). One row per player and badge,
 * awarded once and kept: `source` says what earned it ("donation", "account", "explore") and `ref` points at
 * the record behind it (a donation id, a submission id) when there is one.
 */
export const userBadge = pgTable(
  "user_badge",
  {
    userId: text("user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    /** A badge id from lib/badges.ts, e.g. "supporter". */
    badgeId: text("badge_id").notNull(),
    awardedAt: timestamp("awarded_at", { withTimezone: true }).notNull().defaultNow(),
    source: text("source").notNull(),
    ref: text("ref"),
  },
  (t) => [primaryKey({ columns: [t.userId, t.badgeId] })],
);

/*
 * Completed support payments from Stripe Checkout (lib/server/donations.ts), recorded from the webhook and the
 * thank-you page, once each by the checkout session id. `email` is the address Stripe collected, lowercased, so
 * a donation made signed out links to the account that later verifies that address. Never shown publicly.
 */
export const donation = pgTable(
  "donation",
  {
    id: text("id").primaryKey(),
    stripeSessionId: text("stripe_session_id").notNull().unique(),
    /** In the currency's smallest unit (cents), before any tax Stripe added. */
    amount: integer("amount").notNull(),
    currency: text("currency").notNull(),
    email: text("email"),
    /** The account it's linked to: the one signed in at checkout, or the one that verified `email`. */
    userId: text("user_id").references(() => user.id, { onDelete: "set null" }),
    linkedAt: timestamp("linked_at", { withTimezone: true }),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [index("donation_user_id_idx").on(t.userId), index("donation_email_idx").on(t.email)],
);

/**
 * A player's shared songs (lib/server/shares.ts): the song server they run reaches friends through the rooms
 * relay at <RIFFOVER_SHARES_URL>/<code>. One per player, made the first time it's asked for. `code` is what
 * friends type in EXPLORE (8 characters, no 0/O/1/I/L); a new one retires the old. `followers`: people who
 * follow the player see it without typing the code.
 */
export const songShare = pgTable("song_share", {
  userId: text("user_id")
    .primaryKey()
    .references(() => user.id, { onDelete: "cascade" }),
  code: text("code").notNull().unique(),
  /** What friends see the source as, 1 to 40 characters. */
  name: text("name").notNull(),
  followers: boolean("followers").notNull().default(true),
  createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
  updatedAt: timestamp("updated_at", { withTimezone: true }).notNull().defaultNow(),
});

/**
 * Who's online, for friends (lib/server/presence.ts): the game says what the player is doing about once a minute
 * while it runs. Online means seen in the last few minutes and not signed off; friends see it, nobody else.
 */
export const presence = pgTable("presence", {
  userId: text("user_id")
    .primaryKey()
    .references(() => user.id, { onDelete: "cascade" }),
  /** "menu", "playing" or "room"; "offline" once the game says it's closing. */
  activity: text("activity").notNull(),
  /** The online room they're in, when it has a free place: friends can join it. */
  roomCode: text("room_code"),
  seenAt: timestamp("seen_at", { withTimezone: true }).notNull().defaultNow(),
});

/**
 * A friend's invite into their online room (lib/server/invites.ts): the recipient's game shows it for 10 minutes.
 * One live invite per sender and recipient; a new one replaces the old.
 */
export const roomInvite = pgTable(
  "room_invite",
  {
    id: uuid("id").primaryKey().defaultRandom(),
    fromUserId: text("from_user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    toUserId: text("to_user_id")
      .notNull()
      .references(() => user.id, { onDelete: "cascade" }),
    roomCode: text("room_code").notNull(),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    expiresAt: timestamp("expires_at", { withTimezone: true }).notNull(),
    /** The recipient accepted or dismissed it: no longer listed. */
    dismissedAt: timestamp("dismissed_at", { withTimezone: true }),
  },
  (t) => [uniqueIndex("room_invite_from_to_idx").on(t.fromUserId, t.toUserId), index("room_invite_to_idx").on(t.toUserId)],
);

export const schema = {
  user,
  session,
  account,
  verification,
  twoFactor,
  rateLimit,
  submission,
  submissionFile,
  usernameRedirect,
  deviceAuthorization,
  deviceSession,
  chart,
  rankedChart,
  play,
  scoreReport,
  follow,
  avatarReport,
  chartVote,
  songlist,
  songlistItem,
  userBadge,
  donation,
  songShare,
  presence,
  roomInvite,
};
