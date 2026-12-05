import { and, desc, eq, inArray, ne, sql } from "drizzle-orm";
import type { Rating } from "@/lib/discover/ratings";
import { getDb } from "./db";
import { chartVote, discoverSong, play } from "./db/schema";
import { ensureIndex } from "./discover-search";

/*
 * Chart ratings (👍/👎) on Explore listings of Riffover's own source. Players vote from the game after
 * finishing a run of the chart; listings carry the counts (lib/discover/ratings.ts ranks by them).
 */

/** 👍 and 👎 counts for each id, in one grouped query. Ids nobody has voted on come back as zeros. */
export async function ratingsFor(ids: string[]): Promise<Map<string, Rating>> {
  const out = new Map<string, Rating>(ids.map((id) => [id, { up: 0, down: 0 }]));
  const unique = [...new Set(ids)];
  if (!unique.length) return out;
  const db = await getDb();
  const rows = await db
    .select({
      ref: chartVote.songRef,
      up: sql<number>`count(*) filter (where ${chartVote.vote} = 1)`.mapWith(Number),
      down: sql<number>`count(*) filter (where ${chartVote.vote} = -1)`.mapWith(Number),
    })
    .from(chartVote)
    .where(inArray(chartVote.songRef, unique))
    .groupBy(chartVote.songRef);
  for (const r of rows) out.set(r.ref, { up: r.up, down: r.down });
  return out;
}

/** Like ratingsFor, but never throws: listings still serve (without counts) when the votes can't be read. */
export async function ratingsOrEmpty(ids: string[]): Promise<Map<string, Rating>> {
  return ratingsFor(ids).catch((e) => {
    console.error("[ratings]", e);
    return new Map<string, Rating>();
  });
}

/** Whether the id is listed on Explore. Checks the index again (it's rebuilt at most once a minute) before saying no. */
export async function isListed(id: string): Promise<boolean> {
  const db = await getDb();
  const find = async () => (await db.select({ id: discoverSong.id }).from(discoverSong).where(eq(discoverSong.id, id)).limit(1)).length > 0;
  if (await find()) return true;
  await ensureIndex();
  return find();
}

export type RatingView = Rating & { vote: 1 | -1 | null };

/** A listing's counts and, with a user, their own vote. */
export async function ratingOf(id: string, userId: string | null): Promise<RatingView> {
  const counts = (await ratingsFor([id])).get(id) ?? { up: 0, down: 0 };
  if (!userId) return { ...counts, vote: null };
  const db = await getDb();
  const [mine] = await db
    .select({ vote: chartVote.vote })
    .from(chartVote)
    .where(and(eq(chartVote.userId, userId), eq(chartVote.songRef, id)))
    .limit(1);
  return { ...counts, vote: mine?.vote === 1 || mine?.vote === -1 ? mine.vote : null };
}

/** The chart fingerprint of the user's latest completed (and not removed) play of a listing, or null when they have none. */
async function latestFinishedRun(userId: string, id: string): Promise<{ fingerprint: string } | null> {
  const db = await getDb();
  const [row] = await db
    .select({ fingerprint: play.fingerprint })
    .from(play)
    .where(and(eq(play.userId, userId), eq(play.songSource, id), eq(play.completed, true), ne(play.status, "removed")))
    .orderBy(desc(play.playedAt))
    .limit(1);
  return row ?? null;
}

export type VoteResult = { ok: true; rating: RatingView } | { ok: false; reason: "not_listed" | "finish_a_run" };

/** Records (or replaces) a vote. Only for a listed id, and only after finishing a run of it. */
export async function castVote(userId: string, id: string, vote: 1 | -1): Promise<VoteResult> {
  if (!(await isListed(id))) return { ok: false, reason: "not_listed" };
  const run = await latestFinishedRun(userId, id);
  if (!run) return { ok: false, reason: "finish_a_run" };
  const db = await getDb();
  const now = new Date();
  await db
    .insert(chartVote)
    .values({ userId, songRef: id, vote, fingerprint: run.fingerprint, createdAt: now, updatedAt: now })
    .onConflictDoUpdate({ target: [chartVote.userId, chartVote.songRef], set: { vote, fingerprint: run.fingerprint, updatedAt: now } });
  return { ok: true, rating: await ratingOf(id, userId) };
}

/** Takes a vote back. Fine when there wasn't one. */
export async function clearVote(userId: string, id: string): Promise<VoteResult> {
  if (!(await isListed(id))) return { ok: false, reason: "not_listed" };
  const db = await getDb();
  await db.delete(chartVote).where(and(eq(chartVote.userId, userId), eq(chartVote.songRef, id)));
  return { ok: true, rating: await ratingOf(id, null) };
}

/** A listing with its rating counts, for a listing page (unchanged when they can't be read). */
export async function withListingRating<T extends { source: "official" | "community"; id: string }>(item: T): Promise<T & { rating?: Rating }> {
  const key = `${item.source}:${item.id}`;
  const rating = (await ratingsOrEmpty([key])).get(key);
  return rating ? { ...item, rating } : item;
}
