import { LayoutGrid, List, Search, SlidersHorizontal } from "lucide-react";
import { Loading, SkeletonBlock, SkeletonLine } from "@/components/skeleton";

/**
 * Discover while its listings load: the browser's own chrome (type switch, filter bar), drawn as it will
 * be but inert, with skeletons where the data goes: the tab counts, the result line and a page of cards.
 * Mirrors DiscoverBrowser's markup and spacing; keep the two in step.
 */

const TYPES = ["All", "Songs", "Charts"];
const PAGE_SIZE = 24;

const tab = "eyebrow inline-flex h-9 shrink-0 items-center rounded-none border-b-2 border-transparent px-2 text-[13px] whitespace-nowrap text-white/55";

export default function DiscoverSkeleton() {
  return (
    <Loading label="Loading Discover…">
      <div>
        <div className="flex items-center gap-3 border-b border-white/10 pb-3">
          <span className="keycap hidden min-w-0 px-2 sm:inline-flex">◀</span>
          <div className="flex w-fit items-center gap-1 sm:gap-4">
            {TYPES.map((t, n) => (
              <span key={t} className={n === 0 ? `${tab} border-amber text-white` : tab}>
                {t}
                <span className="ml-1.5 inline-block min-w-[3ch]">
                  <SkeletonBlock className="h-3 w-[2ch]" />
                </span>
              </span>
            ))}
          </div>
          <span className="keycap hidden min-w-0 px-2 sm:inline-flex">▶</span>
        </div>
        <p className="mt-3 max-w-3xl text-sm text-white/60">
          Songs come with their music and play right in Riffover. Charts are notes only, for playing along to your own copy.
        </p>

        <div className="mt-6 flex flex-wrap items-end gap-x-5 gap-y-4">
          <div className="min-w-[14rem] flex-1">
            <span className="eyebrow block text-[10px] text-white/50">Search</span>
            <div className="relative mt-1">
              <Search className="pointer-events-none absolute top-1/2 left-3.5 size-4 -translate-y-1/2 text-white/60" />
              <div className="cut-sm flex h-11 w-full items-center border border-white/15 bg-black/30 pr-9 pl-10 font-mono text-[15px] tracking-[0.02em] text-white/45">
                Title, artist or charter
              </div>
            </div>
          </div>
          <span className="eyebrow inline-flex h-11 items-center gap-2.5 px-1 text-[12px] text-white">
            <span className="keycap min-w-0 px-1.5">
              <SlidersHorizontal className="size-3.5" />
            </span>
            Filters
          </span>
          <div className="flex items-end gap-5">
            <div>
              <span className="eyebrow block text-[10px] text-white/50">Sort</span>
              <div className="cut-sm eyebrow mt-1 flex h-11 min-w-36 items-center border border-white/15 bg-black/30 px-3 text-[12px] text-white">
                <SkeletonBlock className="h-3 w-20" />
              </div>
            </div>
            <div className="flex h-11 items-center gap-1">
              <span className="cut-sm grid size-11 place-items-center bg-white/10 text-amber">
                <LayoutGrid className="size-4" />
              </span>
              <span className="cut-sm grid size-11 place-items-center text-white/55">
                <List className="size-4" />
              </span>
            </div>
          </div>
        </div>

        <p className="eyebrow mt-10 border-b border-white/10 pb-3 text-[11px] text-white/55">
          <SkeletonLine width="14rem" />
        </p>

        <ul className="mt-8 grid grid-cols-2 gap-x-5 gap-y-10 sm:grid-cols-3 sm:gap-x-7 lg:grid-cols-4 2xl:grid-cols-5">
          {Array.from({ length: PAGE_SIZE }, (_, n) => (
            <li key={n}>
              <CardSkeleton />
            </li>
          ))}
        </ul>
      </div>
    </Loading>
  );
}

/**
 * One grid card: the square cover, then the title and meta line at their real line heights. Cards only add
 * a line for what sets them apart from the rest, which most don't, so the skeleton leaves it out.
 */
export function CardSkeleton() {
  return (
    <div>
      <SkeletonBlock className="cut-lg aspect-square w-full" />
      <div className="px-3 pt-3 pb-3">
        <SkeletonLine className="font-display text-xl leading-tight sm:text-2xl" width="80%" />
        <SkeletonLine className="mt-1 text-sm" width="65%" />
      </div>
    </div>
  );
}
