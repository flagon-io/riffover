import { createHash, randomBytes, randomUUID, timingSafeEqual } from "node:crypto";
import { and, desc, eq, isNull, lt, ne } from "drizzle-orm";
import { getDb } from "./db";
import { deviceAuthorization, deviceSession, user } from "./db/schema";
import { env } from "./env";

/**
 * Signing in from the game with the OAuth 2.0 device authorization flow (RFC 8628), shown two ways at once:
 * the game opens riffover.com/link?code=XXXX-XXXX in the default browser, and shows the same code, the URL
 * and a QR code for a phone. The player approves while signed in on the website; the game polls and finishes
 * by itself. No localhost redirect (firewall prompts) and no riffover:// return (other apps can claim a scheme).
 *
 * Each approval makes a device session with its own tokens, scoped to what the game needs:
 * - access tokens last an hour; refresh tokens rotate on every use, and presenting an old one again revokes
 *   the session (someone copied it);
 * - sessions are listed at /settings/devices, where any one (or all but this browser) can be signed out.
 *
 * Better Auth's device-authorization plugin was considered: it hands the device a full website session token
 * (it could change the password), with no refresh rotation, reuse detection or device names, so this is ours.
 * Tokens are only ever stored as SHA-256 hashes.
 */

/** What a game session's tokens may do. Refreshing a session's tokens brings it up to date, so a scope added here reaches signed-in games within the hour. */
export const DEVICE_SCOPE = "scores:write profile:read friends:read library:write charts:write";
const CODE_TTL_SEC = 10 * 60;
const POLL_INTERVAL_SEC = 5;
const ACCESS_TTL_SEC = 60 * 60;
/** A device unused this long has to sign in again. */
const IDLE_LIMIT_SEC = 90 * 24 * 60 * 60;
/** No vowels (no words), no look-alikes (0/O, 1/I/L). */
const USER_CODE_ALPHABET = "BCDFGHJKMNPQRSTVWXZ";

export const DEVICE_CODE_GRANT = "urn:ietf:params:oauth:grant-type:device_code";

const sha256 = (s: string) => createHash("sha256").update(s, "utf8").digest("hex");

function sameHash(a: string, b: string) {
  const x = Buffer.from(a, "hex");
  const y = Buffer.from(b, "hex");
  return x.length === y.length && timingSafeEqual(x, y);
}

function userCode() {
  const bytes = randomBytes(8);
  return [...bytes].map((b) => USER_CODE_ALPHABET[b % USER_CODE_ALPHABET.length]).join("");
}

/** "BCDF-GHJK" for people; stored and compared without the dash, case-insensitively. */
export const formatUserCode = (code: string) => `${code.slice(0, 4)}-${code.slice(4)}`;
export const normalizeUserCode = (input: string) => input.toUpperCase().replace(/[^A-Z]/g, "");

/** The website's own origin (where /link lives), even when the request came in on api.riffover.com. */
export function siteOrigin(request: Request) {
  const configured = env.authUrl();
  if (configured) return new URL(configured).origin;
  const url = new URL(request.url);
  const host = (request.headers.get("x-forwarded-host") ?? request.headers.get("host") ?? url.host).replace(/^api\./, "");
  const proto = request.headers.get("x-forwarded-proto") ?? url.protocol.replace(":", "");
  return `${proto}://${host}`;
}

/** "Berlin, DE" from Vercel's request headers, when it sends them. Nothing is looked up anywhere. */
export function approximateLocation(request: Request): string | null {
  const city = request.headers.get("x-vercel-ip-city");
  const country = request.headers.get("x-vercel-ip-country");
  if (!country) return null;
  const name = city ? decodeURIComponent(city) : null;
  return name ? `${name}, ${country}` : country;
}

const PLATFORMS = new Set(["windows", "macos", "linux", "steam"]);

export type StartedAuthorization = {
  device_code: string;
  user_code: string;
  verification_uri: string;
  verification_uri_complete: string;
  expires_in: number;
  interval: number;
};

