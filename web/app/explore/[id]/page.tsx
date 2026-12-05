import type { Metadata } from "next";
import { headers } from "next/headers";
import { notFound } from "next/navigation";
import { connection } from "next/server";
import { Suspense } from "react";
import { Notice } from "@/components/forms";
import { Attribution, FileList, formatDuration } from "@/components/discover/Attribution";
import { ListingBody, ListingFrame, listingMetadata } from "@/components/discover/ListingBody";
import ListingSkeleton from "@/components/discover/ListingSkeleton";
import StatusBadge from "@/components/discover/StatusBadge";
import { type BoardParams, LeaderboardSkeleton, SongLeaderboard } from "@/components/scores/Leaderboard";
import { fromCommunity } from "@/lib/discover/listings";
import { communityItem } from "@/lib/server/catalog";
import { withListingRating } from "@/lib/server/ratings";
import { getCurrentUser, isActiveAdmin } from "@/lib/server/session";
import { canView, getListing, ownerOf } from "@/lib/server/submissions";

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Approved uploads get a full title, description and share card; anything else stays a plain "Explore" page, unindexed. */
export async function generateMetadata({ params }: { params: Promise<{ id: string }> }): Promise<Metadata> {
  const { id } = await params;
  await connection();
  const listing = UUID.test(id) ? await getListing(id).catch(() => null) : null;
  if (!listing || listing.status !== "approved") return { title: "Explore", robots: { index: false } };
  return listingMetadata(fromCommunity(listing));
}

/** Listings are made at runtime, so there are no ids to prerender; the page renders per request. */
export const instant = false;

type Props = { params: Promise<{ id: string }>; searchParams: Promise<BoardParams> };

export default function ListingPage({ params, searchParams }: Props) {
  return (
    <ListingFrame>
      <Suspense fallback={<ListingSkeleton />}>
        <Listing params={params} searchParams={searchParams} />
      </Suspense>
    </ListingFrame>
  );
}

async function Listing({ params, searchParams }: Props) {
  const { id } = await params;
  await connection();
  if (!UUID.test(id)) notFound();
  const listing = await getListing(id);
  if (!listing) notFound();
  if (listing.status === "approved")
    return (
      <>
        <ListingBody item={await withListingRating(await communityItem(listing))} />
        <Suspense fallback={<LeaderboardSkeleton />}>
          <SongLeaderboard songRef={`community:${id}`} base={`/explore/${id}`} searchParams={searchParams} />
        </Suspense>
      </>
    );

  // Pending or rejected: only the uploader and reviewers get this far.
  const viewer = await getCurrentUser(await headers());
  if (!canView(listing, await ownerOf(id), viewer, isActiveAdmin(viewer))) notFound();
  const duration = formatDuration(listing.durationSec);
  return (
    <article className="max-w-3xl">
      <p className="eyebrow text-amber">Explore · {listing.status === "rejected" ? "Not accepted" : "Waiting for review"}</p>
      <h1 className="mt-3 font-display text-5xl leading-[0.95] sm:text-6xl">{listing.title}</h1>
      <p className="mt-3 text-lg text-white/70">
        {listing.artist}
        {duration ? ` · ${duration}` : ""}
      </p>
      <div className="mt-6 space-y-3">
        <StatusBadge status={listing.status} />
        <Notice>
          {listing.status === "rejected"
            ? `This upload wasn't accepted.${listing.rejectReason ? ` Reviewer's note: ${listing.rejectReason}` : ""} Copyright is the most common reason: audio has to be your own work or openly licensed. A chart on its own is welcome for any song.`
            : "Only you and the reviewers can see this page until it's approved."}
        </Notice>
      </div>
      <div className="mt-8 border-y border-white/10 py-6">
        <Attribution l={listing} />
      </div>
      <h2 className="mt-10 font-display text-3xl uppercase">Files</h2>
      <div className="mt-4">
        <FileList l={listing} />
      </div>
    </article>
  );
}
