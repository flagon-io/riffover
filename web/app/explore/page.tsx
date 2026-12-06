import Link from "next/link";
import { connection } from "next/server";
import { Suspense } from "react";
import ExploreBrowser from "@/components/explore/ExploreBrowser";
import ExploreSkeleton from "@/components/explore/ExploreSkeleton";
import Unavailable from "@/components/explore/Unavailable";
import { Button } from "@/components/ui";
import { JsonLd, breadcrumbs } from "@/lib/jsonld";
import { pageMetadata } from "@/lib/meta";
import { searchKey } from "@/lib/explore/filters";
import { loadExplore } from "@/lib/server/catalog";
import { ratingsOrEmpty } from "@/lib/server/ratings";
import { HeroBackdrop } from "@/components/PageHero";

export const metadata = pageMetadata({
  path: "/explore",
  title: "Explore",
  description:
    "Free songs with charts for Riffover: the game's catalog and reviewed community uploads, every one openly licensed and credited. Browse, then open any song straight in the game.",
});

export default function Explore() {
  return (
    <>
      <section className="relative isolate overflow-hidden bg-ink px-5 pt-24 sm:px-8 sm:pt-32">
        <HeroBackdrop glow="explore" base="ink" seed={3} />
        <div className="relative mx-auto max-w-[76rem]">
          <p className="eyebrow text-amber">
            Songs and charts <span className="text-white/55">·</span> <span className="text-hot">Free songs, free culture</span>
          </p>
          <div className="mt-3 flex flex-wrap items-end justify-between gap-x-10 gap-y-6">
            <h1 className="font-display text-6xl leading-[0.9] uppercase sm:text-8xl lg:text-9xl">Explore</h1>
            <div className="flex flex-wrap gap-3 pb-2">
              <Button href="/explore/upload">Share a song or chart</Button>
              <Button href="/download" variant="ghost">
                Get Riffover
              </Button>
            </div>
          </div>
        </div>
        <div className="relative mx-auto mt-8 max-w-[76rem] border-t border-white/10 pt-6 pb-2">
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
      <section id="listings" aria-labelledby="listings-title" className="scroll-mt-20 bg-ink px-5 pt-10 pb-20 sm:px-8 sm:pt-14">
        <div className="mx-auto max-w-[76rem]">
          <h2 id="listings-title" className="sr-only">
            Songs and charts
          </h2>
          <Suspense fallback={<ExploreSkeleton />}>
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
      <JsonLd data={[breadcrumbs([{ name: "Explore", path: "/explore" }])]} />
    </>
  );
}

async function Listings() {
  await connection();
  const { items: listed, catalogOk, communityOk } = await loadExplore();
  const ratings = await ratingsOrEmpty(listed.map(searchKey));
  const items = listed.map((i) => ({ ...i, rating: ratings.get(searchKey(i)) }));
  if (items.length === 0 && (!catalogOk || !communityOk)) return <Unavailable />;
  return (
    <>
      {(!catalogOk || !communityOk) && (
        <p role="status" className="cut cut-flush-tl mb-8 border-l-2 border-amber bg-amber/5 py-3 pr-4 pl-4 text-sm text-white/80">
          {!catalogOk && !communityOk
            ? "Explore can't be reached right now. Try again in a minute."
            : !catalogOk
              ? "The Riffover catalog can't be reached right now, so only community uploads are listed. Try again in a minute."
              : "Community uploads can't be loaded right now, so only the Riffover catalog is listed."}
        </p>
      )}
      <ExploreBrowser items={items} />
    </>
  );
}
