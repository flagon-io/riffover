import type { Metadata } from "next";
import { freeToKeep, keepBadgeText, type ExploreItem } from "@/lib/explore/listings";
import { JsonLd, breadcrumbs, musicRecording } from "@/lib/jsonld";
import { pageMetadata } from "@/lib/meta";
import { listingOgImage } from "@/lib/og";
import { sourceLabel } from "./Bits";
import EscBack from "./EscBack";
import { Credits, Difficulties, FileTable, ListingHero } from "./Listing";
import { HeroBackdrop } from "@/components/PageHero";

/** Title, description and share card text for a listing page (catalog or community); the image comes from the route's opengraph-image.tsx. */
export function listingMetadata(item: ExploreItem): Metadata {
  const keep = freeToKeep(item.license.id) ? " Free to download and keep." : "";
  const base = pageMetadata({
    path: item.href,
    title: `${item.title} by ${item.artist}`,
    description: `Play “${item.title}” by ${item.artist} in Riffover: ${item.kind === "song" ? "music, chart and credits in one download" : "a chart to play along to"}. ${item.license.name}.${keep}`,
  });
  return { ...base, openGraph: { ...base.openGraph, type: "music.song" } };
}

/** The share card for a listing. */
export function listingOg(item: ExploreItem) {
  const keep = freeToKeep(item.license.id);
  return listingOgImage({
    title: item.title,
    artist: item.artist,
    eyebrow: `${item.kind === "song" ? "Free song" : "Chart"} · ${sourceLabel(item.source)}`,
    license: item.license.name,
    keep: keep ? keepBadgeText(keep) : null,
    coverUrl: item.coverUrl,
  });
}

/** A listing page's body, for catalog songs and approved uploads alike. */
export function ListingBody({ item }: { item: ExploreItem }) {
  return (
    <article>
      <ListingHero item={item} />
      <div className="grid gap-x-16 lg:grid-cols-2">
        <Difficulties item={item} />
        <Credits item={item} />
      </div>
      <FileTable item={item} />
      <JsonLd
        data={[
          musicRecording(item),
          breadcrumbs([
            { name: "Explore", path: "/explore" },
            { name: item.title, path: item.href },
          ]),
        ]}
      />
    </article>
  );
}

/** The frame around a listing page: the stage background, a back link like the game's ESC hint. */
export function ListingFrame({ children }: { children: React.ReactNode }) {
  return (
    <section className="relative isolate overflow-hidden bg-ink px-5 pt-24 pb-24 sm:px-8 sm:pt-28">
      <HeroBackdrop glow="explore" base="ink" seed={7} className="inset-x-0 top-0 h-[34rem]" />
      <div className="relative mx-auto max-w-[76rem]">
        <EscBack />
        <div className="mt-8 border-t border-white/10 pt-10">{children}</div>
      </div>
    </section>
  );
}
