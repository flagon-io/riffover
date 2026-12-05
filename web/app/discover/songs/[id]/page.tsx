import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { ListingBody, ListingFrame, listingMetadata } from "@/components/discover/ListingBody";
import ListingSkeleton from "@/components/discover/ListingSkeleton";
import { findCatalogItem, getCatalog } from "@/lib/server/catalog";
import Unavailable from "@/components/discover/Unavailable";
import { type BoardParams, LeaderboardSkeleton, SongLeaderboard } from "@/components/scores/Leaderboard";

/** Catalog songs come from catalog.json at runtime (cached for ten minutes), so the page renders per id. */
export const instant = false;

export async function generateMetadata({ params }: { params: Promise<{ id: string }> }): Promise<Metadata> {
  const { id } = await params;
  const item = await findCatalogItem(id);
  if (!item) return { title: "Discover" };
  return listingMetadata(item);
}

type Props = { params: Promise<{ id: string }>; searchParams: Promise<BoardParams> };

export default function CatalogSongPage({ params, searchParams }: Props) {
  return (
    <ListingFrame>
      <Suspense fallback={<ListingSkeleton />}>
        <Song params={params} searchParams={searchParams} />
      </Suspense>
    </ListingFrame>
  );
}

async function Song({ params, searchParams }: Props) {
  const { id } = await params;
  const item = await findCatalogItem(id);
  if (item)
    return (
      <>
        <ListingBody item={item} />
        <Suspense fallback={<LeaderboardSkeleton />}>
          <SongLeaderboard songRef={`official:${id}`} base={`/discover/songs/${id}`} searchParams={searchParams} />
        </Suspense>
      </>
    );
  // The catalog can't be read right now: that's not a missing song.
  if (!(await getCatalog())) return <Unavailable />;
  notFound();
}
