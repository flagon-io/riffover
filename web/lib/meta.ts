import type { Metadata } from "next";
import { site } from "./site";

/**
 * A page's metadata, with Open Graph and Twitter fields of its own: a child page that leaves openGraph out
 * inherits the home page's title and URL, so its shared link would look like the home page.
 *
 * The share image comes from the page's own opengraph-image.tsx. A page without one shares with no image at
 * all (its openGraph replaces the parent's whole, images included), so it passes `image`: another route's
 * card, e.g. "/shop/opengraph-image". Don't pass it on a page with its own file: config wins over the file.
 */
export function pageMetadata({
  path,
  title,
  description,
  image,
}: {
  path: string;
  title: string;
  description: string;
  image?: string;
}): Metadata {
  const full = `${title} · ${site.name}`;
  const images = image ? [{ url: image, width: 1200, height: 630, alt: full }] : undefined;
  return {
    title,
    description,
    alternates: { canonical: path },
    // Open Graph titles get the layout's title template (" · Riffover"); Twitter titles don't.
    openGraph: { title, description, url: path, siteName: site.name, type: "website", locale: "en_US", ...(images && { images }) },
    twitter: { card: "summary_large_image", title: full, description, ...(images && { images }) },
  };
}
