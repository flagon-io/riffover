import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { Spinner } from "@/components/forms";
import { ListingBody, ListingFrame, listingMetadata } from "@/components/discover/ListingBody";
import { findCatalogItem } from "@/lib/server/catalog";

/** Catalog songs come from catalog.json at runtime (cached for ten minutes), so the page renders per id. */
export const instant = false;

export async function generateMetadata({ params }: { params: Promise<{ id: string }> }): Promise<Metadata> {
  const { id } = await params;
  const item = await findCatalogItem(id);
  if (!item) return { title: "Discover" };
  return listingMetadata(item);
}

export default function CatalogSongPage({ params }: { params: Promise<{ id: string }> }) {
  return (
    <ListingFrame>
      <Suspense fallback={<Spinner />}>
        <Song params={params} />
      </Suspense>
    </ListingFrame>
  );
}

async function Song({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const item = await findCatalogItem(id);
  if (!item) notFound();
  return <ListingBody item={item} />;
}
