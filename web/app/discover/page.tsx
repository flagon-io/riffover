import Link from "next/link";
import { connection } from "next/server";
import { Suspense } from "react";
import DiscoverBrowser from "@/components/discover/DiscoverBrowser";
import Unavailable from "@/components/discover/Unavailable";
import { Skeleton } from "@/components/shadcn/skeleton";
import { Button } from "@/components/ui";
import { pageMetadata } from "@/lib/meta";
import { loadMarket } from "@/lib/server/catalog";

export const metadata = pageMetadata({
  path: "/discover",
  title: "Discover",
  description:
    "Free songs with charts for Riffover: the game's catalog and reviewed community uploads, every one openly licensed and credited. Browse, then open any song straight in the game.",
});

export default function Discover() {
  return (
    <>
      <section className="relative overflow-hidden bg-ink px-5 pt-24 sm:pt-32">
        <div className="pointer-events-none absolute -top-48 left-1/2 h-96 w-[70rem] -translate-x-1/2 rounded-full bg-hot/10 blur-3xl" aria-hidden="true" />
        <div className="relative mx-auto max-w-7xl">
          <p className="eyebrow text-amber">
            Songs and charts <span className="text-white/35">·</span> <span className="text-hot">Free songs, free culture</span>
          </p>
          <div className="mt-3 flex flex-wrap items-end justify-between gap-x-10 gap-y-6">
            <h1 className="font-display text-6xl leading-[0.9] uppercase sm:text-8xl lg:text-9xl">Discover</h1>
            <div className="flex flex-wrap gap-3 pb-2">
              <Button href="/discover/upload">Share a song or chart</Button>
              <Button href="/download" variant="ghost">
                Get Riffover
              </Button>
            </div>
          </div>
        </div>
        <div className="relative mx-auto mt-8 max-w-7xl border-t border-white/10 pt-6 pb-2">
          <div className="grid gap-6 md:grid-cols-[minmax(0,1fr)_minmax(0,1fr)] md:gap-12">
            <p className="max-w-2xl text-lg text-white/75">
              Songs you can play in Riffover with no music app at all: the music, the chart and the credits in one download. Every song with audio here is
              under an open license, most of them Creative Commons, so musicians who chose to share their work get credited every time it&apos;s played.
            </p>
            <ol className="grid gap-3 text-sm text-white/65">
              <li className="flex items-baseline gap-3">
                <span className="keycap shrink-0">1</span> Find a song you like and open its page.
              </li>
              <li className="flex items-baseline gap-3">
                <span className="keycap shrink-0">2</span>
                <span>
                  Press <strong className="text-white">Open in Riffover</strong>: the game opens it and asks before downloading.
                </span>
              </li>
              <li className="flex items-baseline gap-3">
                <span className="keycap shrink-0">3</span> Play. The credits go with the song, in the game and in the files.
              </li>
            </ol>
          </div>
        </div>
      </section>
      <section id="listings" className="scroll-mt-20 bg-ink px-5 pt-10 pb-20 sm:pt-14">
        <div className="mx-auto max-w-7xl">
          <Suspense fallback={<ListingsSkeleton />}>
            <Listings />
          </Suspense>
          <p className="mt-16 max-w-3xl border-t border-white/10 pt-6 text-sm text-white/50">
            Catalog songs are picked by the Riffover team from openly licensed releases. Community uploads are shared by players and reviewed before they&apos;re
            listed; audio is only accepted under an open license. Each listing shows its license as given: the ones marked &ldquo;free to download and
            keep&rdquo; are Creative Commons, CC0 or public domain. Keep the credit line with the files if you pass them on.{" "}
            <Link href="/content-policy" className="text-white/70 underline underline-offset-4 hover:text-amber">
              Content policy
            </Link>
          </p>
        </div>
      </section>
    </>
  );
}

async function Listings() {
  await connection();
  const { items, catalogOk, communityOk } = await loadMarket();
  if (items.length === 0 && (!catalogOk || !communityOk)) return <Unavailable />;
  return (
    <>
      {(!catalogOk || !communityOk) && (
        <p role="status" className="mb-8 border-l-2 border-amber bg-amber/5 py-3 pr-4 pl-4 text-sm text-white/80">
          {!catalogOk && !communityOk
            ? "Discover can't be reached right now. Try again in a minute."
            : !catalogOk
              ? "The Riffover catalog can't be reached right now, so only community uploads are listed. Try again in a minute."
              : "Community uploads can't be loaded right now, so only the Riffover catalog is listed."}
        </p>
      )}
      <DiscoverBrowser items={items} />
    </>
  );
}

/** What Discover looks like while it loads: the type switch, the filter bar and a grid of placeholder covers. */
function ListingsSkeleton() {
  return (
    <div aria-busy="true" aria-label="Loading Discover">
      <div className="flex gap-6 border-b border-white/10 pb-3">
        {[0, 1, 2].map((n) => (
          <Skeleton key={n} className="h-9 w-20 rounded-none bg-white/5" />
        ))}
      </div>
      <div className="mt-8 flex gap-5">
        <Skeleton className="h-11 flex-1 rounded-none bg-white/5" />
        <Skeleton className="h-11 w-28 rounded-none bg-white/5" />
        <Skeleton className="h-11 w-32 rounded-none bg-white/5" />
      </div>
      <Skeleton className="mt-10 h-5 w-56 rounded-none bg-white/5" />
      <ul className="mt-8 grid grid-cols-2 gap-x-5 gap-y-10 sm:grid-cols-3 sm:gap-x-7 lg:grid-cols-4 2xl:grid-cols-5">
        {Array.from({ length: 8 }, (_, n) => (
          <li key={n}>
            <Skeleton className="aspect-square w-full rounded-none bg-white/5" />
            <Skeleton className="mt-4 h-6 w-3/4 rounded-none bg-white/5" />
            <Skeleton className="mt-2 h-3 w-1/2 rounded-none bg-white/5" />
          </li>
        ))}
      </ul>
    </div>
  );
}
