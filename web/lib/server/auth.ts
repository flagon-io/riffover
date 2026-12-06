import { betterAuth } from "better-auth";
import { removeAvatarByAdmin } from "./avatars";
import { drizzleAdapter } from "better-auth/adapters/drizzle";
import { APIError, createAuthMiddleware } from "better-auth/api";
import { twoFactor, username } from "better-auth/plugins";
import { isCountryCode, PASSWORD_HINT, PASSWORD_MAX, passwordOk, USERNAME_MAX, usernameOk } from "@/lib/account-rules";
import { awardNewAccountBadges } from "./badges";
import { verifyChallenge } from "./challenge";
import { getDb } from "./db";
import { linkDonationsToUser } from "./donations";
import { play, schema } from "./db/schema";
import { emailEnabled, sendEmail } from "./email";
import { env } from "./env";
import { getStorage } from "./storage";
import { and, eq, isNotNull } from "drizzle-orm";

/** Where Better Auth's endpoints live. Not under /api: on riffover.com that path redirects to the API host. */
export const authBasePath = "/auth";

function createAuth(db: Awaited<ReturnType<typeof getDb>>) {
  const canEmail = emailEnabled();
  return betterAuth({
    appName: "Riffover",
    basePath: authBasePath,
    baseURL: env.authUrl(),
    secret: env.authSecret(),
    trustedOrigins: env.trustedOrigins(),
    database: drizzleAdapter(db, { provider: "pg", schema }),
    emailAndPassword: {
      enabled: true,
      // The full rule (15+ characters, or 8+ with a number and a lowercase letter) is checked in hooks.before.
      minPasswordLength: 8,
      maxPasswordLength: PASSWORD_MAX,
      // Without an email provider, addresses stay unverified and sign-up carries on.
      requireEmailVerification: canEmail,
      revokeSessionsOnPasswordReset: true,
      sendResetPassword: canEmail
        ? async ({ user, url }) => {
            await sendEmail({
              to: user.email,
              subject: "Reset your Riffover password",
              text: `Someone asked to reset the password for your Riffover account.\n\nTo choose a new password, open this link within an hour:\n${url}\n\nIf it wasn't you, ignore this email; your password stays the same.`,
            });
          }
        : undefined,
    },
    emailVerification: canEmail
      ? {
          sendOnSignUp: true,
          sendOnSignIn: true,
          autoSignInAfterVerification: true,
          sendVerificationEmail: async ({ user, url }) => {
            await sendEmail({
              to: user.email,
              subject: "Confirm your email for Riffover",
              text: `Welcome to Riffover.\n\nConfirm this email address by opening this link within an hour:\n${url}\n\nIf you didn't make an account, ignore this email.`,
            });
          },
        }
      : undefined,
    user: {
      // Unverified addresses (all of them, while there's no email provider) change straight away; a verified
      // one gets a confirmation link at the new address first.
      changeEmail: { enabled: true, updateEmailWithoutVerification: true },
      // Settings → Account → Delete account. The password confirms it (no email round trip, so it works
      // without an email provider). Rows go by cascade; stored replays are removed first.
      deleteUser: {
        enabled: true,
        beforeDelete: async (user) => {
          await deleteStoredReplays(db, user.id);
          await removeAvatarByAdmin(user.id).catch(() => null); // the files go with the account
        },
      },
      additionalFields: {
        role: { type: "string", required: false, defaultValue: "user", input: false },
        /** ISO 3166-1 alpha-2, picked at sign-up. Required there (checked in hooks.before). */
        country: { type: "string", required: false, input: true },
        /** Product updates by email: off unless the user ticks the box. */
        marketingOptIn: { type: "boolean", required: false, defaultValue: false, input: true },
        /** When marketingOptIn last changed to true; null when opted out. */
        marketingOptInAt: { type: "date", required: false, input: false },
      },
    },
    databaseHooks: {
      user: {
        create: {
          before: async (data) => ({ data: { ...data, marketingOptInAt: data.marketingOptIn === true ? new Date() : null } }),
          after: async (created) => {
            await awardNewAccountBadges(created.id, created.createdAt).catch(logHookError("badges"));
            if (created.emailVerified) await linkDonationsToUser(created.id, created.email).catch(logHookError("donations"));
          },
        },
        update: {
          before: async (data) => ("marketingOptIn" in data ? { data: { ...data, marketingOptInAt: data.marketingOptIn === true ? new Date() : null } } : { data }),
          // A verified address (just verified, or a change confirmed at the new address) links the donations made
          // with it and earns SUPPORTER. Unverified addresses never link (lib/server/donations.ts).
          after: async (updated) => {
            if (updated.emailVerified) await linkDonationsToUser(updated.id, updated.email).catch(logHookError("donations"));
          },
        },
      },
    },
    hooks: {
      before: createAuthMiddleware(async (ctx) => {
        const body = (ctx.body ?? {}) as Record<string, unknown>;
        if (ctx.path === "/sign-up/email") {
          if (!(await verifyChallenge(ctx.request, body))) throw new APIError("FORBIDDEN", { message: "Couldn't confirm you're a person. Try again." });
          if (typeof body.password !== "string" || !passwordOk(body.password)) throw new APIError("BAD_REQUEST", { message: PASSWORD_HINT, code: "WEAK_PASSWORD" });
          if (typeof body.username !== "string" || !usernameOk(body.username)) throw new APIError("BAD_REQUEST", { message: "That username isn't allowed.", code: "INVALID_USERNAME" });
          if (!isCountryCode(body.country)) throw new APIError("BAD_REQUEST", { message: "Pick your country or region.", code: "INVALID_COUNTRY" });
          if (body.marketingOptIn !== undefined && typeof body.marketingOptIn !== "boolean") throw new APIError("BAD_REQUEST", { message: "Invalid email preference." });
        }
        if ((ctx.path === "/change-password" || ctx.path === "/reset-password") && (typeof body.newPassword !== "string" || !passwordOk(body.newPassword)))
          throw new APIError("BAD_REQUEST", { message: PASSWORD_HINT, code: "WEAK_PASSWORD" });
        if (ctx.path === "/update-user" && "country" in body && !isCountryCode(body.country)) throw new APIError("BAD_REQUEST", { message: "Pick your country or region." });
        // `image` is the avatar we re-encoded and serve (lib/server/avatars.ts), never an address from a client.
        if ((ctx.path === "/update-user" || ctx.path === "/sign-up/email") && "image" in body) throw new APIError("BAD_REQUEST", { message: "Change your avatar in Settings → Public profile." });
      }),
    },
    session: {
      expiresIn: 60 * 60 * 24 * 30,
      updateAge: 60 * 60 * 24,
    },
    rateLimit: {
      enabled: process.env.RIFFOVER_DISABLE_RATE_LIMIT !== "1",
      storage: "database",
      window: 60,
      max: 60,
      customRules: {
        "/sign-in/*": { window: 60, max: 5 },
        "/sign-up/*": { window: 60 * 10, max: 5 },
        "/two-factor/*": { window: 60, max: 5 },
        "/request-password-reset": { window: 60 * 10, max: 3 },
        "/send-verification-email": { window: 60 * 10, max: 3 },
        "/change-password": { window: 60, max: 5 },
        "/change-email": { window: 60 * 10, max: 5 },
        "/is-username-available": { window: 60, max: 30 },
        // Every page load reads the session (the nav avatar, the footer). Better Auth only resets a count after a
        // quiet window, so on 60s a reader who never paused a minute was refused after 60 pages and shown signed out.
        "/get-session": { window: 10, max: 60 },
      },
    },
    advanced: {
      cookiePrefix: "riffover",
      ipAddress: { ipAddressHeaders: ["x-vercel-forwarded-for", "x-forwarded-for"] },
    },
    plugins: [
      // Usernames are stored lowercased, so uniqueness ignores case; displayUsername keeps what was typed.
      username({
        minUsernameLength: 1,
        maxUsernameLength: USERNAME_MAX,
        usernameValidator: usernameOk,
        displayUsernameValidator: usernameOk,
      }),
      twoFactor({ issuer: "Riffover" }),
    ],
  });
}

