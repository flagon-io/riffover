import type { Metadata } from "next";
import Link from "next/link";
import { connection } from "next/server";
import { type ReactNode, Suspense } from "react";
import { compact, formatAccuracy, formatDate, formatScore } from "@/components/scores/format";
import { Loading, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { pageMetadata } from "@/lib/meta";
import { difficultyLabel, instrumentLabel, latestPlays, siteStats, songHref, TRENDING_PERIODS, type TrendingPeriod, trendingSongs } from "@/lib/server/scores";
import { cn } from "@/lib/utils";
import { weeklyBoard } from "@/lib/server/weekly";
import { HeroBackdrop } from "@/components/PageHero";

export const metadata: Metadata = pageMetadata({
  path: "/leaderboards",
  title: "Leaderboards",
  description: "Verified Riffover scores: what's being played, the newest runs and every song's leaderboard. The server re-judges each run from its inputs.",
  image: "/opengraph-image",
});

/** Live numbers; renders per request. */
export const instant = false;

type Params = { period?: string; instrument?: string };

const INSTRUMENTS = ["guitar", "bass", "rhythm", "keys", "drums"] as const;
/*
 * Each list holds a fixed number of fixed-height rows, and reserves room for all of them even when it has fewer (or
 * none), so the skeletons below can be exactly its size and nothing moves when the numbers arrive.
 */
type List = { rows: number; rowHeight: number };
const TRENDING: List = { rows: 10, rowHeight: 56 };
const LATEST: List = { rows: 12, rowHeight: 68 };
const listHeight = (l: List) => ({ minHeight: l.rows * l.rowHeight });
const rowHeight = (l: List) => ({ height: l.rowHeight });
const PERIOD_LABEL: Record<TrendingPeriod, string> = { week: "This week", month: "This month", year: "This year", all: "All time" };

export default function LeaderboardsPage({ searchParams }: { searchParams: Promise<Params> }) {
  return (
    <section className="relative isolate bg-night px-5 pt-12 pb-24 sm:pt-16">
      <HeroBackdrop glow="scores" seed={11} className="inset-x-0 top-0 h-[30rem]" />
      <div className="mx-auto max-w-6xl">
        <p className="eyebrow text-[11px] text-amber">Verified scores</p>
        <h1 className="mt-2 font-display text-5xl leading-[0.95] uppercase sm:text-7xl">Leaderboards</h1>
        <p className="mt-4 max-w-2xl text-white/70">
          Every score here was re-judged by our server from the run&apos;s inputs, never taken on the game&apos;s word. Each song&apos;s board is on its Explore page.{" "}
          <Link href="/docs/accounts-and-scores" className="text-amber underline decoration-amber/50 underline-offset-4 hover:decoration-amber">
            How it works
          </Link>{" "}
          ·{" "}
          <Link href="/fair-play" className="text-amber underline decoration-amber/50 underline-offset-4 hover:decoration-amber">
            Fair play
          </Link>
        </p>
        <Suspense fallback={<TotalsSkeleton />}>
          <Totals />
        </Suspense>
        <Suspense fallback={<ThisWeekSkeleton />}>
          <ThisWeek />
        </Suspense>
        <div className="mt-14 grid gap-x-12 gap-y-14 lg:grid-cols-[minmax(0,7fr)_minmax(0,5fr)]">
          <Suspense fallback={<ListSkeleton title="Trending" list={TRENDING} filters={<FiltersSkeleton />} />}>
            <Trending searchParams={searchParams} />
          </Suspense>
          <Suspense fallback={<ListSkeleton title="Latest runs" list={LATEST} />}>
            <Latest />
          </Suspense>
        </div>
      </div>
    </section>
  );
}

const tilesClass = "mt-10 grid grid-cols-2 border-t border-l border-white/10 sm:grid-cols-4 lg:grid-cols-7";
const tileClass = "border-r border-b border-white/10 px-4 py-4";
const TILE_LABELS = ["Players", "Runs", "Charts", "Notes hit", "Full combos", "Hours played", "Total score"];

async function Totals() {
  await connection();
  const s = await siteStats();
  const values = [s.players, s.plays, s.charts, s.notesHit, s.fullCombos, s.hoursPlayed, s.totalScore];
  return (
    <dl className={tilesClass}>
      {TILE_LABELS.map((label, i) => (
        <div key={label} className={tileClass}>
          <dt className="eyebrow text-[10px] text-white/60">{label}</dt>
          <dd className="mt-2 font-display text-3xl leading-none tabular-nums" title={formatScore(values[i])}>
            {compact(values[i])}
          </dd>
        </div>
      ))}
    </dl>
  );
}

function TotalsSkeleton() {
  return (
    <Loading label="Loading totals…" className={tilesClass}>
      {TILE_LABELS.map((label) => (
        <div key={label} className={tileClass}>
          <SkeletonText>
            <span className="eyebrow text-[10px]">{label}</span>
          </SkeletonText>
          <SkeletonLine className="mt-2 font-display text-3xl leading-none" width="4ch" />
        </div>
      ))}
    </Loading>
  );
}

const WEEK: List = { rows: 5, rowHeight: 48 };
const weekClass = "mt-14 grid gap-x-12 gap-y-6 lg:grid-cols-[minmax(0,5fr)_minmax(0,7fr)]";
const weekTitleClass = "mt-2 font-display text-4xl leading-none uppercase sm:text-5xl";
const weekNote = "One free song for everyone, Monday to Monday. Your best run on any part counts. In the game it's on the PLAY page.";

/** This week's song (lib/weekly.ts), with the week's top runs. Holds its place when the song list can't be read. */
async function ThisWeek() {
  await connection();
  const week = await weeklyBoard(WEEK.rows);
  return (
    <section className={weekClass} aria-label="This week's song">
      <div>
        <p className="eyebrow text-[11px] text-amber">This week&apos;s song</p>
        <h2 className={weekTitleClass}>
          {week ? (
            <Link href={`/explore/songs/${week.song.id}`} className="hover:text-amber">
              {week.song.title}
            </Link>
          ) : (
            "Back soon"
          )}
        </h2>
        <p className="mt-2 text-white/60">{week ? week.song.artist : "The song list can't be read right now."}</p>
        <p className="mt-4 max-w-md text-white/70">{weekNote}</p>
      </div>
      <ol style={listHeight(WEEK)} className="border-t border-white/10">
        {week?.entries.map((e) => (
          <li key={e.id} style={rowHeight(WEEK)} className="grid grid-cols-[2rem_minmax(0,1fr)_auto_auto] items-center gap-x-4 border-b border-white/[0.08]">
            <span className="font-display text-xl leading-none text-white/60">{e.rank}</span>
            <Link href={`/u/${e.username}`} className="truncate font-semibold hover:text-amber">
              {e.displayName}
            </Link>
            <span className="font-mono text-[11px] tracking-[0.12em] text-white/60 uppercase">
              {instrumentLabel(e.instrument)} {difficultyLabel(e.difficulty)}
            </span>
            <span className="text-right font-display text-xl leading-none tabular-nums">{formatScore(e.score)}</span>
          </li>
        ))}
        {!week?.entries.length && <li className="py-4 text-white/60">No runs yet this week. Play it signed in and yours is first.</li>}
      </ol>
    </section>
  );
}

function ThisWeekSkeleton() {
  return (
    <Loading label="Loading this week's song…" className={weekClass}>
      <div>
        <SkeletonLine className="text-[11px]" width="10rem" />
        <SkeletonLine className={weekTitleClass} width="60%" />
        <SkeletonLine className="mt-2" width="6rem" />
        <p className="mt-4 max-w-md">
          <SkeletonText>{weekNote}</SkeletonText>
        </p>
      </div>
      <div style={listHeight(WEEK)} className="border-t border-white/10">
        {Array.from({ length: WEEK.rows }, (_, n) => (
          <div key={n} style={rowHeight(WEEK)} className="flex items-center border-b border-white/[0.08]">
            <SkeletonLine className="font-semibold" width="50%" />
          </div>
        ))}
      </div>
    </Loading>
  );
}

function Heading({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="border-b border-white/10 pb-3">
      <h2 className="font-display text-3xl uppercase sm:text-4xl">{title}</h2>
      {children}
    </div>
  );
}

const tabClass = "cut-xs inline-flex h-8 items-center px-2.5 font-mono text-[11px] font-semibold tracking-[0.14em] uppercase whitespace-nowrap transition-colors";
const filtersClass = "mt-3 flex flex-wrap gap-x-6 gap-y-2";
const tabsClass = "flex flex-wrap gap-1";

function Tab({ href, active, children }: { href: string; active: boolean; children: ReactNode }) {
  return (
    <Link
      href={href}
      scroll={false}
      aria-current={active ? "true" : undefined}
      className={cn(tabClass, active ? "bg-amber text-ink" : "text-white/60 hover:bg-white/[0.06] hover:text-white")}
    >
      {children}
    </Link>
  );
}

const href = (p: Params) => {
  const q = new URLSearchParams();
  if (p.period && p.period !== "week") q.set("period", p.period);
  if (p.instrument) q.set("instrument", p.instrument);
  const s = q.toString();
  return `/leaderboards${s ? `?${s}` : ""}`;
};

async function Trending({ searchParams }: { searchParams: Promise<Params> }) {
  await connection();
  const params = await searchParams;
  const period: TrendingPeriod = (TRENDING_PERIODS as readonly string[]).includes(params.period ?? "") ? (params.period as TrendingPeriod) : "week";
  const instrument = (INSTRUMENTS as readonly string[]).includes(params.instrument ?? "") ? params.instrument! : null;
  const rows = await trendingSongs(period, instrument, TRENDING.rows);
  return (
    <section>
      <Heading title="Trending">
        <nav aria-label="Trending filters" className={filtersClass}>
          <div className={tabsClass} role="group" aria-label="Period">
            {TRENDING_PERIODS.map((p) => (
              <Tab key={p} href={href({ period: p, instrument: instrument ?? undefined })} active={p === period}>
                {PERIOD_LABEL[p]}
              </Tab>
            ))}
          </div>
          <div className={tabsClass} role="group" aria-label="Instrument">
            <Tab href={href({ period })} active={!instrument}>
              All
            </Tab>
            {INSTRUMENTS.map((i) => (
              <Tab key={i} href={href({ period, instrument: i })} active={i === instrument}>
                {instrumentLabel(i)}
              </Tab>
            ))}
          </div>
        </nav>
      </Heading>
      {rows.length === 0 ? (
        <div style={listHeight(TRENDING)}>
          <p className="border-b border-white/[0.08] py-5 text-white/60">No verified runs in this period yet.</p>
        </div>
      ) : (
        <ol style={listHeight(TRENDING)}>
          {rows.map((r, i) => {
            const to = songHref(r.songRef);
            return (
              <li key={`${r.songRef}-${r.title}`} style={rowHeight(TRENDING)} className="grid grid-cols-[2.5rem_minmax(0,1fr)_auto] items-center gap-x-4 border-b border-white/[0.08]">
                <span className="font-display text-2xl leading-none text-white/60">{i + 1}</span>
                <p className="min-w-0 truncate font-semibold">
                  {to ? (
                    <Link href={`${to}#leaderboard`} className="hover:text-amber">
                      {r.title}
                    </Link>
                  ) : (
                    r.title
                  )}
                  <span className="font-normal text-white/60"> · {r.artist}</span>
                </p>
                <p className="text-right font-mono text-[11px] tracking-[0.12em] text-white/60 uppercase">
                  {formatScore(r.plays)} runs · {formatScore(r.players)} players
                </p>
              </li>
            );
          })}
        </ol>
      )}
    </section>
  );
}

async function Latest() {
  await connection();
  const plays = await latestPlays(LATEST.rows);
  return (
    <section>
      <Heading title="Latest runs">
        <p className="mt-3 flex h-8 items-center font-mono text-[11px] tracking-[0.14em] text-white/60 uppercase">Newest verified scores on ranked charts</p>
      </Heading>
      {plays.length === 0 ? (
        <div style={listHeight(LATEST)}>
          <p className="border-b border-white/[0.08] py-5 text-white/60">No verified runs yet.</p>
        </div>
      ) : (
        <ul style={listHeight(LATEST)}>
          {plays.map((v) => {
            const to = songHref(v.songRef);
            return (
              <li key={v.id} style={rowHeight(LATEST)} className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 border-b border-white/[0.08]">
                <div className="min-w-0">
                  <p className="truncate font-semibold">
                    <Link href={`/u/${v.username}`} className="hover:text-amber">
                      {v.displayName}
                    </Link>
                    <span className="font-normal text-white/60"> on </span>
                    {to ? (
                      <Link href={`${to}#leaderboard`} className="hover:text-amber">
                        {v.title}
                      </Link>
                    ) : (
                      v.title
                    )}
                  </p>
                  <p className="mt-0.5 font-mono text-[11px] tracking-[0.12em] text-white/60 uppercase">
                    {instrumentLabel(v.instrument)} {difficultyLabel(v.difficulty)} · {formatDate(v.playedAt)}
                  </p>
                </div>
                <div className="text-right">
                  <p className="font-display text-2xl leading-none tabular-nums">{formatScore(v.score)}</p>
                  <p className="mt-1 text-[12px] tabular-nums text-white/60">
                    {formatAccuracy(v.accuracy)}
                    {v.fullCombo && <span className="eyebrow ml-1.5 bg-lane-green/15 px-1 py-0.5 text-[9px] text-lane-green">FC</span>}
                  </p>
                </div>
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}

/** The Trending filters as bars: the same tabs in the same wrapping rows, so the list starts where it will. */
function FiltersSkeleton() {
  const groups = [TRENDING_PERIODS.map((p) => PERIOD_LABEL[p]), ["All", ...INSTRUMENTS.map(instrumentLabel)]];
  return (
    <div aria-hidden="true" className={filtersClass}>
      {groups.map((labels) => (
        <div key={labels[0]} className={tabsClass}>
          {labels.map((l) => (
            <span key={l} className={tabClass}>
              <SkeletonText>{l}</SkeletonText>
            </span>
          ))}
        </div>
      ))}
    </div>
  );
}

function ListSkeleton({ title, list, filters }: { title: string; list: List; filters?: ReactNode }) {
  return (
    <section>
      <Heading title={title}>{filters ?? <div className="mt-3 h-8" />}</Heading>
      <Loading label={`Loading ${title.toLowerCase()}…`}>
        {Array.from({ length: list.rows }, (_, n) => (
          <div key={n} style={rowHeight(list)} className="flex items-center border-b border-white/[0.08]">
            <SkeletonLine className="font-semibold" width="60%" />
          </div>
        ))}
      </Loading>
    </section>
  );
}
