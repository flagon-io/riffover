"use client";

import { LayoutGrid, List, Search, SlidersHorizontal, ThumbsUp, X } from "lucide-react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useEffect, useId, useState, useSyncExternalStore } from "react";
import { searchExplore } from "@/app/explore/actions";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/shadcn/select";
import { Sheet, SheetContent, SheetDescription, SheetFooter, SheetHeader, SheetTitle, SheetTrigger } from "@/components/shadcn/sheet";
import { ToggleGroup, ToggleGroupItem } from "@/components/shadcn/toggle-group";
import {
  activeChips,
  activeCount,
  applyState,
  clearAll,
  clearFilter,
  FILTERS,
  type FilterDef,
  type ExploreState,
  optionCount,
  type Query,
  parseState,
  SORTS,
  toggle,
  toParams,
} from "@/lib/explore/filters";
import { formatLength, formatSize, freeToKeep, kindCopy, type ExploreItem, type ExploreKind, type ExploreSort } from "@/lib/explore/listings";
import { ratingSummary, upPercent } from "@riffover/source/ratings";
import { cn } from "@/lib/utils";
import { Cover, KindTag, originLabel } from "./Bits";
import { differences, listingNorms, type Norms, normLine } from "@/lib/explore/norms";

export const PAGE_SIZE = 24;

const TYPES: { value: "all" | ExploreKind; label: string }[] = [
  { value: "all", label: "All" },
  { value: "song", label: "Songs" },
  { value: "chart", label: "Charts" },
];

/** Under the type switch: what the picked type means. */
const typeNote: Record<"all" | ExploreKind, string> = {
  all: "Songs come with their music and play right in Riffover. Charts are notes only, for playing along to your own copy.",
  song: kindCopy.song.long,
  chart: kindCopy.chart.long,
};

function useWide() {
  return useSyncExternalStore(
    (cb) => {
      const m = window.matchMedia("(min-width: 768px)");
      m.addEventListener("change", cb);
      return () => m.removeEventListener("change", cb);
    },
    () => window.matchMedia("(min-width: 768px)").matches,
    () => true,
  );
}

/**
 * Explore, in the game's console language: a type switch (ALL · SONGS · CHARTS), one filter bar
 * (search, Filters, sort, view), removable chips, and the filter panel, all driven by the filter config
 * (lib/explore/filters.ts). Every choice lives in the address via history.replaceState, so any view
 * can be shared and the back button isn't flooded.
 *
 * The search box asks the server (the same full-text, typo-tolerant search as the official source's API)
 * a moment after typing stops; until it answers, words are matched locally so results never lag a keystroke.
 */
