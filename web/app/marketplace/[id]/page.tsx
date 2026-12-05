import type { Metadata } from "next";
import { headers } from "next/headers";
import Link from "next/link";
import { notFound } from "next/navigation";
import { connection } from "next/server";
import { Suspense } from "react";
import { Notice, Spinner } from "@/components/forms";
import { Attribution, FileList, formatDuration } from "@/components/marketplace/Attribution";
import StatusBadge from "@/components/marketplace/StatusBadge";
import { Eyebrow } from "@/components/ui";
import { getCurrentUser, isActiveAdmin } from "@/lib/server/session";
import { canView, getListing, ownerOf } from "@/lib/server/submissions";

export const metadata: Metadata = { title: "Marketplace" };

/** Listings are made at runtime, so there are no ids to prerender; the page renders per request. */
export const instant = false;

export default function ListingPage({ params }: { params: Promise<{ id: string }> }) {
  return (
    <section className="relative overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <div className="pointer-events-none absolute -top-40 left-1/2 h-80 w-[60rem] -translate-x-1/2 rounded-full bg-hot/15 blur-3xl" />
      <div className="relative mx-auto max-w-3xl">
        <Suspense fallback={<Spinner />}>
          <Listing params={params} />
        </Suspense>
        <p className="mt-12">
          <Link href="/marketplace" className="text-sm font-bold uppercase tracking-[0.14em] text-amber hover:text-amber-hot">
            ← Marketplace
          </Link>
        </p>
      </div>
    </section>
  );
}

async function Listing({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  await connection();
  if (!/^[0-9a-f-]{36}$/i.test(id)) notFound();
  const listing = await getListing(id);
  if (!listing) notFound();
  const viewer = listing.status === "approved" ? null : await getCurrentUser(await headers());
  if (!canView(listing, await ownerOf(id), viewer, isActiveAdmin(viewer))) notFound();
  const duration = formatDuration(listing.durationSec);

  return (
    <article>
      <Eyebrow className="text-amber">Marketplace</Eyebrow>
      <h1 className="mt-4 font-display text-5xl uppercase leading-[0.95] sm:text-6xl">{listing.title}</h1>
      <p className="mt-3 text-lg text-white/70">
        {listing.artist}
        {duration ? ` · ${duration}` : ""}
      </p>
      {listing.status !== "approved" && (
        <div className="mt-6 space-y-3">
          <StatusBadge status={listing.status} />
          <Notice>
            {listing.status === "rejected"
              ? `This upload wasn't accepted.${listing.rejectReason ? ` Reviewer's note: ${listing.rejectReason}` : ""}`
              : "Only you and the reviewers can see this page until it's approved."}
          </Notice>
        </div>
      )}
      <div className="mt-8 rounded-2xl border border-white/10 bg-panel/70 p-5 sm:p-8">
        <Attribution l={listing} />
      </div>
      <h2 className="mt-10 text-xl font-bold uppercase tracking-tight">Files</h2>
      <p className="mt-2 text-sm text-white/60">
        {listing.files.some((f) => f.role === "song" || f.role === "guitar")
          ? `Shared under ${listing.license.name}. Keep the credit line with the files if you pass them on.`
          : "Chart only: play along to the song in your own music app."}
      </p>
      <div className="mt-4">
        <FileList l={listing} />
      </div>
    </article>
  );
}
