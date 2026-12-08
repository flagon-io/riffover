import { catalogFileUrl } from "@/lib/explore/catalog";
import { communityHasAudio } from "@/lib/explore/listings";
import { catalogProtocolSong, communityProtocolSong, type SearchDoc, searchDoc, type SongsQuery } from "@/lib/explore/protocol";
import { type Hit, SongIndex } from "@riffover/source/song-index";
import { getCatalog } from "./catalog";
import { catalogChartParts, communityChartParts } from "./chart-stats";
import { listApproved } from "./submissions";
import { ratingsFor } from "./ratings";

/**
 * Search for Riffover's official source (the API at api.riffover.com/explore and the website's Explore
 * page). The search itself is packages/source's SongIndex, the same code the song server players run
 * answers with; this file feeds it the two things Explore lists, catalog.json and approved community uploads.
 *
 * The index lives in memory, per server instance. At most once a minute it reads both lists again (the
 * catalog fetch is itself cached for ten minutes; chart summaries are cached by sha256), which for a few
 * hundred songs takes milliseconds. A list that can't be read keeps its last songs, so a catalog outage
 * doesn't empty search.
 */

const CHECK_EVERY_MS = 60_000;

type Part = { source: "official" | "community"; docs: SearchDoc[] };

type IndexState = { checkedAt: number; running: Promise<void> | null; parts: Partial<Record<Part["source"], SearchDoc[]>>; index: SongIndex };
const state = globalThis as unknown as { riffoverExploreIndex?: IndexState };
const current = () => (state.riffoverExploreIndex ??= { checkedAt: 0, running: null, parts: {}, index: new SongIndex([]) });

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
    console.error("[explore-search] community listings", e);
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

export type IndexHealth = { official: boolean; community: boolean };
let lastHealth: IndexHealth = { official: true, community: true };

/** Brings the index up to date when it hasn't been checked for a minute (or `force`). Never throws. */
export async function ensureIndex(force = false): Promise<IndexHealth> {
  const s = current();
  if (!force && Date.now() - s.checkedAt < CHECK_EVERY_MS) {
    if (s.running) await s.running;
    return lastHealth;
  }
  s.running ??= (async () => {
    try {
      const [official, community] = await Promise.all([catalogPart().catch(() => null), communityPart()]);
      for (const p of [official, community]) if (p) s.parts[p.source] = p.docs;
      s.index = new SongIndex([...(s.parts.official ?? []), ...(s.parts.community ?? [])]);
      lastHealth = { official: !!official, community: !!community };
      s.checkedAt = Date.now();
    } catch (e) {
      console.error("[explore-search] index", e);
      lastHealth = { official: false, community: false };
      s.checkedAt = Date.now() - CHECK_EVERY_MS + 10_000; // try again in ten seconds
    } finally {
      s.running = null;
    }
  })();
  await s.running;
  return lastHealth;
}

/** The index, brought up to date first when it's due. */
export async function exploreIndex(): Promise<SongIndex> {
  await ensureIndex();
  return current().index;
}

/** Tests: forget when the index was last checked. */
export function resetIndexClock() {
  current().checkedAt = 0;
}

/** Whether a key ("official:<id>", "community:<id>") is listed. Checks again (at most once a minute) before saying no. */
export async function isIndexed(key: string): Promise<boolean> {
  if ((await exploreIndex()).has(key)) return true;
  await ensureIndex(true);
  return current().index.has(key);
}

const votes = (keys: string[]) => ratingsFor(keys);

async function searchSongs(q: SongsQuery): Promise<{ hits: Hit[]; more: boolean }> {
  return (await exploreIndex()).search(q, votes);
}

/** For the website's Explore search box: the keys ("official:<id>", "community:<id>") of what matches, best first. */
export async function searchKeys(q: string, limit = 200): Promise<string[]> {
  const { hits } = await searchSongs({ q, artist: "", title: "", part: null, difficulty: null, minSec: null, maxSec: null, delivers: null, sort: "relevance", offset: 0, limit, ids: [] });
  return hits.map((h) => h.key);
}
