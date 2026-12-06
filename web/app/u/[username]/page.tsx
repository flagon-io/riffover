import type { Metadata } from "next";
import { headers } from "next/headers";
import Link from "next/link";
import { notFound, permanentRedirect } from "next/navigation";
import { connection } from "next/server";
import { type ReactNode, Suspense } from "react";
import { BadgeRow } from "@/components/badges/Badges";
import FollowButton from "@/components/scores/FollowButton";
import { compact, DEVICE_LABEL, formatAccuracy, formatDate, formatMonth, formatPlayTime, formatScore } from "@/components/scores/format";
import ReportButton from "@/components/scores/ReportButton";
import Avatar from "@/components/settings/Avatar";
import { Loading, SkeletonBlock, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { refreshGravatarLater } from "@/lib/server/avatars";
import { findProfile, followState } from "@/lib/server/profiles";
import { difficultyLabel, instrumentLabel, type PlayView, profileStats, songHref } from "@/lib/server/scores";
import { getCurrentUser } from "@/lib/server/session";
import { cn } from "@/lib/utils";
import { HeroBackdrop } from "@/components/PageHero";

/** Profiles are made at runtime; the page renders per request. */
export const instant = false;

type Props = { params: Promise<{ username: string }> };

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { username } = await params;
  await connection();
  const found = await findProfile(decodeURIComponent(username)).catch(() => null);
  if (found?.kind !== "found") return { title: "Player", robots: { index: false } };
  const p = found.profile;
  return {
    title: `${p.displayName} (@${p.username})`,
    description: p.isPublic ? (p.bio ?? `${p.displayName}'s Riffover profile: verified scores, personal bests and stats.`) : `${p.displayName} on Riffover.`,
    alternates: { canonical: `/u/${p.username}` },
    robots: p.isPublic ? undefined : { index: false },
  };
}

export default function ProfilePage({ params }: Props) {
  return (
    <section className="relative isolate bg-night px-5 pt-12 pb-24 sm:pt-16">
      <HeroBackdrop glow="scores" seed={43} className="inset-x-0 top-0 h-[24rem]" />
      <div className="mx-auto max-w-6xl">
        <Suspense fallback={<ProfileSkeleton />}>
          <Profile params={params} />
        </Suspense>
      </div>
    </section>
  );
}

async function Profile({ params }: Props) {
  const { username } = await params;
  await connection();
  const found = await findProfile(decodeURIComponent(username));
  if (found.kind === "moved") permanentRedirect(`/u/${found.username}`);
  if (found.kind === "missing") notFound();
  const p = found.profile;
  if (decodeURIComponent(username) !== p.username) permanentRedirect(`/u/${p.username}`);

  // Keep their cached Gravatar fresh (at most weekly), after the page is sent.
  refreshGravatarLater(p.id);
  const viewer = await getCurrentUser(await headers());
  const own = viewer?.id === p.id;
  const relation = viewer && !own ? await followState(viewer.id, p.id) : null;
  const visible = p.isPublic || own;

  return (
    <>
      <header className={headerClass}>
        <div className="flex flex-col items-start gap-2">
          <Avatar url={visible ? p.avatarUrl : null} name={p.displayName} size={112} />
          {viewer && !own && visible && p.avatarUrl && <ReportButton avatarOf={p.username} label="Report picture" />}
        </div>
        <div className="min-w-0 flex-1">
          <p className="eyebrow text-[11px] text-amber">
            Player{p.mainInstrument && visible ? ` · ${instrumentLabel(p.mainInstrument)}` : ""}
            {relation?.friends && <span className="ml-3 text-lane-green">Friends</span>}
            {relation && !relation.friends && relation.followsYou && <span className="ml-3 text-white/60">Follows you</span>}
          </p>
          <h1 className="mt-2 truncate font-display text-5xl leading-[0.95] sm:text-6xl">{p.displayName}</h1>
          <p className="mt-2 font-mono text-[12px] tracking-[0.14em] text-white/60 uppercase">
            @{p.username} · Joined {formatMonth(p.joinedAt)}
          </p>
          {visible && p.bio && <p className="mt-4 max-w-2xl text-white/75">{p.bio}</p>}
          {visible && <BadgeRow badges={p.badges} className="mt-4" />}
        </div>
        <div className="flex flex-col items-start gap-4 sm:items-end">
          <dl className="flex gap-6 font-mono text-[12px] tracking-[0.14em] text-white/60 uppercase">
            <div>
              <dt className="sr-only">Followers</dt>
              <dd>
                <span className="font-display text-2xl text-white">{formatScore(p.followers)}</span> followers
              </dd>
            </div>
            <div>
              <dt className="sr-only">Following</dt>
              <dd>
                <span className="font-display text-2xl text-white">{formatScore(p.following)}</span> following
              </dd>
            </div>
          </dl>
          {own ? (
            <Link
              href="/settings/profile"
              className="btn btn-secondary h-10"
            >
              Edit profile
            </Link>
          ) : relation ? (
            <FollowButton username={p.username} following={relation.following} followsYou={relation.followsYou} />
          ) : (
            <Link
              href={`/sign-in?next=${encodeURIComponent(`/u/${p.username}`)}`}
              className="btn btn-primary h-10"
            >
              Sign in to follow
            </Link>
          )}
        </div>
      </header>
      {visible ? (
        <Suspense fallback={<StatsSkeleton />}>
          <Stats userId={p.id} own={own} signedIn={!!viewer} privateNote={own && !p.isPublic} />
        </Suspense>
      ) : (
        <p className="mt-10 max-w-2xl border-l-2 border-white/15 pl-4 text-white/65">
          {p.displayName} keeps their profile private: only their name shows here. Their scores stay off the public leaderboards too.
        </p>
      )}
    </>
  );
}

