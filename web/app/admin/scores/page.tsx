import type { Metadata } from "next";
import { headers } from "next/headers";
import Link from "next/link";
import { notFound, redirect } from "next/navigation";
import { connection } from "next/server";
import { Suspense } from "react";
import { Notice } from "@/components/forms";
import { DEVICE_LABEL, formatAccuracy, formatDate, formatScore } from "@/components/scores/format";
import ActionButton from "@/components/settings/ActionButton";
import { Loading, SkeletonBlock } from "@/components/skeleton";
import { Eyebrow } from "@/components/ui";
import { difficultyLabel, instrumentLabel, reviewQueue, songHref, unrankedSongCharts } from "@/lib/server/scores";
import { getCurrentUser, isActiveAdmin } from "@/lib/server/session";
import { rankSongChart, reviewAvatar, reviewScore } from "./actions";
import Avatar from "@/components/settings/Avatar";
import { avatarReportQueue } from "@/lib/server/avatars";

export const metadata: Metadata = { title: "Score review", robots: { index: false } };

const FLAG_COPY: Record<string, string> = {
  "tight-timing": "Timing spread tighter than people play",
  "exact-timing": "Too many presses exactly on the note",
  "input-rate": "Press rate past what hands do",
  duration: "Run doesn't match the song's length",
};

export default function ScoreReviewPage() {
  return (
    <section className="relative overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <div className="relative mx-auto max-w-5xl">
        <Eyebrow className="text-amber">Admin</Eyebrow>
        <h1 className="mt-4 font-display text-5xl leading-[0.95] uppercase sm:text-6xl">Score review</h1>
        <p className="mt-3 text-sm text-white/60">
          <Link href="/admin/review" className="text-amber underline-offset-4 hover:underline">
            Upload review
          </Link>{" "}
          · Rules players agreed to:{" "}
          <Link href="/fair-play" className="text-amber underline-offset-4 hover:underline">
            fair play
          </Link>
        </p>
        <div className="mt-8 min-h-[70svh]">
          <Suspense
            fallback={
              <Loading label="Loading the queue…" className="space-y-4">
                <SkeletonBlock className="h-40" />
                <SkeletonBlock className="h-40" />
              </Loading>
            }
          >
            <Queue />
          </Suspense>
        </div>
      </div>
    </section>
  );
}