export async function startAuthorization(request: Request, body: { device_name?: unknown; platform?: unknown }): Promise<StartedAuthorization | { error: Record<string, string[]> }> {
  const errors: Record<string, string[]> = {};
  const name = typeof body.device_name === "string" ? body.device_name.trim().replace(/[\u0000-\u001f]/g, "") : "";
  if (!name || name.length > 80) errors.device_name = ["must be 1 to 80 characters"];
  const platform = typeof body.platform === "string" ? body.platform : "";
  if (!PLATFORMS.has(platform)) errors.platform = ["must be windows, macos, linux or steam"];
  if (Object.keys(errors).length) return { error: errors };

  const db = await getDb();
  // Expired codes are useless; sweep a few whenever a new one is made.
  await db.delete(deviceAuthorization).where(lt(deviceAuthorization.expiresAt, new Date(Date.now() - 60 * 60 * 1000)));
  const deviceCode = randomBytes(32).toString("base64url");
  let code = userCode();
  for (let attempt = 0; attempt < 5; attempt++) {
    try {
      await db.insert(deviceAuthorization).values({
        id: randomUUID(),
        deviceCodeHash: sha256(deviceCode),
        userCode: code,
        deviceName: name,
        platform,
        expiresAt: new Date(Date.now() + CODE_TTL_SEC * 1000),
        intervalSec: POLL_INTERVAL_SEC,
      });
      break;
    } catch (e) {
      if (attempt === 4) throw e;
      code = userCode();
    }
  }
  const origin = siteOrigin(request);
  return {
    device_code: deviceCode,
    user_code: formatUserCode(code),
    verification_uri: `${origin}/link`,
    verification_uri_complete: `${origin}/link?code=${formatUserCode(code)}`,
    expires_in: CODE_TTL_SEC,
    interval: POLL_INTERVAL_SEC,
  };
}

export type PendingAuthorization = { id: string; userCode: string; deviceName: string; platform: string; expiresAt: Date };

/** A code that can still be approved, for the /link page. */
export async function findPending(input: string): Promise<PendingAuthorization | null> {
  const code = normalizeUserCode(input);
  if (code.length !== 8) return null;
  const db = await getDb();
  const [row] = await db.select().from(deviceAuthorization).where(eq(deviceAuthorization.userCode, code)).limit(1);
  if (!row || row.status !== "pending" || row.expiresAt.getTime() < Date.now()) return null;
  return { id: row.id, userCode: formatUserCode(row.userCode), deviceName: row.deviceName, platform: row.platform, expiresAt: row.expiresAt };
}

/** The signed-in player approved (or turned down) the device. Only a pending, unexpired code changes. */
export async function decide(userId: string, input: string, approve: boolean): Promise<boolean> {
  const pending = await findPending(input);
  if (!pending) return false;
  const db = await getDb();
  const updated = await db
    .update(deviceAuthorization)
    .set(approve ? { status: "approved", userId } : { status: "denied" })
    .where(and(eq(deviceAuthorization.id, pending.id), eq(deviceAuthorization.status, "pending")))
    .returning({ id: deviceAuthorization.id });
  return updated.length === 1;
}

export type Tokens = { access_token: string; refresh_token: string; token_type: "Bearer"; expires_in: number; scope: string };
export type TokenError = { error: "authorization_pending" | "slow_down" | "access_denied" | "expired_token" | "invalid_grant"; message: string };

function issue(sessionId: string) {
  const access = `rva_${sessionId.replace(/-/g, "")}_${randomBytes(32).toString("base64url")}`;
  const refresh = `rvr_${sessionId.replace(/-/g, "")}_${randomBytes(32).toString("base64url")}`;
  return { access, refresh, accessHash: sha256(access), refreshHash: sha256(refresh), accessExpiresAt: new Date(Date.now() + ACCESS_TTL_SEC * 1000) };
}

const tokens = (t: ReturnType<typeof issue>): Tokens => ({ access_token: t.access, refresh_token: t.refresh, token_type: "Bearer", expires_in: ACCESS_TTL_SEC, scope: DEVICE_SCOPE });

