import { createHash } from "node:crypto";
import { and, asc, desc, eq, gte, inArray, lte, notInArray, type SQL, sql } from "drizzle-orm";
import { catalogFileUrl } from "@/lib/discover/catalog";
import {
  catalogProtocolSong,
  communityProtocolSong,
  type MatchQuery,
  type ProtocolSong,
  type SearchDoc,
  searchDoc,
  type SongsQuery,
  searchTokens,
} from "@/lib/discover/protocol";
import { DURATION_TOLERANCE_SEC, fold, normalizeArtist, normalizeTitle } from "@/lib/discover/track-keys";
import { getCatalog } from "./catalog";
import { catalogChartParts, communityChartParts } from "./chart-stats";
import { getDb } from "./db";
import { discoverIndexState, discoverSong } from "./db/schema";
import { listApproved } from "./submissions";
import { communityHasAudio } from "@/lib/discover/listings";
import { type Rating, wilsonLowerBound } from "@/lib/discover/ratings";
import { ratingsFor } from "./ratings";

/**
 * Search for Riffover's official source (the API at api.riffover.com/explore and the website's Explore
 * page): Postgres full-text search plus pg_trgm similarity, over a small table (discover_song) that mirrors
 * the two things Explore lists, catalog.json and approved community uploads.
 *
 * Why a table and not search in memory: one query ranks, filters and pages both kinds together, the
 * typo tolerance is pg_trgm's (no hand-rolled fuzzy matching), and every serverless instance sees the same
 * index. Why it's rebuilt instead of kept in step by hooks: the catalog lives in a file on another host
 * that changes without telling us, so the index is a cache. At most once a minute per instance it reads both
 * lists (the catalog fetch is itself cached for ten minutes) and fingerprints each; only a part whose
 * fingerprint changed is rewritten, in one transaction. A part that can't be read keeps its last rows, so
 * a catalog outage doesn't empty search.
 */

const CHECK_EVERY_MS = 60_000;

type Part = { source: "official" | "community"; docs: SearchDoc[] };

const state = globalThis as unknown as { riffoverDiscoverIndex?: { checkedAt: number; running: Promise<void> | null } };

/** Builds the catalog's rows, or null when catalog.json can't be read. */
async function catalogPart(): Promise<Part | null> {
  const catalog = await getCatalog();
  if (!catalog) return null;
  const docs = await Promise.all(
    catalog.songs.map(async (s) => {
      const summary = await catalogChartParts(catalogFileUrl(catalog.base, s.files.chart), s.files.chart.sha256);
      const song = catalogProtocolSong(s, catalog.base, summary, catalog.updated);
      return searchDoc("official", song, { listedAt: catalog.updated, licenseId: s.license.id });
    }),
  );
  return { source: "official", docs };
}

/** Builds approved uploads' rows, or null when the database can't list them. */
async function communityPart(): Promise<Part | null> {
  const listings = await listApproved().catch((e) => {
    console.error("[discover-search] community listings", e);
    return null;
  });
  if (!listings) return null;
  const docs = await Promise.all(
    listings.map(async (l) => {
      const sha = l.files.find((f) => f.role === "chart" || f.role === "package")?.sha256;
      const summary = sha ? await communityChartParts(l.id, sha) : null;
      const song = communityProtocolSong(l, summary);
      return searchDoc("community", song, { album: summary?.album, listedAt: l.reviewedAt ?? l.submittedAt, licenseId: l.license.id, hasAudio: communityHasAudio(l, summary) });
    }),
  );
  return { source: "community", docs: docs.filter((d) => d.song.files.some((f) => f.role === "chart" || f.role === "package")) };
}

const fingerprint = (docs: SearchDoc[]) =>
  createHash("sha256")
    .update(JSON.stringify(docs.map((d) => [d.id, d.song, d.listedAt?.toISOString() ?? null, d.licenseId])))
    .digest("hex");