const headerClass = "flex flex-col gap-6 border-b border-white/10 pb-8 sm:flex-row sm:items-center";

async function Stats({ userId, own, signedIn, privateNote }: { userId: string; own: boolean; signedIn: boolean; privateNote: boolean }) {
  const s = await profileStats(userId, own);
  const tiles: [string, string][] = [
    ["Plays", formatScore(s.lifetime.plays)],
    ["Songs", formatScore(s.lifetime.songs)],
    ["Notes hit", compact(s.lifetime.notesHit)],
    ["Accuracy", formatAccuracy(s.lifetime.accuracy)],
    ["Full combos", formatScore(s.lifetime.fullCombos)],
    ["Time played", formatPlayTime(s.lifetime.timePlayedMs)],
  ];
  return (
    <>
      {privateNote && (
        <p className="mt-6 border-l-2 border-amber/60 pl-4 text-sm text-white/70">
          Your profile is private: others see only your name. Change it in{" "}
          <Link href="/settings/profile" className="text-amber underline-offset-4 hover:underline">
            settings
          </Link>
          .
        </p>
      )}
      <dl className={tilesClass}>
        {tiles.map(([label, value]) => (
          <div key={label} className={tileClass}>
            <dt className="eyebrow text-[10px] text-white/60">{label}</dt>
            <dd className="mt-2 font-display text-3xl leading-none tabular-nums sm:text-4xl">{value}</dd>
          </div>
        ))}
      </dl>

      <Block title="By instrument" eyebrow="Bests per part">
        {s.parts.length === 0 ? (
          <Empty>{own ? "Play a song in Riffover while signed in and your stats show up here." : "No verified plays yet."}</Empty>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[32rem] border-collapse text-sm">
              <thead>
                <tr className="border-b border-white/10">
                  {["Instrument", "Difficulty", "Plays", "Best score", "Best accuracy", "Full combos"].map((h, i) => (
                    <th key={h} scope="col" className={cn(th, i > 1 && "text-right")}>
                      {h}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {s.parts.map((r) => (
                  <tr key={`${r.instrument}.${r.difficulty}`} className="border-b border-white/[0.08]">
                    <td className="py-3 pr-4 font-semibold">{instrumentLabel(r.instrument)}</td>
                    <td className="py-3 pr-4 text-white/75">{difficultyLabel(r.difficulty)}</td>
                    <td className="py-3 pr-4 text-right tabular-nums text-white/75">{formatScore(r.plays)}</td>
                    <td className="py-3 pr-4 text-right font-display text-xl leading-none tabular-nums">{formatScore(r.bestScore)}</td>
                    <td className="py-3 pr-4 text-right tabular-nums">{formatAccuracy(r.bestAccuracy)}</td>
                    <td className="py-3 text-right tabular-nums text-white/75">{formatScore(r.fullCombos)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Block>

      <div className="grid gap-x-12 lg:grid-cols-2">
        <Block title="Top plays" eyebrow="Ranked charts">
          <Plays plays={s.top} own={own} signedIn={signedIn} empty="No ranked plays yet." />
        </Block>
        <Block title="Recent" eyebrow="Latest plays">
          <Plays plays={s.recent} own={own} signedIn={signedIn} empty="Nothing played yet." showDate />
        </Block>
      </div>
      <Block title="Personal bests" eyebrow="Learned and imported charts · unranked">
        <Plays plays={s.personal} own={own} signedIn={signedIn} empty="No personal charts played yet. Charts the game learns from a song, or imports, count here." />
      </Block>
    </>
  );
}

const th = "eyebrow py-3 pr-4 text-left text-[10px] font-semibold text-white/60";
const tilesClass = "mt-8 grid grid-cols-2 border-t border-l border-white/10 sm:grid-cols-3 lg:grid-cols-6";
const tileClass = "border-r border-b border-white/10 px-4 py-4";

function Block({ title, eyebrow, children }: { title: string; eyebrow: string; children: ReactNode }) {
  return (
    <section className="mt-12">
      <p className="eyebrow text-[11px] text-amber">{eyebrow}</p>
      <h2 className="mt-1 border-b border-white/10 pb-3 font-display text-3xl uppercase">{title}</h2>
      {children}
    </section>
  );
}

function Empty({ children }: { children: ReactNode }) {
  return <p className="border-b border-white/[0.08] py-5 text-white/60">{children}</p>;
}

function Plays({ plays, own, signedIn, empty, showDate }: { plays: PlayView[]; own: boolean; signedIn: boolean; empty: string; showDate?: boolean }) {
  if (plays.length === 0) return <Empty>{empty}</Empty>;
  return (
    <ul>
      {plays.map((v) => {
        const href = songHref(v.songRef);
        return (
          <li key={v.id} className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 border-b border-white/[0.08] py-3">
            <div className="min-w-0">
              <p className="truncate font-semibold">
                {href ? (
                  <Link href={href} className="hover:text-amber">
                    {v.title}
                  </Link>
                ) : (
                  v.title
                )}
                <span className="font-normal text-white/60"> · {v.artist}</span>
              </p>
              <p className="mt-0.5 font-mono text-[11px] tracking-[0.12em] text-white/60 uppercase">
                {instrumentLabel(v.instrument)} {difficultyLabel(v.difficulty)} · {DEVICE_LABEL[v.device] ?? v.device}
                {showDate && ` · ${formatDate(v.playedAt)}`}
                {!v.completed && " · Not finished"}
                {own && v.status === "flagged" && <span className="ml-2 text-amber">Held for review</span>}
              </p>
            </div>
            <div className="flex items-center gap-4 text-right">
              <div>
                <p className="font-display text-2xl leading-none tabular-nums">{formatScore(v.score)}</p>
                <p className="mt-1 text-[12px] tabular-nums text-white/60">
                  {formatAccuracy(v.accuracy)}
                  {v.fullCombo && <span className="eyebrow ml-1.5 bg-lane-green/15 px-1 py-0.5 text-[9px] text-lane-green">FC</span>}
                </p>
              </div>
              {signedIn && !own && v.ranked && <ReportButton playId={v.id} />}
            </div>
          </li>
        );
      })}
    </ul>
  );
}

/* ---------- Skeletons: the same wrappers and sizes as the real page ---------- */

function ProfileSkeleton() {
  return (
    <Loading label="Loading the profile…">
      <div className={headerClass}>
        <SkeletonBlock className="size-28 shrink-0" />
        <div className="min-w-0 flex-1">
          <SkeletonLine className="eyebrow text-[11px]" width="8rem" />
          <SkeletonLine className="mt-2 font-display text-5xl leading-[0.95] sm:text-6xl" width="50%" />
          <SkeletonLine className="mt-2 font-mono text-[12px]" width="14rem" />
        </div>
        <div className="flex flex-col items-start gap-4 sm:items-end">
          <SkeletonLine className="font-display text-2xl" width="14rem" />
          <SkeletonBlock className="cut h-10 w-32" />
        </div>
      </div>
      <StatsBlocks />
    </Loading>
  );
}

function StatsSkeleton() {
  return (
    <Loading label="Loading stats…">
      <StatsBlocks />
    </Loading>
  );
}

function StatsBlocks() {
  return (
    <>
      <div className={tilesClass}>
        {[0, 1, 2, 3, 4, 5].map((n) => (
          <div key={n} className={tileClass}>
            <SkeletonLine className="eyebrow text-[10px]" width="5rem" />
            <SkeletonLine className="mt-2 font-display text-3xl leading-none sm:text-4xl" width="4ch" />
          </div>
        ))}
      </div>
      <section className="mt-12">
        <SkeletonText>
          <span className="eyebrow text-[11px]">Bests per part</span>
        </SkeletonText>
        <SkeletonLine className="mt-1 border-b border-white/10 pb-3 font-display text-3xl" width="12rem" />
        {[0, 1, 2].map((n) => (
          <div key={n} className="flex h-[49px] items-center border-b border-white/[0.08]">
            <SkeletonLine className="text-sm" width="45%" />
          </div>
        ))}
      </section>
    </>
  );
}