async function Queue() {
  await connection();
  const user = await getCurrentUser(await headers());
  if (!user) redirect("/sign-in?next=/admin/scores");
  if (user.role !== "admin") notFound();
  if (!isActiveAdmin(user))
    return (
      <Notice>
        Admin tools need two-factor authentication.{" "}
        <Link href="/settings/security#two-factor" className="font-bold text-amber underline-offset-4 hover:underline">
          Turn it on in your account
        </Link>
        .
      </Notice>
    );
  const [items, unranked, avatars] = await Promise.all([reviewQueue(), unrankedSongCharts(), avatarReportQueue()]);
  return (
    <>
      <h2 className="border-b border-white/10 pb-3 font-display text-3xl uppercase">Held and reported runs</h2>
      {items.length === 0 ? (
        <p className="py-5 text-white/60">Nothing waiting.</p>
      ) : (
        <ul>
          {items.map((v) => {
            const to = songHref(v.songRef);
            return (
              <li key={v.id} className="grid gap-4 border-b border-white/[0.08] py-5 md:grid-cols-[minmax(0,1fr)_auto]">
                <div className="min-w-0">
                  <p className="font-semibold">
                    <Link href={`/u/${v.username}`} className="hover:text-amber">
                      {v.displayName}
                    </Link>{" "}
                    <span className="text-white/60">on</span>{" "}
                    {to ? (
                      <Link href={to} className="hover:text-amber">
                        {v.title}
                      </Link>
                    ) : (
                      v.title
                    )}
                  </p>
                  <p className="mt-1 font-mono text-[11px] tracking-[0.12em] text-white/60 uppercase">
                    {instrumentLabel(v.instrument)} {difficultyLabel(v.difficulty)} · {DEVICE_LABEL[v.device] ?? v.device} · {v.leniency} · {formatDate(v.playedAt)} · {v.status}
                  </p>
                  <p className="mt-2 text-sm text-white/75">
                    {formatScore(v.score)} · {formatAccuracy(v.accuracy)} · {v.hits}/{v.notes} hit · {v.overstrums} overstrums · {v.ghostInputs} ghost taps
                  </p>
                  {v.flags.length > 0 && (
                    <ul className="mt-2 space-y-1 text-sm text-amber">
                      {v.flags.map((f) => (
                        <li key={f}>{FLAG_COPY[f] ?? f}</li>
                      ))}
                    </ul>
                  )}
                  {v.reports.length > 0 && (
                    <ul className="mt-2 space-y-1 text-sm text-white/70">
                      {v.reports.map((r, i) => (
                        <li key={i}>
                          Report ({formatDate(r.createdAt)}): {r.reason}
                        </li>
                      ))}
                    </ul>
                  )}
                  <details className="mt-2 text-sm text-white/60">
                    <summary className="cursor-pointer">Timing stats</summary>
                    <pre className="mt-2 overflow-x-auto bg-white/[0.04] p-3 font-mono text-[12px]">{JSON.stringify(v.stats, null, 2)}</pre>
                  </details>
                  {v.hasReplay && (
                    <a href={`/admin/scores/replays/${v.id}`} className="mt-2 inline-block text-sm text-amber underline-offset-4 hover:underline">
                      Download replay
                    </a>
                  )}
                </div>
                <div className="flex gap-3 md:flex-col">
                  <ActionButton action={reviewScore.bind(null, v.id, "approve")}>Approve</ActionButton>
                  <ActionButton action={reviewScore.bind(null, v.id, "remove")}>Remove</ActionButton>
                </div>
              </li>
            );
          })}
        </ul>
      )}

      <h2 className="mt-16 border-b border-white/10 pb-3 font-display text-3xl uppercase">Reported pictures</h2>
      {avatars.length === 0 ? (
        <p className="py-5 text-white/60">None.</p>
      ) : (
        <ul>
          {avatars.map((a) => (
            <li key={a.userId} className="grid gap-4 border-b border-white/[0.08] py-5 md:grid-cols-[auto_minmax(0,1fr)_auto]">
              <Avatar url={a.image} name={a.username} size={96} />
              <div className="min-w-0">
                <Link href={`/u/${a.username}`} className="font-semibold hover:text-amber">
                  {a.username}
                </Link>
                <ul className="mt-2 space-y-1 text-sm text-white/70">
                  {a.reasons.map((r, i) => (
                    <li key={i}>
                      {formatDate(r.createdAt)}: {r.reason}
                    </li>
                  ))}
                </ul>
              </div>
              <div className="flex gap-3 md:flex-col">
                <ActionButton action={reviewAvatar.bind(null, a.userId, false)}>Keep</ActionButton>
                <ActionButton action={reviewAvatar.bind(null, a.userId, true)}>Remove</ActionButton>
              </div>
            </li>
          ))}
        </ul>
      )}

      <h2 className="mt-16 border-b border-white/10 pb-3 font-display text-3xl uppercase">Unranked song charts</h2>
      <p className="mt-3 text-sm text-white/60">
        Charts players played that name a catalog song or Discover listing but aren&apos;t on a board. Rank one when it&apos;s the listing&apos;s real chart (an approved upload&apos;s, or a catalog chart regenerated since the last fingerprint run).
      </p>
      {unranked.length === 0 ? (
        <p className="py-5 text-white/60">None.</p>
      ) : (
        <ul className="mt-3">
          {unranked.map((c) => (
            <li key={c.fingerprint} className="grid gap-3 border-b border-white/[0.08] py-4 md:grid-cols-[minmax(0,1fr)_auto]">
              <div className="min-w-0">
                <p className="font-semibold">
                  {c.title} <span className="font-normal text-white/60">· {c.artist}</span>
                </p>
                <p className="mt-1 truncate font-mono text-[11px] tracking-[0.12em] text-white/60 uppercase">
                  {instrumentLabel(c.instrument)} {difficultyLabel(c.difficulty)} · {c.songSource} · {formatScore(c.plays)} runs · {c.fingerprint.slice(0, 16)}…
                </p>
              </div>
              <ActionButton action={rankSongChart.bind(null, c.fingerprint, c.songSource, c.title, c.artist)}>Rank it</ActionButton>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}