/** Rewrites one part of the index if what it was built from changed. */
async function syncPart(part: Part) {
  const db = await getDb();
  const fp = fingerprint(part.docs);
  const [current] = await db.select().from(discoverIndexState).where(eq(discoverIndexState.source, part.source)).limit(1);
  if (current?.fingerprint === fp) return;
  await db.transaction(async (tx) => {
    const ids = part.docs.map((d) => d.id);
    await tx
      .delete(discoverSong)
      .where(ids.length ? and(eq(discoverSong.source, part.source), notInArray(discoverSong.id, ids)) : eq(discoverSong.source, part.source));
    for (const d of part.docs) {
      const { id, ...rest } = d;
      await tx.insert(discoverSong).values(d).onConflictDoUpdate({ target: discoverSong.id, set: rest });
      void id;
    }
    await tx
      .insert(discoverIndexState)
      .values({ source: part.source, fingerprint: fp, count: part.docs.length, syncedAt: new Date() })
      .onConflictDoUpdate({ target: discoverIndexState.source, set: { fingerprint: fp, count: part.docs.length, syncedAt: new Date() } });
  });
}

export type IndexHealth = { official: boolean; community: boolean };
let lastHealth: IndexHealth = { official: true, community: true };

/** Brings the index up to date when it hasn't been checked for a minute (or `force`). Never throws. */
export async function ensureIndex(force = false): Promise<IndexHealth> {
  const s = (state.riffoverDiscoverIndex ??= { checkedAt: 0, running: null });
  if (!force && Date.now() - s.checkedAt < CHECK_EVERY_MS) {
    if (s.running) await s.running;
    return lastHealth;
  }
  s.running ??= (async () => {
    try {
      const [official, community] = await Promise.all([catalogPart().catch(() => null), communityPart()]);
      for (const p of [official, community]) if (p) await syncPart(p);
      lastHealth = { official: !!official, community: !!community };
      s.checkedAt = Date.now();
    } catch (e) {
      console.error("[discover-search] index", e);
      lastHealth = { official: false, community: false };
      s.checkedAt = Date.now() - CHECK_EVERY_MS + 10_000; // try again in ten seconds
    } finally {
      s.running = null;
    }
  })();
  await s.running;
  return lastHealth;
}

/** Tests: forget when the index was last checked. */
export function resetIndexClock() {
  state.riffoverDiscoverIndex = { checkedAt: 0, running: null };
}

/* ---------- Queries ---------- */

/** How alike a search must be to the song's text (pg_trgm word_similarity) to count as a typo'd match. */
const FUZZY = 0.45;

export type Hit = { key: string; song: ProtocolSong };

const toHit = (r: { id: string; song: unknown }): Hit => ({ key: r.id, song: r.song as ProtocolSong });

function filters(q: SongsQuery): SQL[] {
  const where: SQL[] = [];
  if (q.part) where.push(sql`${q.part} = any(${discoverSong.instruments})`);
  if (q.difficulty) where.push(sql`${q.difficulty} = any(${discoverSong.difficulties})`);
  if (q.minSec !== null) where.push(gte(discoverSong.durationSec, q.minSec));
  if (q.maxSec !== null) where.push(lte(discoverSong.durationSec, q.maxSec));
  if (q.delivers) where.push(eq(discoverSong.hasAudio, q.delivers === "package"));
  if (q.artist) {
    const a = normalizeArtist(q.artist);
    where.push(sql`(${discoverSong.matchArtist} = ${a} or similarity(${discoverSong.matchArtist}, ${a}) >= 0.5)`);
  }
  if (q.title) {
    const t = normalizeTitle(q.title);
    where.push(sql`(${discoverSong.matchTitle} = ${t} or similarity(${discoverSong.matchTitle}, ${t}) >= 0.5)`);
  }
  return where;
}

