import { bigint, boolean, index, integer, pgTable, real, text, timestamp, uniqueIndex } from "drizzle-orm/pg-core";

/*
 * Tables for accounts (Better Auth core + username, two-factor and database rate limiting) and the
 * Discover's community uploads. TypeScript keys are the field names Better Auth uses; the columns are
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
});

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
 * A song package someone uploaded to Discover.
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
    rejectReason: text("reject_reason"),
    reviewedBy: text("reviewed_by").references(() => user.id, { onDelete: "set null" }),
    reviewedAt: timestamp("reviewed_at", { withTimezone: true }),
    submittedAt: timestamp("submitted_at", { withTimezone: true }),
    createdAt: timestamp("created_at", { withTimezone: true }).notNull().defaultNow(),
    updatedAt: timestamp("updated_at", { withTimezone: true }).notNull().defaultNow(),
  },
  (t) => [index("submission_status_idx").on(t.status), index("submission_user_id_idx").on(t.userId)],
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

export const schema = { user, session, account, verification, twoFactor, rateLimit, submission, submissionFile };