export default function ExploreBrowser({ items }: { items: ExploreItem[] }) {
  const params = useSearchParams();
  const [s, setS] = useState<ExploreState>(() => parseState(new URLSearchParams(params.toString())));
  const [panelOpen, setPanelOpen] = useState(false);
  const wide = useWide();
  const searchId = useId();

  const update = (next: ExploreState) => {
    setS(next);
    const qs = toParams(next).toString();
    window.history.replaceState(null, "", `${window.location.pathname}${qs ? `?${qs}` : ""}`);
  };

  // Server-side search for the current words; matched locally until it answers (or if it can't).
  const q = s.q.trim();
  const [ranked, setRanked] = useState<{ q: string; keys: string[] } | null>(null);
  useEffect(() => {
    if (!q) return;
    let live = true;
    const t = setTimeout(() => {
      searchExplore(q)
        .then((keys) => {
          if (live && keys) setRanked({ q, keys });
        })
        .catch(() => {});
    }, 180);
    return () => {
      live = false;
      clearTimeout(t);
    };
  }, [q]);
  const query: Query & { sort: ExploreSort } = { q: s.q, values: s.values, sort: s.sort, ranked: ranked?.q === q ? ranked.keys : null };

  const results = applyState(items, query);
  // What nearly every result shares is said once, above the list; cards only mention where they differ.
  const norms = listingNorms(results);
  const shared = normLine(norms);
  const pages = Math.max(1, Math.ceil(results.length / PAGE_SIZE));
  const page = Math.min(s.page, pages);
  const shown = results.slice((page - 1) * PAGE_SIZE, page * PAGE_SIZE);
  const chips = activeChips(s);
  const panelCount = activeCount(s);
  const type = (s.values.type?.[0] as ExploreKind | undefined) ?? "all";
  const typeIndex = TYPES.findIndex((t) => t.value === type);
  const setType = (v: "all" | ExploreKind) => update(v === "all" ? clearFilter(s, "type") : { ...s, page: 1, values: { ...s.values, type: [v] } });
  const anything = chips.length > 0 || type !== "all" || s.q.trim() !== "";

  return (
    <div>
      {/* Type quick switch: plain text tabs with an amber underline, between ◀ ▶ keycaps, like the game's tabs. */}
      <div className="flex items-center gap-3 border-b border-white/10 pb-3">
        <button
          type="button"
          className="keycap hidden min-w-0 px-2 sm:inline-flex"
          aria-label="Previous type"
          onClick={() => setType(TYPES[(typeIndex + TYPES.length - 1) % TYPES.length].value)}
        >
          ◀
        </button>
        <ToggleGroup
          type="single"
          value={type}
          onValueChange={(v) => v && setType(v as "all" | ExploreKind)}
          aria-label="Listing type"
          className="gap-1 sm:gap-4"
        >
          {TYPES.map((t) => (
            <ToggleGroupItem
              key={t.value}
              value={t.value}
              className="eyebrow h-9 rounded-none border-b-2 border-transparent px-2 text-[13px] text-white/55 hover:bg-transparent hover:text-white focus-visible:ring-0 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-amber data-[state=on]:border-amber data-[state=on]:bg-transparent data-[state=on]:text-white"
            >
              {t.label}
              <span className="ml-1.5 inline-block min-w-[3ch] text-left text-white/55 tabular-nums" aria-hidden="true">
                {t.value === "all" ? items.length : items.filter((i) => i.kind === t.value).length}
              </span>
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
        <button
          type="button"
          className="keycap hidden min-w-0 px-2 sm:inline-flex"
          aria-label="Next type"
          onClick={() => setType(TYPES[(typeIndex + 1) % TYPES.length].value)}
        >
          ▶
        </button>
      </div>
      <p className="mt-3 max-w-3xl text-sm text-white/60">{typeNote[type]}</p>

      {/* The filter bar: search, Filters, sort, view. One line from tablets up. */}
      <div className="mt-6 flex flex-wrap items-end gap-x-5 gap-y-4">
        <div className="min-w-[14rem] flex-1">
          <label htmlFor={searchId} className="eyebrow text-[10px] text-white/50">
            Search
          </label>
          <div className="group/search relative mt-1">
            <Search className="pointer-events-none absolute top-1/2 left-3.5 size-4 -translate-y-1/2 text-white/60 group-focus-within/search:text-amber" aria-hidden="true" />
            <input
              id={searchId}
              type="search"
              value={s.q}
              onChange={(e) => update({ ...s, q: e.target.value, page: 1 })}
              placeholder="Title, artist or charter"
              autoComplete="off"
              spellCheck={false}
              className="cut-sm h-11 w-full appearance-none border border-white/15 bg-black/30 pr-9 pl-10 font-mono text-[15px] tracking-[0.02em] text-white shadow-none ring-0 transition-colors placeholder:text-white/45 hover:border-white/30 focus:border-amber focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-amber [&::-webkit-search-cancel-button]:hidden"
            />
            {s.q && (
              <button
                type="button"
                onClick={() => update({ ...s, q: "", page: 1 })}
                className="absolute top-1/2 right-2 -translate-y-1/2 p-1 text-white/60 hover:text-white"
                aria-label="Clear the search"
              >
                <X className="size-4" />
              </button>
            )}
          </div>
        </div>

        <Sheet open={panelOpen} onOpenChange={setPanelOpen}>
          <SheetTrigger asChild>
            <button
              type="button"
              className={cn(
                "eyebrow inline-flex h-11 items-center gap-2.5 px-1 text-[12px] text-white hover:text-amber",
                panelCount > 0 && "text-amber",
              )}
              aria-label={panelCount ? `Filters, ${panelCount} on` : "Filters"}
            >
              <span className="keycap min-w-0 px-1.5" aria-hidden="true">
                <SlidersHorizontal className="size-3.5" />
              </span>
              Filters
              {panelCount > 0 && (
                <span className="cut-xs bg-amber px-1.5 py-0.5 font-mono text-[11px] text-ink" aria-hidden="true">
                  {panelCount}
                </span>
              )}
            </button>
          </SheetTrigger>
          <SheetContent
            side={wide ? "right" : "bottom"}
            className={cn(
              "gap-0 border-white/10 bg-night p-0 text-white",
              wide ? "w-full sm:max-w-md" : "max-h-[85dvh] border-t",
              "[&>button:last-child]:top-5 [&>button:last-child]:right-5 [&>button:last-child]:text-white",
            )}
          >
            <SheetHeader className="border-b border-white/10 px-6 pt-6 pb-4">
              <p className="eyebrow text-[11px] text-amber">
                Explore · {results.length} {results.length === 1 ? "listing" : "listings"}
              </p>
              <SheetTitle className="font-display text-4xl leading-none font-normal text-white uppercase">Filters</SheetTitle>
              <SheetDescription className="text-sm text-white/60">Pick any number; the list updates as you go.</SheetDescription>
            </SheetHeader>
            <div className="flex-1 overflow-y-auto px-6">
              {FILTERS.map((f) => (
                <FilterRow key={f.key} f={f} s={s} query={query} items={items} onToggle={(v) => update(toggle(s, f.key, v))} />
              ))}
            </div>
            <SheetFooter className="flex-row items-center justify-between gap-3 border-t border-white/10 px-6 py-4">
              <button
                type="button"
                className="eyebrow text-[12px] text-white/70 hover:text-white disabled:opacity-40"
                disabled={!anything}
                onClick={() => update(clearAll(s))}
              >
                Clear all
              </button>
              <button type="button" onClick={() => setPanelOpen(false)} className="btn btn-primary btn-sm h-10 gap-2">
                Show {results.length} {results.length === 1 ? "listing" : "listings"}
              </button>
            </SheetFooter>
          </SheetContent>
        </Sheet>

        <div className="flex items-end gap-5">
          <div>
            <span className="eyebrow block text-[10px] text-white/50" id={`${searchId}-sort`}>
              Sort
            </span>
            <Select value={s.sort} onValueChange={(v) => update({ ...s, sort: v as ExploreSort, page: 1 })}>
              <SelectTrigger
                aria-labelledby={`${searchId}-sort`}
                className="eyebrow mt-1 h-11 min-w-36 border-white/15 bg-black/30 px-3 text-[12px] text-white shadow-none hover:border-white/30 focus-visible:border-amber focus-visible:ring-0 data-[size=default]:h-11 dark:bg-black/30 dark:hover:bg-black/30 [&_svg]:text-white/60"
              >
                <SelectValue>{SORTS.find((o) => o.value === s.sort)?.label}</SelectValue>
              </SelectTrigger>
              <SelectContent className="border-white/10 bg-popover text-white">
                {SORTS.map((o) => (
                  <SelectItem key={o.value} value={o.value} className="eyebrow text-[12px] focus:bg-amber focus:text-ink focus:[&_svg]:text-ink">
                    {o.label}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
          <ToggleGroup
            type="single"
            value={s.view}
            onValueChange={(v) => v && update({ ...s, view: v as ExploreState["view"] })}
            aria-label="View"
            className="h-11 gap-1"
          >
            {(["grid", "list"] as const).map((v) => (
              <ToggleGroupItem
                key={v}
                value={v}
                aria-label={v === "grid" ? "Grid view" : "List view"}
                className="size-11 text-white/55 hover:bg-white/5 hover:text-white focus-visible:ring-0 focus-visible:outline-2 focus-visible:outline-amber data-[state=on]:bg-white/10 data-[state=on]:text-amber"
              >
                {v === "grid" ? <LayoutGrid /> : <List />}
              </ToggleGroupItem>
            ))}
          </ToggleGroup>
        </div>
      </div>

      {/* Chips: what's on, each one removable, plus Clear all. */}
      {(chips.length > 0 || s.q.trim()) && (
        <ul className="mt-5 flex flex-wrap items-center gap-x-5 gap-y-2" aria-label="Filters that are on">
          {s.q.trim() && (
            <li>
              <Chip label={`Search: “${s.q.trim()}”`} onRemove={() => update({ ...s, q: "", page: 1 })} />
            </li>
          )}
          {chips.map((c) => (
            <li key={`${c.key}:${c.value}`}>
              <Chip label={c.label} onRemove={() => update(toggle(s, c.key, c.value))} />
            </li>
          ))}
          <li>
            <button type="button" onClick={() => update(clearAll(s))} className="eyebrow text-[11px] text-amber underline-offset-4 hover:underline">
              Clear all
            </button>
          </li>
        </ul>
      )}

      <p className="eyebrow mt-10 border-b border-white/10 pb-3 text-[11px] text-white/55" role="status" aria-live="polite">
        <span className="text-amber">{type === "all" ? "Songs and charts" : `${kindCopy[type].label}s`}</span> · {results.length}{" "}
        {results.length === 1 ? "listing" : "listings"}
        {pages > 1 ? ` · page ${page} of ${pages}` : ""}
        {shared.length > 0 && (
          <span className="text-white/60">
            {" "}
            · {shared.join(" · ")} unless marked
          </span>
        )}
      </p>

      {shown.length === 0 ? (
        <EmptyState anything={anything} onClear={() => update(clearAll(s))} />
      ) : s.view === "grid" ? (
        <ul className="mt-8 grid grid-cols-2 gap-x-5 gap-y-10 sm:grid-cols-3 sm:gap-x-7 lg:grid-cols-4 2xl:grid-cols-5">
          {shown.map((i, n) => (
            <li key={`${i.source}:${i.id}`}>
              <GridItem item={i} norms={norms} priority={page === 1 && n < 4} />
            </li>
          ))}
        </ul>
      ) : (
        <ul className="mt-2">
          {shown.map((i) => (
            <li key={`${i.source}:${i.id}`} className="border-b border-white/[0.07]">
              <ListItem item={i} norms={norms} />
            </li>
          ))}
        </ul>
      )}

      {pages > 1 && <Pages page={page} pages={pages} onPage={(p) => update({ ...s, page: p })} />}
    </div>
  );
}

/** One filter group in the panel, like a settings row: label on the left, its options as text toggles; the picked ones sit on the amber band. */
function FilterRow({ f, s, query, items, onToggle }: { f: FilterDef; s: ExploreState; query: Query; items: ExploreItem[]; onToggle: (value: string) => void }) {
  const picked = s.values[f.key] ?? [];
  const id = useId();
  const options = f.options.map((o) => ({ ...o, count: optionCount(items, query, f.key, o.value) }));
  const item = (o: (typeof options)[number]) => (
    <ToggleGroupItem
      key={o.value}
      value={o.value}
      title={o.hint}
      className="band-row eyebrow h-auto min-h-9 w-full justify-between rounded-none px-3 py-2 text-left text-[12px] whitespace-normal text-white/80 [--band-bleed:0px] hover:bg-transparent hover:text-ink focus-visible:ring-0 focus-visible:outline-none data-[state=on]:bg-transparent data-[state=on]:text-ink"
      data-selected={picked.includes(o.value)}
      aria-label={`${o.label}${o.hint ? `, ${o.hint}` : ""}, ${o.count} ${o.count === 1 ? "listing" : "listings"}`}
    >
      <span>{o.label}</span>
      <span className="font-mono text-[11px] opacity-60" aria-hidden="true">
        {o.count}
      </span>
    </ToggleGroupItem>
  );
  return (
    <div role="group" aria-labelledby={id} className="grid gap-2 border-b border-white/10 py-5 sm:grid-cols-[8.5rem_1fr] sm:gap-4">
      <div>
        <p id={id} className="eyebrow pt-2 text-[11px] text-white/55">
          {f.label}
          {f.kind !== "single" && <span className="sr-only"> (pick any)</span>}
        </p>
        {f.hint && <p className="mt-1 hidden text-xs text-white/60 sm:block">{f.hint}</p>}
      </div>
      {f.kind === "single" ? (
        <ToggleGroup type="single" value={picked[0] ?? ""} onValueChange={(v) => onToggle(v || picked[0])} aria-labelledby={id} className="w-full flex-col items-stretch gap-1 pr-3">
          {options.map(item)}
        </ToggleGroup>
      ) : (
        <ToggleGroup
          type="multiple"
          value={picked}
          onValueChange={(v) => {
            const changed = v.find((x) => !picked.includes(x)) ?? picked.find((x) => !v.includes(x));
            if (changed) onToggle(changed);
          }}
          aria-labelledby={id}
          className="w-full flex-col items-stretch gap-1 pr-3"
        >
          {options.map(item)}
        </ToggleGroup>
      )}
    </div>
  );
}

function Chip({ label, onRemove }: { label: string; onRemove: () => void }) {
  return (
    <button type="button" onClick={onRemove} className="group eyebrow inline-flex items-center gap-2 py-1 text-[11px] text-white hover:text-amber" aria-label={`Remove ${label}`}>
      {label}
      <X className="size-3.5 text-white/50 group-hover:text-amber" aria-hidden="true" />
    </button>
  );
}

/** "Artist · 3:17 · 👍 94% · CC BY-SA 3.0", the license green when it's free to keep; the rating only once someone has rated it. */
function MetaLine({ item, className }: { item: ExploreItem; className?: string }) {
  const length = formatLength(item.durationSec);
  const liked = upPercent(item.rating);
  return (
    <p className={cn("truncate text-sm", className)}>
      <span className="opacity-75">{item.artist || "Unknown artist"}</span>
      {length && <span className="opacity-75"> · {length}</span>}
      {liked !== null && (
        <span className="opacity-75" title={ratingSummary(item.rating)}>
          {" · "}
          <ThumbsUp className="inline size-3.5 -translate-y-px" aria-hidden="true" /> {liked}%<span className="sr-only"> liked</span>
        </span>
      )}
      <span className="opacity-75"> · </span>
      <span data-tone className={freeToKeep(item.license.id) ? "text-lane-green" : "opacity-75"}>
        {item.license.name}
      </span>
    </p>
  );
}

/** A grid card: the cover in its own square box, the text below it; the text area lights the amber band on hover and focus. */
function GridItem({ item, norms, priority }: { item: ExploreItem; norms: Norms; priority: boolean }) {
  return (
    <Link href={item.href} className="group block outline-none focus-visible:outline-none">
      <div className="cut-lg relative overflow-hidden outline-offset-3 transition-[outline-color] group-hover:outline-2 group-hover:outline-amber group-focus-visible:outline-2 group-focus-visible:outline-amber">
        <Cover item={item} size="sm" priority={priority} />
        {item.kind !== norms.kind && <KindTag kind={item.kind} className="absolute top-0 left-0" />}
      </div>
      <div className="band-target mt-0 px-3 pt-3 pb-3 [--band-bleed:0px]">
        <h3 className="truncate font-display text-xl leading-tight uppercase sm:text-2xl">{item.title}</h3>
        <MetaLine item={item} className="mt-1" />
        <Differences item={item} norms={norms} className="mt-2" />
      </div>
    </Link>
  );
}

/** A list row, like a row of the game's song list: thumbnail, title, the meta line, what sets it apart, and its size. */
function ListItem({ item, norms }: { item: ExploreItem; norms: Norms }) {
  return (
    <Link href={item.href} className="band-row flex items-center gap-4 py-3 pr-6 outline-none focus-visible:outline-none sm:gap-6">
      <span className="cut-sm w-14 shrink-0 overflow-hidden sm:w-16">
        <Cover item={item} size="sm" />
      </span>
      <span className="min-w-0 flex-1">
        <span className="block truncate font-display text-2xl leading-tight uppercase sm:text-3xl">{item.title}</span>
        <MetaLine item={item} />
        <Differences item={item} norms={norms} className="mt-0.5" />
      </span>
      <span className="flex w-24 shrink-0 flex-col items-end gap-1 text-right">
        {item.kind !== norms.kind && (
          <span data-tone className={cn("eyebrow text-[10px] font-semibold", item.kind === "song" ? "text-lane-green" : "text-lane-blue")}>
            {item.kind === "song" ? "Free song" : "Chart"}
          </span>
        )}
        <span className="font-mono text-[11px] tracking-[0.12em] uppercase opacity-60">{formatSize(item.totalSize)}</span>
      </span>
    </Link>
  );
}

/** Only what sets this listing apart from the rest in view ("Guitar · Expert only · Hand-made chart"); nothing when it's like the others. */
function Differences({ item, norms, className }: { item: ExploreItem; norms: Norms; className?: string }) {
  const diff = differences(item, norms, originLabel);
  if (!diff.length) return null;
  return <span data-tone className={cn("block truncate font-mono text-[10px] tracking-[0.18em] text-amber/80 uppercase", className)}>{diff.join(" · ")}</span>;
}

function EmptyState({ anything, onClear }: { anything: boolean; onClear: () => void }) {
  return (
    <div className="py-20 text-center">
      <p className="font-display text-5xl text-white uppercase">Nothing here</p>
      <p className="mx-auto mt-3 max-w-md text-white/60">
        {anything ? "No listings match all of that. Take a filter off, or start over." : "No listings yet. Check back soon, or share a song of your own."}
      </p>
      {anything && (
        <button type="button" onClick={onClear} className="btn btn-primary btn-sm mt-6 h-10 gap-2">
          Clear all
        </button>
      )}
    </div>
  );
}

/** ◀ 1 2 … 8 ▶, with keycap arrows like the game's pager. */
function Pages({ page, pages, onPage }: { page: number; pages: number; onPage: (p: number) => void }) {
  const near = [...new Set([1, page - 1, page, page + 1, pages])].filter((p) => p >= 1 && p <= pages).sort((a, b) => a - b);
  const go = (p: number) => {
    onPage(p);
    document.getElementById("listings")?.scrollIntoView({ block: "start" });
  };
  return (
    <nav aria-label="Pages" className="mt-14 flex items-center justify-center gap-2 font-mono text-[13px]">
      <button type="button" className="keycap disabled:opacity-30" onClick={() => go(page - 1)} disabled={page <= 1} aria-label="Previous page">
        ◀
      </button>
      {near.map((p, n) => (
        <span key={p} className="flex items-center gap-2">
          {n > 0 && p - near[n - 1] > 1 && <span className="text-white/60" aria-hidden="true">…</span>}
          <button
            type="button"
            onClick={() => go(p)}
            aria-current={p === page ? "page" : undefined}
            aria-label={`Page ${p}`}
            className={cn("min-w-9 border-b-2 px-2 py-1 tracking-[0.14em]", p === page ? "border-amber text-white" : "border-transparent text-white/55 hover:text-white")}
          >
            {p}
          </button>
        </span>
      ))}
      <button type="button" className="keycap disabled:opacity-30" onClick={() => go(page + 1)} disabled={page >= pages} aria-label="Next page">
        ▶
      </button>
    </nav>
  );
}
