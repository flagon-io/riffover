import { and, eq } from "drizzle-orm";
import { BADGES, type BadgeId, type EarnedBadge, inPreAlpha, isBadgeId } from "@/lib/badges";
import { getDb } from "./db";
import { userBadge } from "./db/schema";

/*
 * Awarding badges (the catalogue is lib/badges.ts). Each is awarded by the code that sees it earned:
 * - supporter: lib/server/donations.ts, when a donation links to the account;
 * - pre-alpha: lib/server/auth.ts, when an account is made while inPreAlpha();
 * - publisher: lib/server/submissions.ts, when a reviewer approves one of the player's Explore listings.
 * Awarding twice is a no-op: the first award (and its date) stands.
 */

export type BadgeSource = "donation" | "account" | "explore";

export async function awardBadge(userId: string, badgeId: BadgeId, source: BadgeSource, ref: string | null = null, at = new Date()) {
  const db = await getDb();
  await db.insert(userBadge).values({ userId, badgeId, source, ref, awardedAt: at }).onConflictDoNothing();
}

export async function hasBadge(userId: string, badgeId: BadgeId) {
  const db = await getDb();
  const [row] = await db
    .select({ id: userBadge.badgeId })
    .from(userBadge)
    .where(and(eq(userBadge.userId, userId), eq(userBadge.badgeId, badgeId)))
    .limit(1);
  return !!row;
}

/** A player's badges, in catalogue order. Ids the catalogue no longer has are left out. */
export async function listBadges(userId: string): Promise<EarnedBadge[]> {
  const db = await getDb();
  const rows = await db.select({ id: userBadge.badgeId, at: userBadge.awardedAt }).from(userBadge).where(eq(userBadge.userId, userId));
  const at = new Map(rows.filter((r) => isBadgeId(r.id)).map((r) => [r.id, r.at]));
  return BADGES.filter((b) => at.has(b.id)).map((b) => ({ id: b.id, name: b.name, description: b.description, awardedAt: at.get(b.id)! }));
}

/** A new account: PRE-ALPHA PLAYER while Riffover is in pre-alpha. */
export async function awardNewAccountBadges(userId: string, createdAt: Date) {
  if (inPreAlpha(createdAt)) await awardBadge(userId, "pre-alpha", "account", null, createdAt);
}
