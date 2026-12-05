import type { Metadata } from "next";
import { site } from "./site";

/**
 * A page's metadata, with Open Graph and Twitter fields of its own: a child page that leaves openGraph out
 * inherits the home page's title and URL, so its shared link would look like the home page.
 * The share image comes from the page's opengraph-image.tsx.
 */
export function pageMetadata({ path, title, description }: { path: string; title: string; description: string }): Metadata {
  const full = `${title} · ${site.name}`;
  return {
    title,
    description,
    alternates: { canonical: path },
    // Open Graph titles get the layout's title template (" · Riffover"); Twitter titles don't.
    openGraph: { title, description, url: path, siteName: site.name, type: "website", locale: "en_US" },
    twitter: { card: "summary_large_image", title: full, description },
  };
}