/** After-hooks never fail the sign-up or verification they follow; a missed link is retried at the next one. */
const logHookError = (what: string) => (e: unknown) => console.error(`[auth] ${what} hook failed:`, e instanceof Error ? e.message : e);

/** A deleted account's replays leave storage with it. Best effort: a missing object isn't a reason to keep the account. */
async function deleteStoredReplays(db: Awaited<ReturnType<typeof getDb>>, userId: string) {
  const rows = await db.select({ key: play.replayKey }).from(play).where(and(eq(play.userId, userId), isNotNull(play.replayKey)));
  const storage = getStorage();
  await Promise.allSettled(rows.map((r) => (r.key ? storage.delete(r.key) : Promise.resolve())));
}

export type Auth = ReturnType<typeof createAuth>;
export type Session = Auth["$Infer"]["Session"];

const globalForAuth = globalThis as unknown as { riffoverAuth?: Promise<Auth> };

/** The Better Auth instance, made on first use (it needs the database and the secret, which builds don't have). */
export function getAuth(): Promise<Auth> {
  globalForAuth.riffoverAuth ??= getDb()
    .then(createAuth)
    .catch((e) => {
      globalForAuth.riffoverAuth = undefined;
      throw e;
    });
  return globalForAuth.riffoverAuth;
}

/** Tests: drop the cached instance after changing env vars. */
export function resetAuth() {
  globalForAuth.riffoverAuth = undefined;
}
