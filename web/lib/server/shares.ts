import { randomInt } from "node:crypto";
import { and, eq, ne, sql } from "drizzle-orm";
import * as z from "zod";
import { getDb } from "./db";
import { follow, songShare, user } from "./db/schema";
import { env } from "./env";
import type { Person } from "./profiles";

/*
 * "Share my songs": a signed-in player runs Riffover's song server, which connects out to the rooms relay, and
 * friends reach it as an ordinary source at <RIFFOVER_SHARES_URL>/<code>. This keeps each player's share (its
 * code, the name friends see, whether followers see it) and answers which people a player follows share songs.
 * The relay asks GET /me/share with the sharer's token, so reading one stays a single query.
 */

/** No 0/O/1/I/L, so a code read aloud or off a screen is typed right. */
export const SHARE_CODE_ALPHABET = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
export const SHARE_CODE_LENGTH = 8;
export const SHARE_CODE = /^[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{8}$/;
export const SHARE_NAME_MAX = 40;
const SUFFIX = "'s songs";

/** PATCH /me/share and the settings page: a name (control characters dropped, trimmed) and the followers switch. */
export const sharePatchSchema = z.strictObject({
  name: z
    .string({ error: "Name must be text." })
    .transform((s) => s.replace(/[\u0000-\u001f\u007f]/g, "").trim())
    .pipe(z.string().min(1, "Name can't be blank.").max(SHARE_NAME_MAX, `Name can be at most ${SHARE_NAME_MAX} characters.`))
    .optional(),
  followers: z.boolean({ error: "Followers must be true or false." }).optional(),
});

export type Share = { code: string; name: string; followers: boolean };
export type SharingPerson = Person & { share: { name: string; code: string } };

export function newShareCode() {
  let code = "";
  for (let i = 0; i < SHARE_CODE_LENGTH; i++) code += SHARE_CODE_ALPHABET[randomInt(SHARE_CODE_ALPHABET.length)];
  return code;
}

/** "K7Q2MXW4" as "K7Q2-MXW4". */
export const displayCode = (code: string) => `${code.slice(0, 4)}-${code.slice(4)}`;
export const shareUrl = (code: string) => `${env.sharesUrl()}/${code}`;

/** "<name>'s songs", the name cut so the whole fits in SHARE_NAME_MAX. */
export function defaultShareName(displayName: string) {
  return `${displayName.trim().slice(0, SHARE_NAME_MAX - SUFFIX.length).trim()}${SUFFIX}`;
}

/** The JSON both the API and the settings page show for a share. */
export function shareJson(s: Share) {
  return { code: s.code, display_code: displayCode(s.code), url: shareUrl(s.code), name: s.name, followers: s.followers };
}

/** The player's share, made on the first ask. Null only when there's no such player. */
export async function getOrCreateShare(userId: string): Promise<Share | null> {
  const db = await getDb();
  for (let attempt = 0; attempt < 8; attempt++) {
    // One query on the steady path: the player, and their share when they have one.
    const [row] = await db
      .select({ code: songShare.code, name: songShare.name, followers: songShare.followers, username: user.username, displayUsername: user.displayUsername, fallback: user.name })
      .from(user)
      .leftJoin(songShare, eq(songShare.userId, user.id))
      .where(eq(user.id, userId))
      .limit(1);
    if (!row) return null;
    if (row.code !== null && row.name !== null && row.followers !== null) return { code: row.code, name: row.name, followers: row.followers };
    // Nothing on a conflict: another request made it first (read it next time round), or the code is taken (draw again).
    const [made] = await db
      .insert(songShare)
      .values({ userId, code: newShareCode(), name: defaultShareName(row.displayUsername ?? row.username ?? row.fallback) })
      .onConflictDoNothing()
      .returning({ code: songShare.code, name: songShare.name, followers: songShare.followers });
    if (made) return made;
  }
  throw new Error("Couldn't make a share code.");
}

/** Validated input: `name` trimmed, 1 to SHARE_NAME_MAX characters. */
export async function updateShare(userId: string, patch: { name?: string; followers?: boolean }): Promise<Share | null> {
  const current = await getOrCreateShare(userId);
  if (!current || (patch.name === undefined && patch.followers === undefined)) return current;
  const db = await getDb();
  const [row] = await db
    .update(songShare)
    .set({ ...(patch.name !== undefined && { name: patch.name }), ...(patch.followers !== undefined && { followers: patch.followers }), updatedAt: new Date() })
    .where(eq(songShare.userId, userId))
    .returning({ code: songShare.code, name: songShare.name, followers: songShare.followers });
  return row ?? null;
}

const isUniqueViolation = (e: unknown): boolean => {
  const err = e as { code?: string; cause?: unknown } | null;
  return !!err && (err.code === "23505" || (err.cause !== undefined && isUniqueViolation(err.cause)));
};

/** A new code; the old one stops working at once. */
export async function replaceShareCode(userId: string): Promise<Share | null> {
  const current = await getOrCreateShare(userId);
  if (!current) return null;
  const db = await getDb();
  for (let attempt = 0; attempt < 8; attempt++) {
    const code = newShareCode();
    if (code === current.code) continue;
    try {
      const [row] = await db
        .update(songShare)
        .set({ code, updatedAt: new Date() })
        .where(eq(songShare.userId, userId))
        .returning({ code: songShare.code, name: songShare.name, followers: songShare.followers });
      return row ?? null;
    } catch (e) {
      if (!isUniqueViolation(e)) throw e;
    }
  }
  throw new Error("Couldn't make a share code.");
}

/** People `userId` follows who share songs with their followers, by display name. Never the player themself. */
export async function listFollowedShares(userId: string): Promise<SharingPerson[]> {
  const db = await getDb();
  const rows = await db
    .select({
      username: user.username,
      name: user.name,
      displayUsername: user.displayUsername,
      image: user.image,
      since: follow.createdAt,
      mutual: sql<boolean>`exists (select 1 from ${follow} f2 where f2.follower_id = ${follow.followeeId} and f2.followee_id = ${follow.followerId})`.mapWith(Boolean),
      shareName: songShare.name,
      code: songShare.code,
    })
    .from(follow)
    .innerJoin(user, eq(user.id, follow.followeeId))
    .innerJoin(songShare, eq(songShare.userId, follow.followeeId))
    .where(and(eq(follow.followerId, userId), ne(follow.followeeId, userId), eq(songShare.followers, true)))
    .orderBy(sql`lower(coalesce(${user.displayUsername}, ${user.username}, ${user.name}))`, user.id)
    .limit(500);
  return rows.map((r) => {
    const username = r.username ?? r.name;
    return { username, displayName: r.displayUsername ?? username, avatarUrl: r.image, since: r.since, mutual: r.mutual, share: { name: r.shareName, code: r.code } };
  });
}
