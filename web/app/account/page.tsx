import type { Metadata } from "next";
import { headers } from "next/headers";
import { connection } from "next/server";
import Link from "next/link";
import { redirect } from "next/navigation";
import { Suspense } from "react";
import AccountSettings from "@/components/account/AccountSettings";
import AccountSkeleton from "@/components/account/AccountSkeleton";
import StatusBadge from "@/components/discover/StatusBadge";
import { Eyebrow } from "@/components/ui";
import { emailEnabled } from "@/lib/server/email";
import { getCurrentUser } from "@/lib/server/session";
import { listForUser } from "@/lib/server/submissions";

export const metadata: Metadata = { title: "Your account", robots: { index: false } };

export default function AccountPage() {
  return (
    <section className="relative overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <div className="pointer-events-none absolute -top-40 left-1/2 h-80 w-[60rem] -translate-x-1/2 rounded-full bg-hot/15 blur-3xl" />
      <div className="relative mx-auto max-w-3xl">
        <Eyebrow className="text-amber">Riffover account</Eyebrow>
        <h1 className="mt-4 font-display text-5xl uppercase leading-[0.95] sm:text-6xl">Your account</h1>
        <div className="mt-8">
          <Suspense fallback={<AccountSkeleton />}>
            <Account />
          </Suspense>
        </div>
      </div>
    </section>
  );
}

async function Account() {
  await connection();
  const user = await getCurrentUser(await headers());
  if (!user) redirect("/sign-in?next=/account");
  const uploads = await listForUser(user.id);
  return (
    <div className="space-y-6">
      <p className="text-white/70">
        Signed in as <strong className="text-white">{user.displayUsername}</strong>.
        {user.role === "admin" && (
          <>
            {" "}
            <Link href="/admin/review" className="font-bold text-amber underline-offset-4 hover:underline">
              Review queue →
            </Link>
          </>
        )}
      </p>

      <section className="rounded-2xl border border-white/10 bg-panel/70 p-5 sm:p-8">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <h2 className="text-xl font-bold uppercase tracking-tight">Your uploads</h2>
          <Link href="/discover/upload" className="text-sm font-bold uppercase tracking-[0.12em] text-amber hover:text-amber-hot">
            Share a song or chart →
          </Link>
        </div>
        {uploads.length === 0 ? (
          <p className="mt-4 text-sm text-white/60">Nothing yet. Songs and charts you upload show up here while they wait for review.</p>
        ) : (
          <ul className="mt-5 divide-y divide-white/10">
            {uploads.map((u) => (
              <li key={u.id} className="flex flex-col gap-2 py-4 sm:flex-row sm:items-start sm:justify-between">
                <div className="min-w-0">
                  <Link href={`/discover/${u.id}`} className="font-bold text-white hover:text-amber">
                    {u.title}
                  </Link>
                  <p className="text-sm text-white/60">{u.artist}</p>
                  {u.status === "rejected" && u.rejectReason && <p className="mt-2 text-sm text-white/75">Reviewer&apos;s note: {u.rejectReason}</p>}
                </div>
                <StatusBadge status={u.status} />
              </li>
            ))}
          </ul>
        )}
      </section>

      <AccountSettings
        emailEnabled={emailEnabled()}
        user={{
          email: user.email,
          emailVerified: user.emailVerified,
          username: user.username,
          displayUsername: user.displayUsername,
          twoFactorEnabled: user.twoFactorEnabled,
          role: user.role,
          marketingOptIn: user.marketingOptIn,
        }}
      />
    </div>
  );
}
