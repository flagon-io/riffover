import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import StatusBadge from "@/components/explore/StatusBadge";
import { RowSkeleton, SettingsHeader, SettingsSection, SectionSkeleton } from "@/components/settings/Section";
import { Loading, SkeletonText } from "@/components/skeleton";
import { listForUser } from "@/lib/server/submissions";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Uploads" };

const shareLink = (
  <Link href="/explore/upload" className="eyebrow text-[11px] font-semibold text-amber hover:text-amber-hot">
    Share a song or chart →
  </Link>
);

export default function UploadsSettingsPage() {
  return (
    <>
      <SettingsHeader group="Riffover" title="Uploads" intro="Songs and charts you've shared on Explore, including charts you published from the game's STUDIO. Each one waits for review before anyone else can see it; publishing a newer version of a chart from the game updates its listing here." />
      <Suspense fallback={<UploadsSkeleton />}>
        <Uploads />
      </Suspense>
    </>
  );
}

async function Uploads() {
  const user = await settingsUser("/settings/uploads");
  const uploads = await listForUser(user.id);
  return (
    <SettingsSection title="Your uploads" aside={shareLink}>
      {uploads.length === 0 ? (
        <p className="text-sm text-white/60">Nothing yet. Songs and charts you upload show up here while they wait for review, and stay here once they&apos;re on Explore.</p>
      ) : (
        <ul className="border-t border-white/[0.08]">
          {uploads.map((u) => (
            <li key={u.id} className="flex flex-col gap-2 border-b border-white/[0.08] py-4 sm:flex-row sm:items-start sm:justify-between">
              <div className="min-w-0">
                <Link href={`/explore/${u.id}`} className="font-semibold text-white hover:text-amber">
                  {u.title}
                </Link>
                <p className="text-sm text-white/60">{u.artist}</p>
                {u.trackKey && u.chartVersion && (
                  <p className="mt-1 text-xs text-white/50">
                    Published from STUDIO · version {u.chartVersion}
                    {u.revision > 1 ? ` · updated ${u.updatedAt.toLocaleDateString("en-US", { month: "short", day: "numeric", timeZone: "UTC" })}` : ""}
                  </p>
                )}
                {u.status === "rejected" && u.rejectReason && <p className="mt-2 text-sm text-white/75">Reviewer&apos;s note: {u.rejectReason}</p>}
              </div>
              <StatusBadge status={u.status} />
            </li>
          ))}
        </ul>
      )}
    </SettingsSection>
  );
}

function UploadsSkeleton() {
  return (
    <Loading label="Loading your uploads…">
      <SectionSkeleton
        title="Your uploads"
        aside={
          <span className="eyebrow text-[11px] font-semibold">
            <SkeletonText>Share a song or chart →</SkeletonText>
          </span>
        }
      >
        <div className="border-t border-white/[0.08]">
          <RowSkeleton />
          <RowSkeleton />
        </div>
      </SectionSkeleton>
    </Loading>
  );
}
