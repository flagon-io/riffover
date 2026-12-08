import { eq } from "drizzle-orm";
import * as z from "zod";
import { getDb } from "./db";
import { presence } from "./db/schema";

/*
 * Who's online, for friends. While the game runs it says what the player is doing about once a minute
 * (PUT /me/presence) and signs off when it closes (DELETE). Only friends (people who follow each other) see it,
 * in /me/friends, /me/following, /me/followers and the website's Friends page. A room code is shared only while
 * the player's room has a free place, so friends can join it.
 */

/** How long after the game last said something a player still counts as online (it says something every minute). */
export const ONLINE_WINDOW_MS = 150_000;
export const ACTIVITIES = ["menu", "playing", "room"] as const;
export type Activity = (typeof ACTIVITIES)[number];

/** A room code as the relay makes them (services/rooms/src/core/codes.ts): 6 characters, no look-alikes. */
export const ROOM_CODE = /^[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{6}$/;

export const presenceSchema = z.strictObject({
  activity: z.enum(ACTIVITIES, { error: `Activity must be one of ${ACTIVITIES.join(", ")}.` }),
  room: z
    .string({ error: "Room must be a room code." })
    .transform((s) => s.replace(/[-\s]/g, "").toUpperCase())
    .pipe(z.string().regex(ROOM_CODE, "Room must be a room code."))
    .nullish(),
});

export type PresenceInput = z.infer<typeof presenceSchema>;

export type Presence = { online: boolean; activity: Activity | null; roomCode: string | null; lastSeenAt: Date | null };

export async function setPresence(userId: string, input: PresenceInput, now = new Date()) {
  const db = await getDb();
  const roomCode = input.activity === "room" ? (input.room ?? null) : null;
  await db
    .insert(presence)
    .values({ userId, activity: input.activity, roomCode, seenAt: now })
    .onConflictDoUpdate({ target: presence.userId, set: { activity: input.activity, roomCode, seenAt: now } });
}

/** The game is closing (or the player hid it): offline now, seen just now. */
export async function signOff(userId: string, now = new Date()) {
  const db = await getDb();
  await db
    .insert(presence)
    .values({ userId, activity: "offline", roomCode: null, seenAt: now })
    .onConflictDoUpdate({ target: presence.userId, set: { activity: "offline", roomCode: null, seenAt: now } });
}

/** A stored row as friends see it. */
export function readPresence(row: { activity: string | null; roomCode: string | null; seenAt: Date | null }, now = Date.now()): Presence {
  if (!row.seenAt || !row.activity) return { online: false, activity: null, roomCode: null, lastSeenAt: null };
  const online = row.activity !== "offline" && now - row.seenAt.getTime() < ONLINE_WINDOW_MS;
  const activity = online && (ACTIVITIES as readonly string[]).includes(row.activity) ? (row.activity as Activity) : null;
  return { online, activity, roomCode: online && activity === "room" ? row.roomCode : null, lastSeenAt: row.seenAt };
}

export async function getPresence(userId: string): Promise<Presence> {
  const db = await getDb();
  const [row] = await db.select({ activity: presence.activity, roomCode: presence.roomCode, seenAt: presence.seenAt }).from(presence).where(eq(presence.userId, userId)).limit(1);
  return readPresence(row ?? { activity: null, roomCode: null, seenAt: null });
}

export const presenceJson = (p: Presence) => ({
  online: p.online,
  activity: p.activity,
  room_code: p.roomCode,
  last_seen_at: p.lastSeenAt?.toISOString() ?? null,
});