/** /songs: free text (prefix words, then typos), the protocol's filters, a sort and offset paging. */
export async function searchSongs(q: SongsQuery): Promise<{ hits: Hit[]; more: boolean }> {
  await ensureIndex();
  const db = await getDb();
  const where = filters(q);
  const tokens = searchTokens(q.q);
  let score: SQL | null = null;
  if (tokens.length) {
    const tsq = sql`to_tsquery('simple', ${tokens.map((t) => `${t}:*`).join(" & ")})`;
    const text = tokens.join(" ");
    where.push(sql`(${discoverSong.search} @@ ${tsq} or word_similarity(${text}, ${discoverSong.searchText}) >= ${FUZZY})`);
    score = sql`(case when ${discoverSong.search} @@ ${tsq} then 1 else 0 end) + ts_rank(${discoverSong.search}, ${tsq}) + word_similarity(${text}, ${discoverSong.searchText})`;
  }
  const newest = [sql`${discoverSong.listedAt} desc nulls last`, asc(discoverSong.artist), asc(discoverSong.title)];
  const order =
    q.sort === "title"
      ? [asc(discoverSong.title), asc(discoverSong.artist)]
      : q.sort === "artist"
        ? [asc(discoverSong.artist), asc(discoverSong.title)]
        : q.sort === "new" || !score
          ? newest
          : [desc(score), ...newest];
  if (q.sort === "popular") return popular(where, order, q);
  const rows = await db
    .select({ id: discoverSong.id, song: discoverSong.song })
    .from(discoverSong)
    .where(where.length ? and(...where) : undefined)
    .orderBy(...order)
    .limit(q.limit + 1)
    .offset(q.offset);
  return { hits: rows.slice(0, q.limit).map(toHit), more: rows.length > q.limit };
}

/**
 * sort=popular: best rated first, by the lower bound of the Wilson score interval on the 👍 share
 * (lib/discover/ratings.ts), then the newest-first order. The index is small (hundreds of rows), so it ranks
 * every match's id in memory and reads only the page's songs.
 */
async function popular(where: SQL[], order: SQL[], q: SongsQuery): Promise<{ hits: Hit[]; more: boolean }> {
  const db = await getDb();
  const ids = (await db.select({ id: discoverSong.id }).from(discoverSong).where(where.length ? and(...where) : undefined).orderBy(...order)).map((r) => r.id);
  const ratings = await ratingsFor(ids).catch(() => new Map<string, Rating>());
  const score = new Map(ids.map((id) => [id, wilsonLowerBound(ratings.get(id) ?? { up: 0, down: 0 })]));
  const ranked = [...ids].sort((a, b) => score.get(b)! - score.get(a)!);
  const page = ranked.slice(q.offset, q.offset + q.limit);
  if (!page.length) return { hits: [], more: false };
  const rows = await db.select({ id: discoverSong.id, song: discoverSong.song }).from(discoverSong).where(inArray(discoverSong.id, page));
  const byId = new Map(rows.map((r) => [r.id, r]));
  return { hits: page.flatMap((id) => (byId.has(id) ? [toHit(byId.get(id)!)] : [])), more: ranked.length > q.offset + q.limit };
}

/**
 * /match: the recording that's playing. Exact first: the same normalized artist and title as the game's
 * track keys, within ±2 s. Then a looser pass for spelling differences between apps and sources: similar
 * title and artist (pg_trgm), still within ±2 s, or the same title and artist where the source doesn't know
 * the length.
 */
export async function matchSongs(m: MatchQuery, limit = 25): Promise<Hit[]> {
  await ensureIndex();
  const db = await getDb();
  const a = normalizeArtist(m.artist);
  const t = normalizeTitle(m.title);
  const near = m.durationSec === null ? sql`true` : sql`abs(${discoverSong.durationSec} - ${m.durationSec}) <= ${DURATION_TOLERANCE_SEC}`;
  const sameNames = a ? sql`${discoverSong.matchArtist} = ${a} and ${discoverSong.matchTitle} = ${t}` : sql`${discoverSong.matchTitle} = ${t}`;
  const exact = await db
    .select({ id: discoverSong.id, song: discoverSong.song })
    .from(discoverSong)
    .where(sql`${sameNames} and ${near}`)
    .orderBy(sql`${discoverSong.listedAt} desc nulls last`)
    .limit(limit);
  if (exact.length >= limit) return exact.map(toHit);
  const similar = a
    ? sql`similarity(${discoverSong.matchTitle}, ${t}) >= 0.6 and similarity(${discoverSong.matchArtist}, ${a}) >= 0.6`
    : sql`similarity(${discoverSong.matchTitle}, ${t}) >= 0.75`;
  const loose = await db
    .select({ id: discoverSong.id, song: discoverSong.song })
    .from(discoverSong)
    .where(sql`((${similar} and ${near}) or (${sameNames} and ${discoverSong.durationSec} is null))`)
    .orderBy(sql`similarity(${discoverSong.matchTitle}, ${t}) + similarity(${discoverSong.matchArtist}, ${a}) desc`)
    .limit(limit);
  const seen = new Set(exact.map((r) => r.id));
  return [...exact, ...loose.filter((r) => !seen.has(r.id))].slice(0, limit).map(toHit);
}

