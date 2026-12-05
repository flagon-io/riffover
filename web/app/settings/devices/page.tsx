import type { Metadata } from "next";
import { headers } from "next/headers";
import Link from "next/link";
import { Suspense } from "react";
import ActionButton from "@/components/settings/ActionButton";
import { RowSkeleton, SettingsHeader, SettingsSection, SectionSkeleton, Tag } from "@/components/settings/Section";
import { Loading, SkeletonBlock } from "@/components/skeleton";
import { getAuth } from "@/lib/server/auth";
import { describeUserAgent, listBrowserSessions } from "@/lib/server/browser-sessions";
import { listDeviceSessions } from "@/lib/server/devices";
import { signOutBrowser, signOutDevice, signOutEverywhereElse } from "../actions";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Devices" };

const when = (d: Date) => d.toLocaleDateString("en", { year: "numeric", month: "short", day: "numeric" });
const PLATFORMS: Record<string, string> = { windows: "Windows", macos: "macOS", linux: "Linux", steam: "Steam" };

export default function DevicesSettingsPage() {
  return (
    <>
      <SettingsHeader
        group="Access"
        title="Devices"
        intro="Where you're signed in: copies of the game that upload your scores, and browsers signed in to this website. Sign out anything you don't recognize."
      />
      <Suspense fallback={<DevicesSkeleton />}>
        <Devices />
      </Suspense>
    </>
  );
}

async function Devices() {
  const user = await settingsUser("/settings/devices");
  const auth = await getAuth();
  const [games, browsers, current] = await Promise.all([listDeviceSessions(user.id), listBrowserSessions(user.id), auth.api.getSession({ headers: await headers() })]);
  const currentId = current?.session.id;
  const others = games.length + browsers.filter((b) => b.id !== currentId).length;
  return (
    <>
      <SettingsSection title="Game" aside={<span className="eyebrow text-[11px] text-white/60">{games.length === 1 ? "1 device" : `${games.length} devices`}</span>}>
        {games.length === 0 ? (
          <div className="border-l-2 border-amber/70 pl-4 text-sm leading-relaxed text-white/70">
            <p className="font-semibold text-white">No game signed in yet.</p>
            <p className="mt-1">
              To upload your scores, open Riffover and go to <span className="eyebrow text-[11px] text-white">Settings → Account → Sign in</span>. The game shows a short code;
              approve it at{" "}
              <Link href="/link" className="text-amber underline-offset-4 hover:underline">
                riffover.com/link
              </Link>
              .
            </p>
          </div>
        ) : (
          <ul className="border-t border-white/[0.08]">
            {games.map((g) => (
              <li key={g.id} className="flex flex-col gap-3 border-b border-white/[0.08] py-4 sm:flex-row sm:items-center sm:justify-between">
                <div className="min-w-0">
                  <p className="font-semibold text-white">{g.name}</p>
                  <p className="mt-1 text-sm text-white/60">
                    {[PLATFORMS[g.platform] ?? g.platform, `last used ${when(g.lastUsedAt)}`, g.lastLocation && `near ${g.lastLocation}`, `signed in ${when(g.createdAt)}`].filter(Boolean).join(" · ")}
                  </p>
                </div>
                <ActionButton action={signOutDevice.bind(null, g.id)} label={`Sign out ${g.name}`}>
                  Sign out
                </ActionButton>
              </li>
            ))}
          </ul>
        )}
      </SettingsSection>

      <SettingsSection title="Browsers" aside={<span className="eyebrow text-[11px] text-white/60">{browsers.length === 1 ? "1 browser" : `${browsers.length} browsers`}</span>}>
        <ul className="border-t border-white/[0.08]">
          {browsers.map((b) => {
            const name = describeUserAgent(b.userAgent) ?? "Unknown browser";
            const isCurrent = b.id === currentId;
            return (
              <li key={b.id} className="flex flex-col gap-3 border-b border-white/[0.08] py-4 sm:flex-row sm:items-center sm:justify-between">
                <div className="min-w-0">
                  <p className="flex flex-wrap items-center gap-2 font-semibold text-white">
                    {name}
                    {isCurrent && <Tag tone="amber">This browser</Tag>}
                  </p>
                  <p className="mt-1 text-sm text-white/60">{[`active ${when(b.updatedAt)}`, `signed in ${when(b.createdAt)}`].join(" · ")}</p>
                </div>
                {!isCurrent && (
                  <ActionButton action={signOutBrowser.bind(null, b.id)} label={`Sign out ${name}`}>
                    Sign out
                  </ActionButton>
                )}
              </li>
            );
          })}
        </ul>
      </SettingsSection>

      <SettingsSection title="Everywhere else">
        <p className="max-w-2xl text-sm leading-relaxed text-white/70">
          Signs out every copy of the game and every other browser. This browser stays signed in. Games keep playing, and ask you to sign in again before they upload scores.
        </p>
        <ActionButton action={signOutEverywhereElse} disabled={others === 0} className="cut inline-flex h-12 items-center justify-center border border-lane-red/60 px-6 text-sm font-bold uppercase tracking-[0.06em] text-lane-red transition-colors hover:bg-lane-red/10 disabled:cursor-not-allowed disabled:opacity-50">
          {others === 0 ? "Nothing else is signed in" : "Sign out everywhere else"}
        </ActionButton>
      </SettingsSection>
    </>
  );
}

function DevicesSkeleton() {
  return (
    <Loading label="Loading your devices…">
      <SectionSkeleton title="Game">
        <div className="border-t border-white/[0.08]">
          <RowSkeleton />
        </div>
      </SectionSkeleton>
      <SectionSkeleton title="Browsers">
        <div className="border-t border-white/[0.08]">
          <RowSkeleton />
          <RowSkeleton action={false} />
        </div>
      </SectionSkeleton>
      <SectionSkeleton title="Everywhere else">
        <SkeletonBlock className="h-10 w-full max-w-2xl" />
        <SkeletonBlock className="cut h-12 w-56" />
      </SectionSkeleton>
    </Loading>
  );
}