/** The game's poll: pending, too fast, turned down, expired, or the device's first tokens (once). */
export async function exchangeDeviceCode(request: Request, deviceCode: string): Promise<Tokens | TokenError> {
  const db = await getDb();
  const [row] = await db.select().from(deviceAuthorization).where(eq(deviceAuthorization.deviceCodeHash, sha256(deviceCode))).limit(1);
  if (!row || row.status === "consumed") return { error: "invalid_grant", message: "That device code isn't valid (it may have been used already)." };
  if (row.expiresAt.getTime() < Date.now()) return { error: "expired_token", message: "The code expired. Start signing in again." };
  if (row.status === "denied") return { error: "access_denied", message: "The sign-in was turned down." };
  if (row.status === "pending") {
    const now = Date.now();
    const tooSoon = row.lastPolledAt && now - row.lastPolledAt.getTime() < (row.intervalSec - 1) * 1000;
    await db
      .update(deviceAuthorization)
      .set({ lastPolledAt: new Date(now), intervalSec: tooSoon ? Math.min(60, row.intervalSec + 5) : row.intervalSec })
      .where(eq(deviceAuthorization.id, row.id));
    return tooSoon ? { error: "slow_down", message: "Polling too fast. Wait longer between requests." } : { error: "authorization_pending", message: "Waiting for the player to approve." };
  }
  // Approved: consume it (only one poll wins) and open a device session.
  const claimed = await db
    .update(deviceAuthorization)
    .set({ status: "consumed" })
    .where(and(eq(deviceAuthorization.id, row.id), eq(deviceAuthorization.status, "approved")))
    .returning({ userId: deviceAuthorization.userId });
  if (claimed.length !== 1 || !claimed[0].userId) return { error: "invalid_grant", message: "That device code isn't valid (it may have been used already)." };
  const sessionId = randomUUID();
  const t = issue(sessionId);
  await db.insert(deviceSession).values({
    id: sessionId,
    userId: claimed[0].userId,
    name: row.deviceName,
    platform: row.platform,
    kind: row.platform === "steam" ? "steam" : "device",
    scope: DEVICE_SCOPE,
    refreshHash: t.refreshHash,
    accessHash: t.accessHash,
    accessExpiresAt: t.accessExpiresAt,
    lastLocation: approximateLocation(request),
  });
  return tokens(t);
}

/** "rvr_<session id without dashes>_<secret>" → the session id, or null. */
function sessionIdOf(token: string, prefix: "rva" | "rvr") {
  const m = new RegExp(`^${prefix}_([0-9a-f]{32})_[A-Za-z0-9_-]{43}$`).exec(token);
  if (!m) return null;
  const h = m[1];
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
}

/**
 * Rotate: a valid refresh token gets a new pair and stops working. A refresh token for a live session that
 * isn't the current one is an old one presented again: the session is revoked, so whoever copied it (and
 * the device itself) must sign in again.
 */
export async function refresh(request: Request, refreshToken: string): Promise<Tokens | TokenError> {
  const invalid: TokenError = { error: "invalid_grant", message: "Signed out. Sign in again from the game." };
  const id = sessionIdOf(refreshToken, "rvr");
  if (!id) return invalid;
  const db = await getDb();
  const [s] = await db.select().from(deviceSession).where(eq(deviceSession.id, id)).limit(1);
  if (!s || s.revokedAt) return invalid;
  if (Date.now() - s.lastUsedAt.getTime() > IDLE_LIMIT_SEC * 1000) {
    await revoke(s.id, "expired");
    return invalid;
  }
  if (!sameHash(sha256(refreshToken), s.refreshHash)) {
    await revoke(s.id, "refresh-reuse");
    return invalid;
  }
  const t = issue(s.id);
  const rotated = await db
    .update(deviceSession)
    .set({ refreshHash: t.refreshHash, accessHash: t.accessHash, accessExpiresAt: t.accessExpiresAt, scope: DEVICE_SCOPE, lastUsedAt: new Date(), lastLocation: approximateLocation(request) ?? s.lastLocation })
    .where(and(eq(deviceSession.id, s.id), eq(deviceSession.refreshHash, s.refreshHash), isNull(deviceSession.revokedAt)))
    .returning({ id: deviceSession.id });
  // Two refreshes raced with the same token: the loser is a reuse.
  if (rotated.length !== 1) {
    await revoke(s.id, "refresh-reuse");
    return invalid;
  }
  return tokens(t);
}

