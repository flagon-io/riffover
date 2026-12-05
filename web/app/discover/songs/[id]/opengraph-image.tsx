import { listingOg } from "@/components/discover/ListingBody";
import { findCatalogItem } from "@/lib/server/catalog";
import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "A free song in Riffover Discover";
export const size = ogSize;
export const contentType = ogContentType;

export default async function Image({ params }: { params: Promise<{ id: string }> }) {
  const item = await findCatalogItem((await params).id);
  return item ? listingOg(item) : ogImage({ title: "Discover", line: "Free songs with charts for Riffover." });
}
