import type { ReactNode } from "react";
import { Loading, SkeletonBlock, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { kindCopy } from "@/lib/discover/listings";
import { statCellClass } from "./Bits";
import { priceClause } from "@/lib/server/price";

/**
 * A listing page while it loads (catalog songs and uploads alike): the hero's square cover and its
 * column of title, stats and buttons, then the difficulty, credits and files sections, each at the
 * real thing's size. Mirrors ListingBody and Listing.tsx; keep them in step.
 */
export default function ListingSkeleton() {
  return (
    <Loading as="article" label="Loading the listing…">
      <div className="grid gap-8 md:grid-cols-[minmax(0,5fr)_minmax(0,7fr)] md:gap-12 lg:gap-16">
        <SkeletonBlock className="cut-xl aspect-square w-full self-start" />
        <div className="min-w-0 md:pt-2">
          <SkeletonLine className="eyebrow" width="14rem" />
          <SkeletonLine className="mt-3 font-display text-5xl leading-[0.92] sm:text-7xl" width="70%" />
          <SkeletonLine className="mt-3 text-xl font-semibold" width="40%" />
          <div className="mt-8 grid grid-cols-2 gap-y-4 border-y border-white/10 py-4 sm:flex sm:items-end">
            {[
              ["4ch", "3ch"],
              ["5ch", "6ch"],
              ["6ch", "8ch"],
              ["9ch", "7ch"],
              ["3ch", "18ch"],
            ].map(([value, label], n) => (
              <div key={value + label} className={statCellClass(n)}>
                <SkeletonLine className="eyebrow text-[10px]" width={label} />
                <SkeletonLine className="font-display text-2xl leading-none sm:text-3xl" width={value} />
              </div>
            ))}
          </div>
          <p className="mt-5 text-sm">
            <SkeletonText>
              <span className="eyebrow mr-2 text-[10px]">{kindCopy.song.label}</span>
              {kindCopy.song.long}
            </SkeletonText>
          </p>
          <SkeletonBlock className="mt-5 h-[27px] w-72 max-w-full" />
          <div className="mt-8">
            <div className="flex flex-wrap items-center gap-3">
              <SkeletonBlock className="cut h-14 w-60" />
              <SkeletonBlock className="cut h-14 w-52" />
            </div>
            <p className="mt-4 max-w-xl text-sm">
              <SkeletonText>
                The game opens the song and asks before it downloads anything (00.0 MB). Don&apos;t have Riffover? Download it: {priceClause()}, on Windows for now. Nothing
                happened? Start Riffover once after installing, then press the button again; your browser may ask before it opens the app.
              </SkeletonText>
            </p>
          </div>
        </div>
      </div>
      <div className="grid gap-x-16 lg:grid-cols-2">
        <Section>
          <SkeletonLine className="eyebrow" width="10rem" />
          <ul className="mt-3">
            {[0, 1, 2, 3].map((n) => (
              <li key={n} className="flex items-center gap-4 border-b border-white/10 py-3">
                <SkeletonLine className="w-36 font-display text-3xl leading-none sm:w-48 sm:text-4xl" width="80%" />
                <div className="flex-1">
                  <SkeletonBlock className="h-1.5 max-w-56" />
                  <SkeletonLine className="mt-1.5 font-mono text-[11px]" width="6rem" />
                </div>
              </li>
            ))}
          </ul>
        </Section>
        <Section>
          <SkeletonLine className="border-l-2 border-white/10 pl-4 text-lg font-semibold" width="85%" />
          <dl className="mt-6">
            {[0, 1, 2, 3].map((n) => (
              <div key={n} className="grid gap-1 border-b border-white/[0.08] py-3 sm:grid-cols-[11rem_1fr] sm:gap-6">
                <SkeletonLine className="eyebrow pt-0.5 text-[10px]" width="5rem" />
                <SkeletonLine width="60%" />
              </div>
            ))}
          </dl>
        </Section>
      </div>
      <Section>
        <SkeletonLine className="mb-4 text-sm" width="28rem" />
        <ul className="border-t border-white/10">
          {[0, 1].map((n) => (
            <li key={n} className="grid grid-cols-[1fr_auto] items-baseline gap-x-6 border-b border-white/[0.08] py-3 sm:grid-cols-[14rem_1fr_auto]">
              <SkeletonLine className="font-semibold" width="8rem" />
              <SkeletonLine className="hidden font-mono text-[11px] sm:block" width="16rem" />
              <SkeletonLine className="font-mono text-[12px]" width="4rem" />
            </li>
          ))}
        </ul>
      </Section>
    </Loading>
  );
}

/** A section's header (eyebrow and Anton title over a rule), as in Listing.tsx. */
function Section({ children }: { children: ReactNode }) {
  return (
    <section className="mt-16 sm:mt-20">
      <div className="border-b border-white/10 pb-3">
        <SkeletonLine className="eyebrow text-[11px]" width="7rem" />
        <SkeletonLine className="mt-1 font-display text-3xl sm:text-4xl" width="12rem" />
      </div>
      <div className="mt-6">{children}</div>
    </section>
  );
}