async function revoke(sessionId: string, reason: string) {
  const db = await getDb();
  await db.update(deviceSession).set({ revokedAt: new Date(), revokedReason: reason }).where(and(eq(deviceSession.id, sessionId), isNull(deviceSession.revokedAt)));
}

export type DeviceCaller = { userId: string; username: string; displayUsername: string; sessionId: string; scope: string[] };

/** The device behind a request's bearer access token, or null (missing, wrong, expired or signed out). */
export async function authenticate(request: Request): Promise<DeviceCaller | null> {
  const header = request.headers.get("authorization") ?? "";
  const token = /^Bearer\s+(\S+)$/i.exec(header)?.[1];
  if (!token) return null;
  const id = sessionIdOf(token, "rva");
  if (!id) return null;
  const db = await getDb();
  const [row] = await db
    .select({ s: deviceSession, username: user.username, displayUsername: user.displayUsername, name: user.name })
    .from(deviceSession)
    .innerJoin(user, eq(user.id, deviceSession.userId))
    .where(eq(deviceSession.id, id))
    .limit(1);
  if (!row || row.s.revokedAt || row.s.accessExpiresAt.getTime() < Date.now() || !sameHash(sha256(token), row.s.accessHash)) return null;
  // Touch last-used at most every few minutes.
  if (Date.now() - row.s.lastUsedAt.getTime() > 5 * 60 * 1000) {
    await db.update(deviceSession).set({ lastUsedAt: new Date(), lastLocation: approximateLocation(request) ?? row.s.lastLocation }).where(eq(deviceSession.id, id));
  }
  const username = row.username ?? row.name;
  return { userId: row.s.userId, username, displayUsername: row.displayUsername ?? username, sessionId: id, scope: row.s.scope.split(" ") };
}

/** The game signing itself out. */
export const signOutDevice = (sessionId: string) => revoke(sessionId, "signed-out");

export type DeviceSessionView = { id: string; name: string; platform: string; kind: string; createdAt: Date; lastUsedAt: Date; lastLocation: string | null };

export async function listDeviceSessions(userId: string): Promise<DeviceSessionView[]> {
  const db = await getDb();
  return db
    .select({
      id: deviceSession.id,
      name: deviceSession.name,
      platform: deviceSession.platform,
      kind: deviceSession.kind,
      createdAt: deviceSession.createdAt,
      lastUsedAt: deviceSession.lastUsedAt,
      lastLocation: deviceSession.lastLocation,
    })
    .from(deviceSession)
    .where(and(eq(deviceSession.userId, userId), isNull(deviceSession.revokedAt)))
    .orderBy(desc(deviceSession.lastUsedAt));
}

/** Signed out from the website. Only the owner's own sessions. */
export async function revokeDeviceSession(userId: string, sessionId: string) {
  const db = await getDb();
  const done = await db
    .update(deviceSession)
    .set({ revokedAt: new Date(), revokedReason: "signed-out-remotely" })
    .where(and(eq(deviceSession.id, sessionId), eq(deviceSession.userId, userId), isNull(deviceSession.revokedAt)))
    .returning({ id: deviceSession.id });
  return done.length === 1;
}

/** Every device session of a user (password change, "sign out everywhere else"), optionally keeping one. */
export async function revokeAllDeviceSessions(userId: string, reason: string, keep?: string) {
  const db = await getDb();
  const where = keep
    ? and(eq(deviceSession.userId, userId), isNull(deviceSession.revokedAt), ne(deviceSession.id, keep))
    : and(eq(deviceSession.userId, userId), isNull(deviceSession.revokedAt));
  await db.update(deviceSession).set({ revokedAt: new Date(), revokedReason: reason }).where(where);
}
