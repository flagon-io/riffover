import { headers } from "next/headers";
import Link from "next/link";
import { connection } from "next/server";
import { Loading, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { listFollows } from "@/lib/server/profiles";
import { getCurrentUser } from "@/lib/server/session";
import {
  BOARD_SORTS,
  type BoardEntry,
  type BoardSort,
  boardTotals,
  difficultyLabel,
  instrumentLabel,
  leaderboard,
  type RankedChartInfo,
  songBoards,
} from "@/lib/server/scores";
import { cn } from "@/lib/utils";
import { DEVICE_LABEL, formatAccuracy, formatDate, formatScore } from "./format";
import ReportButton from "./ReportButton";

/**
 * A song's leaderboards on its Discover page: one board per ranked part (instrument and difficulty), each
 * player's best verified score. Every filter lives in the URL (?part=guitar.expert&controller=guitar&sort=accuracy
 * &scope=friends), so a view can be shared and the page stays server-rendered.
 */

export type BoardParams = { part?: string; controller?: string; modifier?: string; sort?: string; scope?: string };

const CONTROLLERS = ["guitar", "drums", "keyboard", "mixed"] as const;
const MODIFIERS = { strict: "Strict timing", "no-fail-off": "Fail on" } as const;

/**
 * A part's id in the URL: "guitar.expert", or with the fingerprint's start when a song has two ranked charts for the
 * same part (an admin ranked a regenerated chart beside the old one).
 */
function partKeys(boards: RankedChartInfo[]) {
  const count = new Map<string, number>();
  for (const b of boards) count.set(`${b.instrument}.${b.difficulty}`, (count.get(`${b.instrument}.${b.difficulty}`) ?? 0) + 1);
  return new Map(boards.map((b) => {
    const k = `${b.instrument}.${b.difficulty}`;
    return [b.fingerprint, count.get(k)! > 1 ? `${k}.${b.fingerprint.slice(0, 8)}` : k];
  }));
}

function hrefWith(base: string, params: BoardParams, change: Partial<BoardParams>) {
  const next = { ...params, ...change };
  const q = new URLSearchParams();
  for (const [k, v] of Object.entries(next)) if (v) q.set(k, v);
  const s = q.toString();
  return `${base}${s ? `?${s}` : ""}#leaderboard`;
}

function Section({ children, aside }: { children: React.ReactNode; aside?: React.ReactNode }) {
  return (
    <section id="leaderboard" className="mt-16 scroll-mt-24 sm:mt-20">
      <div className="flex flex-wrap items-end justify-between gap-4 border-b border-white/10 pb-3">
        <div>
          <p className="eyebrow text-[11px] text-amber">Verified scores</p>
          <h2 className="mt-1 font-display text-3xl uppercase sm:text-4xl">Leaderboard</h2>
        </div>
        {aside}
      </div>
      <div className="mt-6">{children}</div>
    </section>
  );
}

/** Usernames of the viewer's friends (people they follow who follow them back). */
async function friendUsernames(viewerId: string) {
  const people = await listFollows(viewerId, "following");
  return new Set(people.filter((p) => p.mutual).map((p) => p.username));
}

export async function SongLeaderboard({ songRef, base, searchParams }: { songRef: string; base: string; searchParams: Promise<BoardParams> }) {
  await connection();
  const params = await searchParams;
  const boards = await songBoards(songRef);
  if (boards.length === 0)
    return (
      <Section>
        <p className="max-w-2xl text-white/60">
          This chart doesn&apos;t have a leaderboard yet. Boards are for catalog songs and approved Discover charts the server can re-judge; see{" "}
          <Link href="/docs/accounts-and-scores" className="text-amber underline-offset-4 hover:underline">
            how verified scores work
          </Link>
          .
        </p>
      </Section>
    );
  const keys = partKeys(boards);
  const partKey = (b: RankedChartInfo) => keys.get(b.fingerprint)!;
  const board = boards.find((b) => partKey(b) === params.part) ?? boards.find((b) => b.instrument === "guitar" && b.difficulty === "expert") ?? boards[boards.length - 1];
  const viewer = await getCurrentUser(await headers());
  const sort: BoardSort = (BOARD_SORTS as readonly string[]).includes(params.sort ?? "") ? (params.sort as BoardSort) : "score";
  const device = (CONTROLLERS as readonly string[]).includes(params.controller ?? "") ? params.controller! : null;
  const modifier = params.modifier === "strict" || params.modifier === "no-fail-off" ? params.modifier : null;
  const friends = params.scope === "friends" && !!viewer;
  const [entries, totals, friendSet] = await Promise.all([
    leaderboard(board.fingerprint, { viewerId: viewer?.id, friends, device, modifier, sort, limit: 50 }),
    boardTotals(board.fingerprint),
    viewer ? friendUsernames(viewer.id) : Promise.resolve(new Set<string>()),
  ]);
  const clean: BoardParams = { part: params.part ? partKey(board) : undefined, controller: device ?? undefined, modifier: modifier ?? undefined, sort: sort === "score" ? undefined : sort, scope: friends ? "friends" : undefined };

  return (
    <Section
      aside={
        <p className="font-mono text-[12px] tracking-[0.14em] text-white/55 uppercase">
          {formatScore(totals.plays)} plays · {formatScore(totals.players)} players
        </p>
      }
    >
      <FilterBar boards={boards} board={board} params={clean} base={base} signedIn={!!viewer} keys={keys} />
      <BoardTable entries={entries} viewerUsername={viewer?.username ?? null} friends={friendSet} signedIn={!!viewer} />
      {entries.length === 0 && (
        <p className="border-b border-white/[0.08] py-6 text-white/60">
          {friends ? "None of your friends has a verified score here yet." : "No verified scores with these filters yet. Play it in Riffover while signed in and yours lands here."}
        </p>
      )}
    </Section>
  );
}

function FilterLink({ href, active, children }: { href: string; active: boolean; children: React.ReactNode }) {
  return (
    <Link
      href={href}
      scroll={false}
      aria-current={active ? "true" : undefined}
      className={cn(
        "inline-flex h-8 items-center px-2.5 font-mono text-[11px] font-semibold tracking-[0.14em] uppercase whitespace-nowrap transition-colors",
        active ? "bg-amber text-ink" : "text-white/60 hover:bg-white/[0.06] hover:text-white",
      )}
    >
      {children}
    </Link>
  );
}

function Group({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="flex flex-wrap items-center gap-1" role="group" aria-label={label}>
      <span className="eyebrow mr-1 text-[10px] text-white/35">{label}</span>
      {children}
    </div>
  );
}

function FilterBar({ boards, board, params, base, signedIn, keys }: { boards: RankedChartInfo[]; board: RankedChartInfo; params: BoardParams; base: string; signedIn: boolean; keys: Map<string, string> }) {
  return (
    <nav aria-label="Leaderboard filters" className="flex flex-wrap items-center gap-x-6 gap-y-2 border-y border-white/10 bg-white/[0.02] px-3 py-2">
      <Group label="Part">
        {boards.map((b) => (
          <FilterLink key={b.fingerprint} href={hrefWith(base, params, { part: keys.get(b.fingerprint) })} active={b.fingerprint === board.fingerprint}>
            {boards.some((o) => o.instrument !== b.instrument) ? `${instrumentLabel(b.instrument)} ` : ""}
            {difficultyLabel(b.difficulty)}
            {keys.get(b.fingerprint)!.split(".").length > 2 && <span className="ml-1 opacity-60">{b.fingerprint.slice(0, 4)}</span>}
          </FilterLink>
        ))}
      </Group>
      <Group label="Controller">
        <FilterLink href={hrefWith(base, params, { controller: undefined })} active={!params.controller}>
          Any
        </FilterLink>
        {CONTROLLERS.map((c) => (
          <FilterLink key={c} href={hrefWith(base, params, { controller: c })} active={params.controller === c}>
            {DEVICE_LABEL[c]}
          </FilterLink>
        ))}
      </Group>
      <Group label="Runs">
        <FilterLink href={hrefWith(base, params, { modifier: undefined })} active={!params.modifier}>
          All
        </FilterLink>
        {Object.entries(MODIFIERS).map(([k, label]) => (
          <FilterLink key={k} href={hrefWith(base, params, { modifier: k })} active={params.modifier === k}>
            {label}
          </FilterLink>
        ))}
      </Group>
      <Group label="Sort">
        {BOARD_SORTS.map((s) => (
          <FilterLink key={s} href={hrefWith(base, params, { sort: s === "score" ? undefined : s })} active={(params.sort ?? "score") === s}>
            {s}
          </FilterLink>
        ))}
      </Group>
      {signedIn && (
        <Group label="Who">
          <FilterLink href={hrefWith(base, params, { scope: undefined })} active={!params.scope}>
            Everyone
          </FilterLink>
          <FilterLink href={hrefWith(base, params, { scope: "friends" })} active={params.scope === "friends"}>
            Friends
          </FilterLink>
        </Group>
      )}
    </nav>
  );
}

const th = "eyebrow py-3 pr-4 text-left text-[10px] font-semibold text-white/40";

export function BoardTable({
  entries,
  viewerUsername,
  friends,
  signedIn,
}: {
  entries: BoardEntry[];
  viewerUsername: string | null;
  friends: Set<string>;
  signedIn: boolean;
}) {
  if (entries.length === 0) return null;
  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-[40rem] border-collapse text-sm">
        <caption className="sr-only">Each player&apos;s best verified score</caption>
        <thead>
          <tr className="border-b border-white/10">
            <th scope="col" className={cn(th, "w-12")}>
              #
            </th>
            <th scope="col" className={th}>
              Player
            </th>
            <th scope="col" className={cn(th, "text-right")}>
              Score
            </th>
            <th scope="col" className={cn(th, "text-right")}>
              Accuracy
            </th>
            <th scope="col" className={cn(th, "text-right")}>
              Notes
            </th>
            <th scope="col" className={cn(th, "text-right")} title="Extra presses that played nothing: overstrums, and taps that hit no note">
              Ghosts
            </th>
            <th scope="col" className={cn(th, "hidden md:table-cell")}>
              Controller
            </th>
            <th scope="col" className={cn(th, "hidden sm:table-cell")}>
              Date
            </th>
            {signedIn && (
              <th scope="col" className={cn(th, "w-16")}>
                <span className="sr-only">Report</span>
              </th>
            )}
          </tr>
        </thead>
        <tbody>
          {entries.map((e) => {
            const me = viewerUsername !== null && e.username === viewerUsername;
            const friend = !me && friends.has(e.username);
            return (
              <tr key={e.id} className={cn("border-b border-white/[0.08]", me && "bg-amber/[0.08] shadow-[inset_3px_0_0_var(--color-amber)]", friend && "bg-white/[0.03]")}>
                <td className="py-3 pr-4 font-display text-xl leading-none text-white/80">{e.rank}</td>
                <td className="py-3 pr-4">
                  <Link href={`/u/${e.username}`} className="font-semibold text-white hover:text-amber">
                    {e.displayName}
                  </Link>
                  {me && <span className="eyebrow ml-2 text-[9px] text-amber">You</span>}
                  {friend && <span className="eyebrow ml-2 text-[9px] text-white/50">Friend</span>}
                  {e.noFail && <span className="eyebrow ml-2 text-[9px] text-white/35" title="Played with NO FAIL on">No fail</span>}
                </td>
                <td className="py-3 pr-4 text-right font-display text-xl leading-none tabular-nums">{formatScore(e.score)}</td>
                <td className="py-3 pr-4 text-right tabular-nums">
                  {formatAccuracy(e.accuracy)}
                  {e.fullCombo && (
                    <span className="eyebrow ml-2 bg-lane-green/15 px-1.5 py-0.5 text-[9px] text-lane-green" title="Full combo: every note hit, no overstrums">
                      FC
                    </span>
                  )}
                </td>
                <td className="py-3 pr-4 text-right tabular-nums text-white/75">
                  {formatScore(e.hits)}/{formatScore(e.notes)}
                  {e.misses > 0 && <span className="ml-1 text-white/40">({e.misses} missed)</span>}
                </td>
                <td className="py-3 pr-4 text-right tabular-nums text-white/60">{e.overstrums + e.ghostInputs}</td>
                <td className="hidden py-3 pr-4 text-white/60 md:table-cell">{DEVICE_LABEL[e.device] ?? e.device}</td>
                <td className="hidden py-3 pr-4 whitespace-nowrap text-white/50 sm:table-cell">{formatDate(e.playedAt)}</td>
                {signedIn && <td className="py-3">{!me && <ReportButton playId={e.id} />}</td>}
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

/** The leaderboard while it loads: the heading, a filter bar and rows at their real height. */
export function LeaderboardSkeleton() {
  return (
    <section className="mt-16 sm:mt-20">
      <div className="flex flex-wrap items-end justify-between gap-4 border-b border-white/10 pb-3">
        <div>
          <p className="eyebrow text-[11px] text-amber">Verified scores</p>
          <h2 className="mt-1 font-display text-3xl uppercase sm:text-4xl">Leaderboard</h2>
        </div>
      </div>
      <Loading label="Loading the leaderboard…" className="mt-6">
        <div className="flex h-12 items-center gap-6 border-y border-white/10 px-3">
          <SkeletonLine className="h-8 text-[11px]" width="40%" />
        </div>
        {Array.from({ length: 6 }, (_, i) => (
          <div key={i} className="flex h-[49px] items-center gap-6 border-b border-white/[0.08]">
            <SkeletonText>
              <span className="font-display text-xl">10</span>
            </SkeletonText>
            <SkeletonLine className="flex-1 text-sm" width="35%" />
          </div>
        ))}
      </Loading>
    </section>
  );
}
