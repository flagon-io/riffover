import { createHash, randomUUID } from "node:crypto";
import { and, asc, eq, isNull } from "drizzle-orm";
import { after } from "next/server";
import sharp, { type Metadata, type OutputInfo } from "sharp";
import { getDb } from "./db";
import { avatarReport, user } from "./db/schema";
import { getStorage } from "./storage";

/**
 * Player avatars: an upload, else the email's Gravatar (cached by us), else a letter tile.
 *
 * Every avatar we serve has been decoded and re-encoded here: cropped square, written as WebP at a few sizes
 * with no metadata at all (no EXIF, no GPS, no color-profile names), and anything that doesn't decode as a
 * PNG, JPEG or WebP image is refused. Files live in storage under avatars/<id>-<size>.webp, where <id> is a
 * hash of the image itself, and /avatars/<id>/<size> serves them with a year-long immutable cache: a new
 * avatar is a new URL, so nothing is ever stale and no signed URLs are minted per page view.
 *
 * Gravatar is asked from the server only (https://gravatar.com/avatar/<sha256 of the email>?d=404), never
 * from a visitor's browser, and its image goes through the same pipeline. The email's hash never appears in
 * a page or a URL we serve: a public email hash can be reversed. Players can turn it off ("Use my Gravatar").
 *
 * `user.image` holds the avatar to show ("/avatars/<id>", or null), kept in step by syncImage, so every
 * query that reads a player's picture stays one column.
 */

export const AVATAR_SIZES = [512, 128, 48] as const;
export type AvatarSize = (typeof AVATAR_SIZES)[number];
/** Uploads up to 5 MB. */
export const AVATAR_MAX_BYTES = 5 * 1024 * 1024;
/** Decoding stops past this many pixels (a decompression bomb, or a photo far bigger than an avatar needs). */
const MAX_INPUT_PIXELS = 50_000_000;
const ACCEPTED = new Set(["png", "jpeg", "webp"]);
/** Gravatar is asked again after this long. */
export const GRAVATAR_REFRESH_MS = 7 * 24 * 60 * 60 * 1000;

const ID = /^[0-9a-f]{32}$/;
export const isAvatarId = (s: string) => ID.test(s);
export const avatarPath = (id: string) => `/avatars/${id}`;
const storageKey = (id: string, size: AvatarSize) => `avatars/${id}-${size}.webp`;
export const avatarStorageKey = storageKey;

/** A square crop as fractions of the (upright) image: left, top and side, each 0..1. */
export type Crop = { x: number; y: number; size: number };

export type Processed = { id: string; files: Map<AvatarSize, Uint8Array> };

/** Decode, check, crop, re-encode. Throws AvatarError with a message for people. */
export async function processAvatar(bytes: Uint8Array, crop?: Crop): Promise<Processed> {
  if (bytes.byteLength === 0) throw new AvatarError("That file is empty.");
  if (bytes.byteLength > AVATAR_MAX_BYTES) throw new AvatarError("Pick an image under 5 MB.");
  const input = { failOn: "error" as const, limitInputPixels: MAX_INPUT_PIXELS, pages: 1 };
  let meta: Metadata;
  try {
    meta = await sharp(bytes, input).metadata();
  } catch {
    throw new AvatarError("That isn't an image we can read. Use a PNG, JPEG or WebP.");
  }
  if (!meta.format || !ACCEPTED.has(meta.format)) throw new AvatarError("Use a PNG, JPEG or WebP image.");
  let upright: { data: Buffer; info: OutputInfo };
  try {
    // rotate() applies the EXIF orientation, so the crop matches what the player saw.
    upright = await sharp(bytes, input).rotate().toColorspace("srgb").png().toBuffer({ resolveWithObject: true });
  } catch {
    throw new AvatarError("That image is damaged or too large to read.");
  }
  const { width, height } = upright.info;
  const side = Math.min(width, height);
  let region = { left: Math.floor((width - side) / 2), top: Math.floor((height - side) / 2), width: side, height: side };
  if (crop) {
    const c = clampCrop(crop);
    const px = Math.max(1, Math.round(c.size * side));
    region = {
      left: Math.min(width - px, Math.max(0, Math.round(c.x * width))),
      top: Math.min(height - px, Math.max(0, Math.round(c.y * height))),
      width: px,
      height: px,
    };
  }
  const big = await sharp(upright.data).extract(region).resize(512, 512, { fit: "cover" }).webp({ quality: 86 }).toBuffer();
  const files = new Map<AvatarSize, Uint8Array>([[512, new Uint8Array(big)]]);
  for (const size of [128, 48] as const) files.set(size, new Uint8Array(await sharp(big).resize(size, size).webp({ quality: 84 }).toBuffer()));
  const id = createHash("sha256").update(big).digest("hex").slice(0, 32);
  return { id, files };
}

