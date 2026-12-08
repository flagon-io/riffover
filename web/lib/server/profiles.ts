import { and, count, desc, eq, ne, sql } from "drizzle-orm";
import { USERNAME_MAX, usernameProblem } from "@/lib/account-rules";
import type { EarnedBadge } from "@/lib/badges";
import { listBadges } from "./badges";
import { getDb } from "./db";
import { follow, presence, user, usernameRedirect } from "./db/schema";
import { type Presence, readPresence } from "./presence";

/**
 * Player profiles (riffover.com/u/<username>) and follows. Profiles are public by default; a private one shows
 * only the name. Following is one way; two people who follow each other are friends.
 */

export const BIO_MAX = 160;
/** Part ids a player can pick as their main instrument. */
export const MAIN_INSTRUMENTS = ["guitar", "bass", "rhythm", "keys", "drums"] as const;
/** How long /u/<old name> keeps pointing at a renamed player. */
const REDIRECT_DAYS = 90;

export type Profile = {
  id: string;
  username: string;
  displayName: string;
  avatarUrl: string | null;
  joinedAt: Date;
  bio: string | null;
  mainInstrument: string | null;
  isPublic: boolean;
  followers: number;
  following: number;
  /** Badges earned, in catalogue order (lib/badges.ts). Shown only when the profile is public (or to its owner). */
  badges: EarnedBadge[];
};

export type ProfileLookup = { kind: "found"; profile: Profile } | { kind: "moved"; username: string } | { kind: "missing" };

export async function findProfile(name: string): Promise<ProfileLookup> {
  const handle = name.toLowerCase();
  if (!handle || handle.length > USERNAME_MAX) return { kind: "missing" };
  const db = await getDb();
  const [u] = await db.select().from(user).where(eq(user.username, handle)).limit(1);
  if (!u) {
    const [r] = await db
      .select({ to: user.username, at: usernameRedirect.createdAt })
      .from(usernameRedirect)
      .innerJoin(user, eq(user.id, usernameRedirect.userId))
      .where(eq(usernameRedirect.oldUsername, handle))
      .limit(1);
    if (r?.to && Date.now() - r.at.getTime() < REDIRECT_DAYS * 24 * 60 * 60 * 1000) return { kind: "moved", username: r.to };
    return { kind: "missing" };
  }
  const [followers] = await db.select({ n: count() }).from(follow).where(eq(follow.followeeId, u.id));
  const [following] = await db.select({ n: count() }).from(follow).where(eq(follow.followerId, u.id));
  const badges = await listBadges(u.id);
  const username = u.username ?? u.name;
  return {
    kind: "found",
    profile: {
      id: u.id,
      username,
      displayName: u.displayUsername ?? username,
      avatarUrl: u.image,
      joinedAt: u.createdAt,
      bio: u.bio,
      mainInstrument: u.mainInstrument,
      isPublic: u.profilePublic,
      followers: followers.n,
      following: following.n,
      badges,
    },
  };
}

export async function getOwnProfile(userId: string) {
  const db = await getDb();
  const [u] = await db
    .select({
      bio: user.bio,
      mainInstrument: user.mainInstrument,
      profilePublic: user.profilePublic,
      image: user.image,
      avatarId: user.avatarId,
      useGravatar: user.useGravatar,
      gravatarId: user.gravatarId,
      displayUsername: user.displayUsername,
      username: user.username,
    })
    .from(user)
    .where(eq(user.id, userId))
    .limit(1);
  return u ?? null;
}

export type ProfileUpdate = { bio?: unknown; mainInstrument?: unknown; profilePublic?: unknown };

/** Bio, main instrument and privacy (avatars: lib/server/avatars.ts). Returns field errors, or null when saved. */
export async function updateProfile(userId: string, input: ProfileUpdate): Promise<Record<string, string> | null> {
  const errors: Record<string, string> = {};
  const set: Partial<typeof user.$inferInsert> = {};
  if (input.bio !== undefined) {
    const bio = typeof input.bio === "string" ? input.bio.replace(/\s+/g, " ").trim() : "";
    if (bio.length > BIO_MAX) errors.bio = `Keep it to ${BIO_MAX} characters.`;
    else set.bio = bio || null;
  }
  if (input.mainInstrument !== undefined) {
    const m = input.mainInstrument;
    if (m === "" || m === null) set.mainInstrument = null;
    else if (typeof m === "string" && (MAIN_INSTRUMENTS as readonly string[]).includes(m)) set.mainInstrument = m;
    else errors.mainInstrument = "Pick one of the instruments.";
  }
  if (input.profilePublic !== undefined) {
    if (typeof input.profilePublic !== "boolean") errors.profilePublic = "Choose public or private.";
    else set.profilePublic = input.profilePublic;
  }
  if (Object.keys(errors).length) return errors;
  if (Object.keys(set).length === 0) return null;
  const db = await getDb();
  await db.update(user).set({ ...set, updatedAt: new Date() }).where(eq(user.id, userId));
  return null;
}

