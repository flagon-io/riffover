import type { Metadata } from "next";
import { headers } from "next/headers";
import Link from "next/link";
import { connection } from "next/server";
import { Suspense } from "react";
import { Loading, SkeletonBlock, SkeletonButton, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { findPending, formatUserCode, normalizeUserCode } from "@/lib/server/devices";
import { getCurrentUser } from "@/lib/server/session";
import LinkConfirm from "./LinkConfirm";

export const metadata: Metadata = { title: "Sign in on a device", robots: { index: false } };

const PLATFORM: Record<string, string> = { windows: "Windows", macos: "macOS", linux: "Linux", steam: "Steam" };

/**
 * riffover.com/link: where a player approves the game signing in (the device flow, lib/server/devices.ts). The
 * game opens it with ?code= filled in, or the player types the code from the screen or scans its QR code.
 * Nothing happens without an explicit "Sign in" that names the device, so a code sent by someone else can't
 * quietly sign their device in as you.
 */
export default function LinkPage({ searchParams }: { searchParams: Promise<{ code?: string }> }) {
  return (
    <section className="relative overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <div className="pointer-events-none absolute -top-40 left-1/2 h-80 w-[60rem] -translate-x-1/2 rounded-full bg-hot/15 blur-3xl" aria-hidden="true" />
      <div className="relative mx-auto max-w-xl">
        <p className="eyebrow text-[11px] text-amber">Riffover account</p>
        <h1 className="mt-3 font-display text-5xl uppercase leading-[0.95] sm:text-6xl">Sign in the game</h1>
        <div className="mt-8 border-t border-white/10 pt-8">
          <Suspense fallback={<LinkSkeleton />}>
            <LinkBody searchParams={searchParams} />
          </Suspense>
        </div>
      </div>
    </section>
  );
}

function LinkSkeleton() {
  return (
    <Loading>
      <SkeletonLine className="text-lg" width="80%" />
      <SkeletonBlock className="mt-6 h-24 w-full" />
      <div className="mt-6 flex gap-3">
        <SkeletonButton className="font-mono">Sign in</SkeletonButton>
        <SkeletonButton className="font-mono">
          <SkeletonText>Not me</SkeletonText>
        </SkeletonButton>
      </div>
    </Loading>
  );
}

async function LinkBody({ searchParams }: { searchParams: Promise<{ code?: string }> }) {
  await connection();
  const { code: raw = "" } = await searchParams;
  const code = normalizeUserCode(raw);
  const viewer = await getCurrentUser(await headers());
  const here = code ? `/link?code=${formatUserCode(code)}` : "/link";

  if (!viewer)
    return (
      <div className="space-y-5">
        <p className="text-lg text-white/75">Sign in to your Riffover account here, and the game signs in with it.</p>
        {code.length === 8 && <CodeBox code={formatUserCode(code)} />}
        <div className="flex flex-wrap gap-3">
          <Link href={`/sign-in?next=${encodeURIComponent(here)}`} className="cut cut-chip inline-flex h-12 items-center bg-amber px-6 font-mono text-[13px] font-semibold uppercase tracking-[0.2em] text-ink hover:bg-amber-hot">
            Sign in
          </Link>
          <Link href={`/sign-up?next=${encodeURIComponent(here)}`} className="cut inline-flex h-12 items-center border border-white/25 px-6 font-mono text-[13px] font-semibold uppercase tracking-[0.2em] hover:border-white/60">
            Make an account
          </Link>
        </div>
      </div>
    );

  const pending = code.length === 8 ? await findPending(code) : null;
  if (!pending)
    return (
      <div className="space-y-5">
        {code && (
          <p role="alert" className="border-l-2 border-lane-red bg-lane-red/10 px-4 py-3 text-white/85">
            That code has expired or was already used. In the game, go to Settings → ACCOUNT and choose SIGN IN for a new one.
          </p>
        )}
        <form action="/link" method="get" className="space-y-3">
          <label htmlFor="code" className="block text-xs font-bold uppercase tracking-[0.14em] text-white/70">
            The code on your screen
          </label>
          <div className="flex gap-3">
            <input
              id="code"
              name="code"
              required
              autoComplete="off"
              autoCapitalize="characters"
              spellCheck={false}
              placeholder="XXXX-XXXX"
              defaultValue={raw}
              className="cut-sm block h-12 w-full max-w-xs border border-white/15 bg-black/40 px-4 font-mono text-lg tracking-[0.2em] uppercase placeholder:text-white/25 focus:border-amber focus:outline-none"
            />
            <button type="submit" className="cut cut-chip h-12 bg-amber px-6 font-mono text-[13px] font-semibold uppercase tracking-[0.2em] text-ink hover:bg-amber-hot">
              Next
            </button>
          </div>
          <p className="text-sm text-white/60">In the game: Settings → ACCOUNT → SIGN IN shows it. Codes last ten minutes.</p>
        </form>
      </div>
    );

  return (
    <div className="space-y-6">
      <p className="text-lg text-white/80">
        <strong className="text-white">{pending.deviceName}</strong>
        {pending.platform !== "steam" && <span className="text-white/60"> ({PLATFORM[pending.platform] ?? pending.platform})</span>} wants to sign in as{" "}
        <strong className="text-amber">{viewer.displayUsername}</strong>.
      </p>
      <CodeBox code={pending.userCode} />
      <p className="text-sm text-white/60">
        Check the code matches the one on your screen. Only sign in a device you&apos;re using: it will be able to upload your scores and read your profile
        and friends, nothing else. You can sign it out any time in Settings → Devices.
      </p>
      <LinkConfirm code={pending.userCode} device={pending.deviceName} />
    </div>
  );
}

function CodeBox({ code }: { code: string }) {
  return (
    <div className="border-y border-white/10 py-5">
      <p className="eyebrow text-[10px] text-white/60">Code</p>
      <p className="mt-1 font-display text-6xl leading-none tracking-wide text-amber">{code}</p>
    </div>
  );
}