/** Fractions within the image; the side is relative to the shorter edge. */
function clampCrop(c: Crop): Crop {
  const n = (v: unknown, lo: number, hi: number, d: number) => (typeof v === "number" && Number.isFinite(v) ? Math.min(hi, Math.max(lo, v)) : d);
  return { x: n(c.x, 0, 1, 0), y: n(c.y, 0, 1, 0), size: n(c.size, 0.01, 1, 1) };
}

export class AvatarError extends Error {}

async function store(p: Processed) {
  const storage = getStorage();
  await Promise.all([...p.files].map(([size, bytes]) => storage.put(storageKey(p.id, size), bytes, "image/webp")));
}

async function forget(id: string | null, keep: (string | null)[]) {
  if (!id || keep.includes(id)) return;
  // Two players can share an avatar (the same image): only drop files nobody points at.
  const db = await getDb();
  const [other] = await db.select({ id: user.id }).from(user).where(eq(user.avatarId, id)).limit(1);
  const [otherG] = await db.select({ id: user.id }).from(user).where(eq(user.gravatarId, id)).limit(1);
  if (other || otherG) return;
  const storage = getStorage();
  await Promise.allSettled(AVATAR_SIZES.map((s) => storage.delete(storageKey(id, s))));
}

/** The avatar to show, from what the player has: upload, else Gravatar (if allowed), else none. */
const shown = (u: { avatarId: string | null; useGravatar: boolean; gravatarId: string | null }) =>
  u.avatarId ? avatarPath(u.avatarId) : u.useGravatar && u.gravatarId ? avatarPath(u.gravatarId) : null;

async function syncImage(userId: string) {
  const db = await getDb();
  const [u] = await db.select({ avatarId: user.avatarId, useGravatar: user.useGravatar, gravatarId: user.gravatarId }).from(user).where(eq(user.id, userId)).limit(1);
  if (!u) return null;
  const image = shown(u);
  await db.update(user).set({ image }).where(eq(user.id, userId));
  return image;
}

/** A new upload: processed, stored, shown. The old upload's files go. */
export async function setUploadedAvatar(userId: string, bytes: Uint8Array, crop?: Crop) {
  const p = await processAvatar(bytes, crop);
  await store(p);
  const db = await getDb();
  const [before] = await db.select({ avatarId: user.avatarId, gravatarId: user.gravatarId }).from(user).where(eq(user.id, userId)).limit(1);
  await db.update(user).set({ avatarId: p.id, updatedAt: new Date() }).where(eq(user.id, userId));
  await forget(before?.avatarId ?? null, [p.id, before?.gravatarId ?? null]);
  return syncImage(userId);
}

/** Back to the Gravatar (if on) or the letter tile. */
export async function removeUploadedAvatar(userId: string) {
  const db = await getDb();
  const [before] = await db.select({ avatarId: user.avatarId, gravatarId: user.gravatarId }).from(user).where(eq(user.id, userId)).limit(1);
  await db.update(user).set({ avatarId: null, updatedAt: new Date() }).where(eq(user.id, userId));
  await forget(before?.avatarId ?? null, [before?.gravatarId ?? null]);
  return syncImage(userId);
}

/** "Use my Gravatar". Turning it on looks it up straight away. */
export async function setUseGravatar(userId: string, on: boolean) {
  const db = await getDb();
  await db.update(user).set({ useGravatar: on, updatedAt: new Date() }).where(eq(user.id, userId));
  if (on) await refreshGravatar(userId, { force: true });
  return syncImage(userId);
}

/** An admin took an avatar down: the upload goes, and so does the Gravatar (turned off; the player can turn it back on). */
export async function removeAvatarByAdmin(userId: string) {
  const db = await getDb();
  const [before] = await db.select({ avatarId: user.avatarId, gravatarId: user.gravatarId }).from(user).where(eq(user.id, userId)).limit(1);
  await db.update(user).set({ avatarId: null, useGravatar: false, gravatarId: null }).where(eq(user.id, userId));
  await forget(before?.avatarId ?? null, []);
  await forget(before?.gravatarId ?? null, []);
  return syncImage(userId);
}

/* ---------- Gravatar ---------- */

type Fetch = (url: string, init?: RequestInit) => Promise<Response>;
let gravatarFetch: Fetch = (url, init) => fetch(url, init);
/** Tests swap the network out. */
export function setGravatarFetch(f: Fetch | null) {
  gravatarFetch = f ?? ((url, init) => fetch(url, init));
}

/** Gravatar's address for an email (SHA-256 of the trimmed, lowercased address). Server side only. */
export const gravatarUrl = (email: string) => `https://gravatar.com/avatar/${createHash("sha256").update(email.trim().toLowerCase()).digest("hex")}?s=512&d=404`;

