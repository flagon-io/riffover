import type { Metadata } from "next";
import { headers } from "next/headers";
import Link from "next/link";
import { connection } from "next/server";
import { type ReactNode, Suspense } from "react";
import Avatar from "@/components/settings/Avatar";
import SettingsNav from "@/components/settings/SettingsNav";
import { Loading, SkeletonBlock, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { getOwnProfile } from "@/lib/server/profiles";
import { getCurrentUser } from "@/lib/server/session";
import { HeroBackdrop } from "@/components/PageHero";

export const metadata: Metadata = { title: { template: "%s · Settings", default: "Settings" }, robots: { index: false } };

/** /settings: a sidebar of sections (a picker on phones) beside the current section. */
export default function SettingsLayout({ children }: { children: ReactNode }) {
  return (
    <section className="relative isolate bg-night px-5 pt-12 pb-24 sm:pt-16">
      {/* A lighter backdrop than other pages: settings are a tool, not a showcase. */}
      <HeroBackdrop glow="calm" intensity={0.55} seed={47} className="inset-x-0 top-0 h-[18rem]" />
      <div className="mx-auto grid max-w-6xl gap-8 md:grid-cols-[15rem_minmax(0,1fr)] md:gap-12">
        <aside className="md:sticky md:top-24 md:self-start">
          <Suspense fallback={<WhoSkeleton />}>
            <Who />
          </Suspense>
          <div className="mt-6">
            <SettingsNav />
          </div>
        </aside>
        <div className="min-w-0">{children}</div>
      </div>
    </section>
  );
}

const whoClass = "flex items-center gap-3 border-b border-white/10 pb-5";

async function Who() {
  await connection();
  const user = await getCurrentUser(await headers());
  if (!user) return <WhoSkeleton />;
  const profile = await getOwnProfile(user.id);
  return (
    <div className={whoClass}>
      <Avatar url={profile?.image ?? null} name={user.displayUsername} size={48} />
      <div className="min-w-0">
        <p className="truncate font-semibold text-white">{user.displayUsername}</p>
        <Link href={`/u/${user.username}`} className="text-sm text-amber underline-offset-4 hover:underline">
          Go to your profile
        </Link>
      </div>
    </div>
  );
}

function WhoSkeleton() {
  return (
    <Loading label="Loading your account…" className={whoClass}>
      <SkeletonBlock className="size-12 shrink-0" />
      <div className="min-w-0 flex-1">
        <SkeletonLine className="font-semibold" width="7rem" />
        <span className="block text-sm">
          <SkeletonText>Go to your profile</SkeletonText>
        </span>
      </div>
    </Loading>
  );
}
