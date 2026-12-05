import type { Metadata } from "next";
import { headers } from "next/headers";
import { connection } from "next/server";
import Link from "next/link";
import { notFound, redirect } from "next/navigation";
import { Suspense } from "react";
import { Notice, Spinner } from "@/components/forms";
import { Attribution, FileList, formatDuration } from "@/components/marketplace/Attribution";
import ReviewActions from "@/components/marketplace/ReviewActions";
import { Eyebrow } from "@/components/ui";
import { getCurrentUser, isActiveAdmin } from "@/lib/server/session";
import { listPending } from "@/lib/server/submissions";

export const metadata: Metadata = { title: "Review queue", robots: { index: false } };

export default function ReviewPage() {
  return (
    <section className="relative overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <div className="relative mx-auto max-w-4xl">
        <Eyebrow className="text-amber">Admin</Eyebrow>
        <h1 className="mt-4 font-display text-5xl uppercase leading-[0.95] sm:text-6xl">Review queue</h1>
        <div className="mt-8">
          <Suspense fallback={<Spinner />}>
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
  if (!user) redirect("/sign-in?next=/admin/review");
  if (user.role !== "admin") notFound();
  if (!isActiveAdmin(user))
    return (
      <Notice>
        Admin tools need two-factor authentication.{" "}
        <Link href="/account#two-factor" className="font-bold text-amber underline-offset-4 hover:underline">
          Turn it on in your account
        </Link>
        .
      </Notice>
    );

  const pending = await listPending();
  if (pending.length === 0) return <p className="text-white/60">Nothing waiting. Nice.</p>;
  return (
    <div className="space-y-4">
      <p className="text-sm text-white/60">
        {pending.length} waiting, oldest first. Check the license fits the audio (open the license file and the source link), the credit line meets the
        license, and the chart plays. Rejected uploads see your reason.
      </p>
      <ul className="space-y-6">
        {pending.map((l) => (
          <li key={l.id} className="rounded-2xl border border-white/10 bg-panel/70 p-5 sm:p-8">
            <div className="flex flex-wrap items-baseline justify-between gap-3">
              <h2 className="text-2xl font-bold uppercase tracking-tight">
                <Link href={`/marketplace/${l.id}`} className="hover:text-amber">
                  {l.title}
                </Link>
              </h2>
              <p className="text-sm text-white/50">
                {l.submittedAt?.toISOString().slice(0, 16).replace("T", " ")} UTC
                {formatDuration(l.durationSec) ? ` · ${formatDuration(l.durationSec)}` : ""}
              </p>
            </div>
            <div className="mt-5">
              <Attribution l={l} />
            </div>
            <p className="mt-4 text-sm text-white/60">
              {l.files.some((f) => f.role === "song" || f.role === "guitar")
                ? `Includes audio. The uploader confirmed they may share it under ${l.license.name}: ${l.audioRightsConfirmed ? "yes" : "no"}.`
                : "Chart only, no audio."}
            </p>
            <div className="mt-4">
              <FileList l={l} />
            </div>
            <div className="mt-6">
              <ReviewActions id={l.id} />
            </div>
          </li>
        ))}
      </ul>
    </div>
  );
}