/**
 * Ask Gravatar for the player's picture, at most once a week (or now, with force), and keep our own copy.
 * 404 means there's none. Network trouble keeps whatever we had. Never throws.
 */
export async function refreshGravatar(userId: string, opts: { force?: boolean } = {}) {
  try {
    const db = await getDb();
    const [u] = await db
      .select({ email: user.email, useGravatar: user.useGravatar, gravatarId: user.gravatarId, avatarId: user.avatarId, checkedAt: user.gravatarCheckedAt })
      .from(user)
      .where(eq(user.id, userId))
      .limit(1);
    if (!u || !u.useGravatar) return;
    if (!opts.force && u.checkedAt && Date.now() - u.checkedAt.getTime() < GRAVATAR_REFRESH_MS) return;
    // Claim the check first, so concurrent page views don't all ask.
    await db.update(user).set({ gravatarCheckedAt: new Date() }).where(eq(user.id, userId));
    let res: Response;
    try {
      res = await gravatarFetch(gravatarUrl(u.email), { signal: AbortSignal.timeout(5000), headers: { accept: "image/*" } });
    } catch {
      return;
    }
    let next: string | null = u.gravatarId;
    if (res.status === 404) next = null;
    else if (res.ok) {
      const bytes = new Uint8Array(await res.arrayBuffer());
      try {
        const p = await processAvatar(bytes);
        await store(p);
        next = p.id;
      } catch {
        next = null;
      }
    } else return;
    if (next !== u.gravatarId) {
      await db.update(user).set({ gravatarId: next }).where(eq(user.id, userId));
      await forget(u.gravatarId, [next, u.avatarId]);
    }
    await syncImage(userId);
  } catch {
    // Avatars are decoration: never let them break a page or an upload.
  }
}

/** Where to read a stored avatar file, or null for an id or size we don't serve. */
export function avatarFileKey(id: string, size: string) {
  const n = Number(size);
  if (!isAvatarId(id) || !(AVATAR_SIZES as readonly number[]).includes(n)) return null;
  return storageKey(id, n as AvatarSize);
}

/* ---------- Reports ---------- */

/** A player reports someone's avatar (as it is now). One report per reporter per avatar. */
export async function reportAvatar(reporterId: string, username: string, reason: string): Promise<{ ok: boolean; message: string }> {
  const text = reason.replace(/\s+/g, " ").trim().slice(0, 500);
  if (!text) return { ok: false, message: "Say what's wrong with it." };
  const db = await getDb();
  const [target] = await db.select({ id: user.id, image: user.image }).from(user).where(eq(user.username, username.toLowerCase())).limit(1);
  if (!target?.image) return { ok: false, message: "That player has no avatar." };
  if (target.id === reporterId) return { ok: false, message: "You can't report your own avatar. Change it in settings." };
  await db
    .insert(avatarReport)
    .values({ id: randomUUID(), userId: target.id, reporterId, avatarId: target.image.slice("/avatars/".length), reason: text })
    .onConflictDoNothing();
  return { ok: true, message: "Thanks. A reviewer will look at it." };
}

export type AvatarReportItem = { userId: string; username: string; image: string | null; reasons: { reason: string; createdAt: Date }[] };

/** Avatars with open reports, oldest report first. */
export async function avatarReportQueue(): Promise<AvatarReportItem[]> {
  const db = await getDb();
  const rows = await db
    .select({ userId: avatarReport.userId, username: user.username, name: user.name, image: user.image, reason: avatarReport.reason, createdAt: avatarReport.createdAt })
    .from(avatarReport)
    .innerJoin(user, eq(user.id, avatarReport.userId))
    .where(isNull(avatarReport.resolvedAt))
    .orderBy(asc(avatarReport.createdAt))
    .limit(300);
  const byUser = new Map<string, AvatarReportItem>();
  for (const r of rows) {
    const item = byUser.get(r.userId) ?? { userId: r.userId, username: r.username ?? r.name, image: r.image, reasons: [] };
    item.reasons.push({ reason: r.reason, createdAt: r.createdAt });
    byUser.set(r.userId, item);
  }
  return [...byUser.values()];
}

/** Keep (the reports close) or remove (removeAvatarByAdmin, then the reports close). */
export async function resolveAvatarReports(userId: string, remove: boolean) {
  if (remove) await removeAvatarByAdmin(userId);
  const db = await getDb();
  await db.update(avatarReport).set({ resolvedAt: new Date() }).where(and(eq(avatarReport.userId, userId), isNull(avatarReport.resolvedAt)));
}

/** refreshGravatar once the response is sent (Next's after). Outside a request (tests, scripts) it does nothing. */
export function refreshGravatarLater(userId: string) {
  try {
    after(() => refreshGravatar(userId));
  } catch {
    // no request scope
  }
}
