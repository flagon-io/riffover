import { and, desc, eq, gt, isNull, type SQLWrapper, sql } from "drizzle-orm";
import * as z from "zod";
import { getDb } from "./db";
import { follow, roomInvite, user } from "./db/schema";
import { ROOM_CODE } from "./presence";
import { followState } from "./profiles";

/*
 * Room invites between friends (docs/api.md, "Friends and presence"). A player in an online room invites a friend
 * (someone they follow who follows them back); the friend's game shows it for 10 minutes, or until they accept or
 * dismiss it. One live invite per sender and recipient: inviting again replaces it.
 */

export const INVITE_TTL_MS = 10 * 60_000;

export const inviteSchema = z.strictObject({
  to: z.string({ error: "To must be a username." }).trim().min(1, "To must be a username."),
  room: z
    .string({ error: "Room must be a room code." })
    .transform((s) => s.replace(/[-\s]/g, "").toUpperCase())
    .pipe(z.string().regex(ROOM_CODE, "Room must be a room code.")),
});

export type InviteInput = z.infer<typeof inviteSchema>;

export type Invite = {
  id: string;
  from: { username: string; displayName: string; avatarUrl: string | null };
  roomCode: string;
  createdAt: Date;
  expiresAt: Date;
};

/** Both follow each other. */
const mutual = (a: SQLWrapper, b: SQLWrapper) =>
  sql`exists (select 1 from ${follow} f1 where f1.follower_id = ${a} and f1.followee_id = ${b})
    and exists (select 1 from ${follow} f2 where f2.follower_id = ${b} and f2.followee_id = ${a})`;

export type SendResult = { ok: true; invite: Invite } | { ok: false; status: 404 | 422; message: string };

export async function sendInvite(fromUserId: string, input: InviteInput, now = new Date()): Promise<SendResult> {
  const db = await getDb();
  const [target] = await db.select({ id: user.id }).from(user).where(eq(user.username, input.to.toLowerCase())).limit(1);
  if (target?.id === fromUserId) return { ok: false, status: 422, message: "You can't invite yourself." };
  const notFound = { ok: false, status: 404, message: "No friend by that name." } as const;
  if (!target) return notFound;
  if (!(await followState(fromUserId, target.id)).friends) return notFound;

  const expiresAt = new Date(now.getTime() + INVITE_TTL_MS);
  const id = crypto.randomUUID();
  await db
    .insert(roomInvite)
    .values({ id, fromUserId, toUserId: target.id, roomCode: input.room, createdAt: now, expiresAt })
    .onConflictDoUpdate({ target: [roomInvite.fromUserId, roomInvite.toUserId], set: { id, roomCode: input.room, createdAt: now, expiresAt, dismissedAt: null } });

  const [me] = await db.select({ username: user.username, name: user.name, displayUsername: user.displayUsername, image: user.image }).from(user).where(eq(user.id, fromUserId)).limit(1);
  const username = me.username ?? me.name;
  return { ok: true, invite: { id, from: { username, displayName: me.displayUsername ?? username, avatarUrl: me.image }, roomCode: input.room, createdAt: now, expiresAt } };
}

/** Invites to the player that are still live, from people who are still friends, newest first. */
export async function listInvites(toUserId: string, now = new Date()): Promise<Invite[]> {
  const db = await getDb();
  const rows = await db
    .select({
      id: roomInvite.id,
      roomCode: roomInvite.roomCode,
      createdAt: roomInvite.createdAt,
      expiresAt: roomInvite.expiresAt,
      username: user.username,
      name: user.name,
      displayUsername: user.displayUsername,
      image: user.image,
    })
    .from(roomInvite)
    .innerJoin(user, eq(user.id, roomInvite.fromUserId))
    .where(and(eq(roomInvite.toUserId, toUserId), gt(roomInvite.expiresAt, now), isNull(roomInvite.dismissedAt), mutual(roomInvite.fromUserId, roomInvite.toUserId)))
    .orderBy(desc(roomInvite.createdAt))
    .limit(100);
  return rows.map((r) => {
    const username = r.username ?? r.name;
    return { id: r.id, from: { username, displayName: r.displayUsername ?? username, avatarUrl: r.image }, roomCode: r.roomCode, createdAt: r.createdAt, expiresAt: r.expiresAt };
  });
}

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** The recipient dismisses (or accepts) it; the sender takes it back. False when it's neither's, or there's none. */
export async function removeInvite(userId: string, id: string, now = new Date()): Promise<boolean> {
  if (!UUID.test(id)) return false;
  const db = await getDb();
  const dismissed = await db
    .update(roomInvite)
    .set({ dismissedAt: now })
    .where(and(eq(roomInvite.id, id), eq(roomInvite.toUserId, userId)))
    .returning({ id: roomInvite.id });
  if (dismissed.length) return true;
  const deleted = await db
    .delete(roomInvite)
    .where(and(eq(roomInvite.id, id), eq(roomInvite.fromUserId, userId)))
    .returning({ id: roomInvite.id });
  return deleted.length > 0;
}
