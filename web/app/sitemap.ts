import type { MetadataRoute } from "next";
import { listDocs } from "@/lib/docs";
import { categories } from "@/lib/shop";
import { pages, site } from "@/lib/site";

export default function sitemap(): MetadataRoute.Sitemap {
  return [
    { url: site.url, changeFrequency: "weekly", priority: 1 },
    ...pages.map((p) => ({ url: `${site.url}${p.href}`, changeFrequency: "monthly" as const, priority: 0.7 })),
    { url: `${site.url}/content-policy`, changeFrequency: "yearly" as const, priority: 0.3 },
    ...listDocs().map((d) => ({ url: `${site.url}/docs/${d.slug}`, changeFrequency: "monthly" as const, priority: 0.5 })),
    ...categories.map((c) => ({ url: `${site.url}${c.href}`, changeFrequency: "weekly" as const, priority: 0.6 })),
  ];
}
