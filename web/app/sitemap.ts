import type { MetadataRoute } from "next";
import { releases } from "@/lib/changelog";
import { listDocs } from "@/lib/docs";
import { categories } from "@/lib/shop";
import { pages, site } from "@/lib/site";
import { getApprovedForSitemap, getCatalog } from "@/lib/server/catalog";

const date = (iso: string | null | undefined) => (iso && !Number.isNaN(Date.parse(iso)) ? new Date(iso) : undefined);
const newest = (...dates: (Date | undefined)[]) =>
  dates.reduce<Date | undefined>((a, d) => (d && (!a || d > a) ? d : a), undefined);

/**
 * Every public, indexable page: the main pages, the content policy, the docs, the shop, and a listing page per
 * catalog song and approved community upload (both cached for ten minutes). lastModified is set only where we
 * know it: the catalog's own date, an upload's listing date, the newest release. Sign-in, account, upload and
 * admin pages are left out (they're noindex), and so are the draft Privacy and Terms.
 */
export default async function sitemap(): Promise<MetadataRoute.Sitemap> {
  const [catalog, community] = await Promise.all([getCatalog(), getApprovedForSitemap()]);
  const catalogUpdated = date(catalog?.updated);
  const communityDates = community.map((c) => date(c.listedAt));
  const discoverUpdated = newest(catalogUpdated, ...communityDates);
  const released = newest(...releases.map((r) => date(r.date)));
  const lastModified: Partial<Record<string, Date>> = { "/discover": discoverUpdated, "/changelog": released };

  return [
    { url: site.url, changeFrequency: "weekly", priority: 1 },
    ...pages.map((p) => ({ url: `${site.url}${p.href}`, lastModified: lastModified[p.href], changeFrequency: "weekly" as const, priority: 0.8 })),
    { url: `${site.url}/content-policy`, changeFrequency: "yearly" as const, priority: 0.3 },
    { url: `${site.url}/leaderboards`, changeFrequency: "daily" as const, priority: 0.6 },
    { url: `${site.url}/fair-play`, changeFrequency: "yearly" as const, priority: 0.3 },
    ...listDocs().map((d) => ({ url: `${site.url}/docs/${d.slug}`, changeFrequency: "monthly" as const, priority: 0.6 })),
    ...categories.map((c) => ({ url: `${site.url}${c.href}`, changeFrequency: "monthly" as const, priority: 0.5 })),
    ...(catalog?.songs ?? []).map((s) => ({
      url: `${site.url}/discover/songs/${s.id}`,
      lastModified: catalogUpdated,
      changeFrequency: "monthly" as const,
      priority: 0.6,
    })),
    ...community.map((c, i) => ({ url: `${site.url}${c.href}`, lastModified: communityDates[i], changeFrequency: "monthly" as const, priority: 0.5 })),
  ];
}
