import { connection } from "next/server";
import { listingOg } from "@/components/discover/ListingBody";
import { fromCommunity } from "@/lib/discover/listings";
import { ogContentType, ogImage, ogSize } from "@/lib/og";
import { getListing } from "@/lib/server/submissions";

export const alt = "A song in Riffover Discover";
export const size = ogSize;
export const contentType = ogContentType;

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Approved uploads only: anything else gets the plain Discover card, so a pending title never leaks. */
export default async function Image({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  await connection();
  const listing = UUID.test(id) ? await getListing(id).catch(() => null) : null;
  // The cover is served through a signed redirect on this site; the card uses a generated cover instead.
  if (listing?.status === "approved") return listingOg({ ...fromCommunity(listing), coverUrl: null });
  return ogImage({ title: "Discover", line: "Free songs with charts for Riffover." });
}
