import type { Metadata } from "next";
import { freeToKeep, keepBadgeText, type MarketItem } from "@/lib/discover/listings";
import { JsonLd, breadcrumbs, musicRecording } from "@/lib/jsonld";
import { pageMetadata } from "@/lib/meta";
import { listingOgImage } from "@/lib/og";
import { sourceLabel } from "./Bits";
import EscBack from "./EscBack";
import { Credits, Difficulties, FileTable, ListingHero } from "./Listing";

/** Title, description and share card text for a listing page (catalog or community); the image comes from the route's opengraph-image.tsx. */
export function listingMetadata(item: MarketItem): Metadata {
  const keep = freeToKeep(item.license.id) ? " Free to download and keep." : "";
  const base = pageMetadata({
    path: item.href,
    title: `${item.title} by ${item.artist}`,
    description: `Play “${item.title}” by ${item.artist} in Riffover: ${item.kind === "song" ? "music, chart and credits in one download" : "a chart to play along to"}. ${item.license.name}.${keep}`,
  });
  return { ...base, openGraph: { ...base.openGraph, type: "music.song" } };
}

/** The share card for a listing. */
export function listingOg(item: MarketItem) {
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
export function ListingBody({ item }: { item: MarketItem }) {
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
            { name: "Discover", path: "/discover" },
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
    <section className="relative overflow-hidden bg-ink px-5 pt-24 pb-24 sm:px-8 sm:pt-28">
      <div className="pointer-events-none absolute -top-48 left-1/2 h-96 w-[70rem] -translate-x-1/2 rounded-full bg-hot/10 blur-3xl" aria-hidden="true" />
      <div className="relative mx-auto max-w-[76rem]">
        <EscBack />
        <div className="mt-8 border-t border-white/10 pt-10">{children}</div>
      </div>
    </section>
  );
}
