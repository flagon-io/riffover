import { cacheLife } from "next/cache";
import { CATALOG_ID, CATALOG_URL, type Catalog, catalogFileUrl, parseCatalog } from "@/lib/explore/catalog";
import { fromCatalog, fromCommunity, type ExploreItem, mergeListings } from "@/lib/explore/listings";
import { catalogChartParts, communityChartParts } from "./chart-stats";
import { env } from "./env";
import { type Listing, listApproved } from "./submissions";

/**
 * The game's catalog.json, fetched on the server and cached: pages that list it are prerendered and
 * refreshed in the background every ten minutes, so a new catalog shows up without a deploy. Null when
 * it can't be fetched or read; Explore then lists community uploads only.
 */
export async function getCatalog(): Promise<Catalog | null> {
  "use cache";
  cacheLife({ stale: 300, revalidate: 600, expire: 86_400 });
  try {
    const res = await fetch(CATALOG_URL, { headers: { accept: "application/json" } });
    if (!res.ok) {
      console.error("[catalog] fetch", res.status);
      return null;
    }
    return parseCatalog(await res.json());
  } catch (e) {
    console.error("[catalog]", e);
    return null;
  }
}

/**
 * Approved community uploads, cached for ten minutes (for the sitemap). Empty when the database can't be reached,
 * and quietly empty for a production build with no database configured (a local `next build`), where there are no
 * uploads to list.
 */
export async function getApprovedForSitemap(): Promise<Pick<ExploreItem, "href" | "listedAt">[]> {
  "use cache";
  cacheLife({ stale: 300, revalidate: 600, expire: 86_400 });
  if (env.isProd() && !env.databaseUrl()) return [];
  try {
    return (await listApproved()).map((l) => fromCommunity(l)).map((i) => ({ href: i.href, listedAt: i.listedAt }));
  } catch (e) {
    console.error("[sitemap] community listings", e);
    return [];
  }
}

/** A catalog song as a listing, with its chart's parts and note counts. */
export async function catalogItem(catalog: Catalog, song: Catalog["songs"][number]): Promise<ExploreItem> {
  const parts = await catalogChartParts(catalogFileUrl(catalog.base, song.files.chart), song.files.chart.sha256);
  return fromCatalog(song, catalog.base, parts, catalog.updated);
}

/** A catalog song's listing by id, or null when there's no such song (or the catalog can't be read). */
export async function findCatalogItem(id: string): Promise<ExploreItem | null> {
  if (!CATALOG_ID.test(id)) return null;
  const catalog = await getCatalog();
  const song = catalog?.songs.find((s) => s.id === id);
  return catalog && song ? catalogItem(catalog, song) : null;
}

/** An approved upload as a listing, with its chart's parts and note counts. */
export async function communityItem(l: Listing): Promise<ExploreItem> {
  const sha = l.files.find((f) => f.role === "chart" || f.role === "package")?.sha256;
  return fromCommunity(l, sha && l.status === "approved" ? await communityChartParts(l.id, sha) : null);
}

/** Everything Explore lists. `catalogOk` is false when catalog.json couldn't be read (community uploads still list). */
export async function loadExplore(): Promise<{ items: ExploreItem[]; catalogOk: boolean; communityOk: boolean }> {
  const [catalog, community] = await Promise.all([
    getCatalog(),
    listApproved().catch((e) => {
      console.error("[explore]", e);
      return null;
    }),
  ]);
  const official = catalog ? await Promise.all(catalog.songs.map((s) => catalogItem(catalog, s))) : [];
  const shared = community ? await Promise.all(community.map(communityItem)) : [];
  return { items: mergeListings(official, shared), catalogOk: !!catalog, communityOk: !!community };
}
