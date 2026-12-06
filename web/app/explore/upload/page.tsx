import type { Metadata } from "next";
import { headers } from "next/headers";
import { connection } from "next/server";
import Link from "next/link";
import { Suspense } from "react";
import UploadForm from "@/components/explore/UploadForm";
import { Loading, SkeletonButton, SkeletonLine } from "@/components/skeleton";
import { Button } from "@/components/ui";
import { site } from "@/lib/site";
import { getCurrentUser } from "@/lib/server/session";
import { HeroBackdrop } from "@/components/PageHero";

export const metadata: Metadata = { title: "Share a song or chart", robots: { index: false } };

export default function UploadPage() {
  return (
    <section className="relative isolate overflow-hidden bg-ink px-5 pt-24 pb-24 sm:pt-32">
      <HeroBackdrop glow="explore" base="ink" seed={5} className="inset-x-0 top-0 h-[30rem]" />
      <div className="relative mx-auto max-w-3xl">
        <p className="eyebrow text-amber">Explore · Share</p>
        <h1 className="mt-3 font-display text-5xl leading-[0.95] uppercase sm:text-7xl">Share a song or chart</h1>

        {/* Copyright first: before anything else on the page. */}
        <section aria-labelledby="rights" className="mt-8 border-y border-white/10 py-8">
          <p className="eyebrow text-hot">Read this first</p>
          <h2 id="rights" className="mt-2 font-display text-3xl uppercase sm:text-4xl">
            Only upload what you have the right to share
          </h2>
          <div className="mt-6 grid gap-8 sm:grid-cols-2">
            <div className="border-l-2 border-lane-green pl-5">
              <p className="eyebrow text-[11px] text-lane-green">Charts: welcome for any song</p>
              <p className="mt-2 text-white/80">
                A chart (notes and timing, no audio: a notes.mid or notes.chart, with its song.ini if you like) is fine for any song, commercial ones included. Charts Riffover generated for you with LEARN (in STUDIO) count:
                share yours so others can skip learning it. Players use their own copy of the song in their own music app.
              </p>
            </div>
            <div className="border-l-2 border-amber pl-5">
              <p className="eyebrow text-[11px] text-amber">Audio: yours or openly licensed only</p>
              <p className="mt-2 text-white/80">
                Your own music, or music released under CC0, CC BY, CC BY-SA, MIT or into the public domain. Never copyrighted recordings you don&apos;t
                own, ripped audio, or songs from commercial releases: for those, share the chart only. A .sng or zip with audio in it counts as audio.
              </p>
            </div>
          </div>
          <p className="mt-6 text-sm text-white/60">
            Artist verification is planned: a way for artists to prove they own their work and upload their own recordings with audio. Until then, audio
            is limited to openly licensed or self-owned material.
          </p>
          <p className="mt-4 text-sm text-white/70">
            Infringing uploads are removed, and accounts that keep uploading them lose upload access. Read the{" "}
            <Link href="/content-policy" className="font-bold text-amber underline underline-offset-4 hover:decoration-2">
              content policy
            </Link>
            . Rights holders:{" "}
            <Link href="/content-policy#takedown" className="font-bold text-amber underline underline-offset-4 hover:decoration-2">
              takedown requests
            </Link>{" "}
            go to{" "}
            <a href={`mailto:${site.contentEmail}`} className="font-bold text-amber underline underline-offset-4 hover:decoration-2">
              {site.contentEmail}
            </a>
            .
          </p>
        </section>

        {/* Signed out it's one row, signed in the whole form: holding most of a screen keeps the footer out of view while it loads. */}
        <div className="mt-10 min-h-[60svh]">
          <Suspense fallback={<FormSkeleton />}>
            <Form />
          </Suspense>
        </div>
      </div>
    </section>
  );
}

async function Form() {
  await connection();
  const user = await getCurrentUser(await headers());
  // Signed out: the rules above stay readable; sharing needs an account.
  if (!user)
    return (
      <div className="flex flex-wrap items-center gap-4">
        <Button href="/sign-in?next=/explore/upload">Sign in to share</Button>
        <p className="text-sm text-white/60">
          No account?{" "}
          <Link href="/sign-up" className="font-bold text-amber underline underline-offset-4 hover:decoration-2">
            Create one
          </Link>
          . You don&apos;t need one to play.
        </p>
      </div>
    );
  return <UploadForm username={user.displayUsername} />;
}

/** What shows until we know who's here: the signed-out row (most visitors), at its size. */
function FormSkeleton() {
  return (
    <Loading className="flex flex-wrap items-center gap-4" label="Loading the upload form…">
      <SkeletonButton className="h-12 px-6 font-mono text-[13px] font-semibold tracking-[0.2em]">Sign in to share</SkeletonButton>
      <SkeletonLine className="text-sm" width="22rem" />
    </Loading>
  );
}