/** /suggest: "Artist — Title" for the on-screen keyboard. Prefix words first, then typo'd ones. Two letters minimum. */
export async function suggest(q: string, limit = 10): Promise<string[]> {
  const tokens = searchTokens(q);
  if (fold(q).replace(/ /g, "").length < 2 || !tokens.length) return [];
  await ensureIndex();
  const db = await getDb();
  const tsq = sql`to_tsquery('simple', ${tokens.map((t) => `${t}:*`).join(" & ")})`;
  const text = tokens.join(" ");
  const rows = await db
    .select({ artist: discoverSong.artist, title: discoverSong.title })
    .from(discoverSong)
    .where(sql`${discoverSong.search} @@ ${tsq} or word_similarity(${text}, ${discoverSong.searchText}) >= ${FUZZY}`)
    .orderBy(sql`(case when ${discoverSong.search} @@ ${tsq} then 1 else 0 end) + word_similarity(${text}, ${discoverSong.searchText}) desc`, asc(discoverSong.title))
    .limit(limit * 2);
  const out: string[] = [];
  for (const r of rows) {
    const s = r.artist ? `${r.artist} — ${r.title}` : r.title;
    if (!out.includes(s)) out.push(s);
  }
  return out.slice(0, limit);
}

export type BrowseRow = { id: string; title: string; items: Hit[] };

const ROW_SIZE = 25;

/** /browse: Explore's front page, for players with a guitar in hand. Empty rows are left out. */
export async function browse(): Promise<BrowseRow[]> {
  await ensureIndex();
  const db = await getDb();
  const newest = [sql`${discoverSong.listedAt} desc nulls last`, asc(discoverSong.artist), asc(discoverSong.title)];
  const row = async (id: string, title: string, where: SQL | undefined): Promise<BrowseRow> => {
    const rows = await db
      .select({ id: discoverSong.id, song: discoverSong.song })
      .from(discoverSong)
      .where(where)
      .orderBy(...newest)
      .limit(ROW_SIZE);
    return { id, title, items: rows.map(toHit) };
  };
  const rows = await Promise.all([
    row("new", "New", undefined),
    row("free", "Free songs (CC)", eq(discoverSong.isOpen, true)),
    row("authored", "Hand-made charts", eq(discoverSong.chartOrigin, "authored")),
    row("generated", "Generated charts", eq(discoverSong.chartOrigin, "generated")),
    row("part-guitar", "Guitar", sql`'guitar' = any(${discoverSong.instruments})`),
    row("part-bass", "Bass", sql`'bass' = any(${discoverSong.instruments})`),
    row("part-drums", "Drums", sql`'drums' = any(${discoverSong.instruments})`),
    row("part-vocals", "Vocals", sql`'vocals' = any(${discoverSong.instruments})`),
  ]);
  return rows.filter((r) => r.items.length > 0);
}

/** For the website's Explore search box: the keys ("official:<id>", "community:<id>") of what matches, best first. */
export async function searchKeys(q: string, limit = 200): Promise<string[]> {
  const { hits } = await searchSongs({ q, artist: "", title: "", part: null, difficulty: null, minSec: null, maxSec: null, delivers: null, sort: "relevance", offset: 0, limit });
  return hits.map((h) => h.key);
}
