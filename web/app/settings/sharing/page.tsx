import type { Metadata } from "next";
import { Suspense } from "react";
import { SettingsHeader, SettingsSection, SectionSkeleton } from "@/components/settings/Section";
import { NewShareCode, ShareCode, ShareSource } from "@/components/settings/ShareControls";
import { Loading, SkeletonBlock, SkeletonField, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { getOrCreateShare, SHARE_NAME_MAX, shareJson } from "@/lib/server/shares";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Sharing" };

const rights = "Only share songs you have the rights to share.";
const rightsClass = "border-l-2 border-amber/70 pl-3 text-sm leading-relaxed text-amber/90";

export default function SharingSettingsPage() {
  return (
    <>
      <SettingsHeader
        group="Riffover"
        title="Sharing"
        intro="Turn on SHARE MY SONGS in Riffover's settings to share the songs on your PC. Friends add your code in EXPLORE, and people who follow you see your songs automatically."
      />
      <Suspense fallback={<SharingSkeleton />}>
        <Sharing />
      </Suspense>
    </>
  );
}

async function Sharing() {
  const user = await settingsUser("/settings/sharing");
  const share = await getOrCreateShare(user.id);
  if (!share) return <SharingSkeleton />;
  const s = shareJson(share);
  return (
    <>
      <SettingsSection title="Your code">
        <ShareCode displayCode={s.display_code} url={s.url} />
        <p className={rightsClass}>{rights}</p>
        <NewShareCode />
      </SettingsSection>
      <SettingsSection title="Source">
        <ShareSource name={s.name} followers={s.followers} max={SHARE_NAME_MAX} />
      </SettingsSection>
    </>
  );
}

function SharingSkeleton() {
  return (
    <Loading label="Loading your sharing settings…">
      <SectionSkeleton title="Your code">
        <div className="space-y-5">
          <div className="flex flex-wrap items-center gap-4">
            <SkeletonLine className="font-display text-5xl leading-none tracking-wide sm:text-6xl" width="15rem" />
            <SkeletonBlock className="h-8 w-28" />
          </div>
          <div className="space-y-2">
            <p className="text-xs font-bold tracking-[0.14em] uppercase">
              <SkeletonText>Link</SkeletonText>
            </p>
            <div className="flex flex-wrap items-center gap-3">
              <SkeletonLine className="font-mono text-sm" width="20rem" />
              <SkeletonBlock className="h-8 w-28" />
            </div>
          </div>
        </div>
        <p className="border-l-2 border-white/10 pl-3 text-sm leading-relaxed">
          <SkeletonText>{rights}</SkeletonText>
        </p>
        <div className="space-y-2">
          <span className="skeleton cut-sm block h-9 w-36" />
          <div className="min-h-5" />
        </div>
      </SectionSkeleton>
      <SectionSkeleton title="Source">
        <div className="space-y-6">
          <div className="space-y-4">
            <SkeletonField label="Name" hint={`0 of ${SHARE_NAME_MAX} characters. What friends see your songs as in EXPLORE.`} />
            <SkeletonBlock className="cut h-12 w-40" />
          </div>
          <div className="flex items-start gap-3 border-t border-white/10 pt-5">
            <SkeletonBlock className="mt-1 size-4 shrink-0" />
            <span className="text-sm">
              <span className="block font-semibold">
                <SkeletonText>People who follow you see your songs</SkeletonText>
              </span>
              <span className="mt-1 block">
                <SkeletonText>Off: only people you give your code to see them.</SkeletonText>
              </span>
            </span>
          </div>
          <div className="min-h-5" />
        </div>
      </SectionSkeleton>
    </Loading>
  );
}
