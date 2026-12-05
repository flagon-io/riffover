import type { MetadataRoute } from "next";
import { site } from "@/lib/site";

/**
 * Crawlers skip the API, auth endpoints, file uploads, admin and settings (signed-in only: a crawler only ever
 * gets the sign-in redirect). Pages that shouldn't rank but are linked
 * from the site (sign-in, sign-up, the upload form) stay crawlable on purpose: they carry
 * noindex, and a crawler has to fetch a page to see that.
 */
export default function robots(): MetadataRoute.Robots {
  return {
    rules: { userAgent: "*", allow: "/", disallow: ["/api/", "/auth/", "/uploads/", "/admin/", "/settings"] },
    sitemap: `${site.url}/sitemap.xml`,
  };
}
