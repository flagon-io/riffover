import Link from "next/link";
import { connection } from "next/server";
import { Suspense } from "react";
import { Spinner } from "@/components/forms";
import { formatDuration } from "@/components/marketplace/Attribution";
import { Button, Eyebrow } from "@/components/ui";
import { pageMetadata } from "@/lib/meta";
import { listApproved } from "@/lib/server/submissions";

export const metadata = pageMetadata({
  path: "/marketplace",
  title: "Marketplace",
  description: "Songs and charts shared by Riffover players, with full credits. Every upload is reviewed, and audio is only accepted under an open license.",
});

export default function Marketplace() {
  return (
    <>
      <section className="relative overflow-hidden bg-night px-5 pt-20 pb-12 sm:pt-28">
        <div className="pointer-events-none absolute -top-40 left-1/2 h-80 w-[60rem] -translate-x-1/2 rounded-full bg-hot/15 blur-3xl" />
        <div className="relative mx-auto max-w-7xl">
          <Eyebrow className="text-amber">Community uploads</Eyebrow>
          <h1 className="mt-4 font-display text-6xl uppercase leading-[0.95] sm:text-8xl">Marketplace</h1>
          <p className="mt-5 max-w-2xl text-lg text-white/70">
            Charts and freely licensed songs shared by players, each with its credits and license. Everything here was reviewed before it was listed.
            Downloading these in the game isn&apos;t hooked up yet; the game&apos;s Free songs tab has its own picks.
          </p>
          <div className="mt-8 flex flex-col gap-3 sm:flex-row">
            <Button href="/marketplace/upload">Upload a song</Button>
            <Button href="/content-policy" variant="ghost">
              Content policy
            </Button>
          </div>
        </div>
      </section>
      <section className="bg-ink px-5 py-14 sm:py-20">
        <div className="mx-auto max-w-7xl">
          <Suspense fallback={<Spinner />}>
            <Listings />
          </Suspense>
        </div>
      </section>
    </>
  );
}

async function Listings() {
  await connection();
  const listings = await listApproved().catch((e) => {
    console.error("[marketplace]", e);
    return null;
  });
  if (listings === null) return <p className="text-white/60">The marketplace can&apos;t be loaded right now. Try again in a minute.</p>;
  if (listings.length === 0) return <p className="text-white/60">Nothing listed yet. Be the first to share a chart.</p>;
  return (
    <ul className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
      {listings.map((l) => (
        <li key={l.id}>
          <Link href={`/marketplace/${l.id}`} className="group block h-full rounded-2xl border border-white/10 bg-panel/60 p-6 transition-colors hover:border-amber/50">
            <p className="text-xs font-bold uppercase tracking-[0.16em] text-white/50">{l.files.some((f) => f.role === "song" || f.role === "guitar") ? "Song + chart" : "Chart only"}</p>
            <h2 className="mt-3 text-2xl font-bold uppercase leading-tight tracking-tight group-hover:text-amber">{l.title}</h2>
            <p className="mt-1 text-white/70">{l.artist}</p>
            <p className="mt-4 text-sm text-white/50">
              Chart by {l.chartAuthor} · {l.license.name}
              {formatDuration(l.durationSec) ? ` · ${formatDuration(l.durationSec)}` : ""}
            </p>
          </Link>
        </li>
      ))}
    </ul>
  );
}