/** A new username. The old one redirects to the new for a while (and can't be taken meanwhile). */
export async function changeUsername(userId: string, wanted: string): Promise<string | null> {
  const display = wanted.trim();
  const problem = usernameProblem(display);
  if (problem) return problem;
  const handle = display.toLowerCase();
  const db = await getDb();
  const [me] = await db.select({ username: user.username }).from(user).where(eq(user.id, userId)).limit(1);
  if (!me) return "Sign in again.";
  const [taken] = await db.select({ id: user.id }).from(user).where(and(eq(user.username, handle), ne(user.id, userId))).limit(1);
  if (taken) return `Username ${display} is unavailable.`;
  const [held] = await db.select({ userId: usernameRedirect.userId, at: usernameRedirect.createdAt }).from(usernameRedirect).where(eq(usernameRedirect.oldUsername, handle)).limit(1);
  if (held && held.userId !== userId && Date.now() - held.at.getTime() < REDIRECT_DAYS * 24 * 60 * 60 * 1000) return `Username ${display} is unavailable.`;
  await db.transaction(async (tx) => {
    if (held) await tx.delete(usernameRedirect).where(eq(usernameRedirect.oldUsername, handle));
    if (me.username && me.username !== handle) {
      await tx
        .insert(usernameRedirect)
        .values({ oldUsername: me.username, userId })
        .onConflictDoUpdate({ target: usernameRedirect.oldUsername, set: { userId, createdAt: new Date() } });
    }
    await tx.update(user).set({ username: handle, displayUsername: display, updatedAt: new Date() }).where(eq(user.id, userId));
  });
  return null;
}

/* ---------- Follows ---------- */

export async function followUser(followerId: string, username: string): Promise<{ ok: boolean; message?: string; mutual?: boolean }> {
  const db = await getDb();
  const [target] = await db.select({ id: user.id }).from(user).where(eq(user.username, username.toLowerCase())).limit(1);
  if (!target) return { ok: false, message: "No player by that name." };
  if (target.id === followerId) return { ok: false, message: "You can't follow yourself." };
  await db.insert(follow).values({ followerId, followeeId: target.id }).onConflictDoNothing();
  const [back] = await db.select({ n: count() }).from(follow).where(and(eq(follow.followerId, target.id), eq(follow.followeeId, followerId)));
  return { ok: true, mutual: back.n > 0 };
}

export async function unfollowUser(followerId: string, username: string): Promise<boolean> {
  const db = await getDb();
  const [target] = await db.select({ id: user.id }).from(user).where(eq(user.username, username.toLowerCase())).limit(1);
  if (!target) return false;
  await db.delete(follow).where(and(eq(follow.followerId, followerId), eq(follow.followeeId, target.id)));
  return true;
}

export async function followState(viewerId: string, targetId: string) {
  const db = await getDb();
  const rows = await db
    .select({ follower: follow.followerId })
    .from(follow)
    .where(sql`(${follow.followerId} = ${viewerId} and ${follow.followeeId} = ${targetId}) or (${follow.followerId} = ${targetId} and ${follow.followeeId} = ${viewerId})`);
  const following = rows.some((r) => r.follower === viewerId);
  const followsYou = rows.some((r) => r.follower === targetId);
  return { following, followsYou, friends: following && followsYou };
}

/** `presence` only for friends (both follow each other): nobody else sees when a player is online. */
export type Person = { username: string; displayName: string; avatarUrl: string | null; since: Date; mutual: boolean; presence?: Presence };

/** Who a player follows, or who follows them, newest first, with whether it goes both ways. */
export async function listFollows(userId: string, direction: "following" | "followers"): Promise<Person[]> {
  const db = await getDb();
  const other = direction === "following" ? follow.followeeId : follow.followerId;
  const mine = direction === "following" ? follow.followerId : follow.followeeId;
  const rows = await db
    .select({
      username: user.username,
      name: user.name,
      displayUsername: user.displayUsername,
      image: user.image,
      since: follow.createdAt,
      // Two-way when the other person follows back.
      mutual: sql<boolean>`exists (select 1 from ${follow} f2 where f2.follower_id = ${follow.followeeId} and f2.followee_id = ${follow.followerId})`.mapWith(Boolean),
      activity: presence.activity,
      roomCode: presence.roomCode,
      seenAt: presence.seenAt,
    })
    .from(follow)
    .innerJoin(user, eq(user.id, other))
    .leftJoin(presence, eq(presence.userId, other))
    .where(eq(mine, userId))
    .orderBy(desc(follow.createdAt))
    .limit(500);
  return rows.map((r) => {
    const username = r.username ?? r.name;
    const person: Person = { username, displayName: r.displayUsername ?? username, avatarUrl: r.image, since: r.since, mutual: r.mutual };
    if (r.mutual) person.presence = readPresence(r);
    return person;
  });
}
