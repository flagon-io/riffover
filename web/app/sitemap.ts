import type { MetadataRoute } from "next";
import { listDocs } from "@/lib/docs";
import { categories } from "@/lib/shop";
import { pages, site } from "@/lib/site";
import { getApprovedForSitemap, getCatalog } from "@/lib/server/catalog";

/** Every page, plus a listing page per catalog song and approved community upload (both cached for ten minutes). */
export default async function sitemap(): Promise<MetadataRoute.Sitemap> {
  const [catalog, community] = await Promise.all([getCatalog(), getApprovedForSitemap()]);
  const updated = catalog?.updated && !Number.isNaN(Date.parse(catalog.updated)) ? new Date(catalog.updated) : undefined;
  return [
    { url: site.url, changeFrequency: "weekly", priority: 1 },
    ...pages.map((p) => ({ url: `${site.url}${p.href}`, changeFrequency: "monthly" as const, priority: 0.7 })),
    { url: `${site.url}/content-policy`, changeFrequency: "yearly" as const, priority: 0.3 },
    ...listDocs().map((d) => ({ url: `${site.url}/docs/${d.slug}`, changeFrequency: "monthly" as const, priority: 0.5 })),
    ...categories.map((c) => ({ url: `${site.url}${c.href}`, changeFrequency: "weekly" as const, priority: 0.6 })),
    ...(catalog?.songs ?? []).map((s) => ({ url: `${site.url}/discover/songs/${s.id}`, lastModified: updated, changeFrequency: "monthly" as const, priority: 0.5 })),
    ...community.map((c) => ({
      url: `${site.url}${c.href}`,
      lastModified: c.listedAt ? new Date(c.listedAt) : undefined,
      changeFrequency: "monthly" as const,
      priority: 0.4,
    })),
  ];
}
