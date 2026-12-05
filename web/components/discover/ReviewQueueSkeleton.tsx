import { Loading, SkeletonBlock, SkeletonButton, SkeletonLine } from "@/components/skeleton";

/**
 * The review queue while it loads: the instructions and two upload cards (title, attribution, files,
 * review actions) at their real sizes. Mirrors app/admin/review/page.tsx and ReviewActions.
 */
export default function ReviewQueueSkeleton() {
  return (
    <Loading className="space-y-4" label="Loading the review queue…">
      <div className="text-sm">
        <SkeletonLine width="100%" />
        <SkeletonLine width="100%" />
        <SkeletonLine width="100%" />
        <SkeletonLine width="70%" />
      </div>
      <div className="space-y-6">
        {[0, 1].map((n) => (
          <div key={n} className="rounded-2xl border border-white/10 bg-panel/70 p-5 sm:p-8">
            <div className="flex flex-wrap items-baseline justify-between gap-3">
              <SkeletonLine className="text-2xl font-bold" width="16rem" />
              <SkeletonLine className="text-sm" width="10rem" />
            </div>
            <div className="mt-5 grid gap-x-6 gap-y-4 text-sm sm:grid-cols-[10rem_1fr]">
              {[0, 1, 2, 3, 4].map((r) => (
                <div key={r} className="contents">
                  <SkeletonLine width="5rem" />
                  <SkeletonLine width="60%" />
                </div>
              ))}
            </div>
            <SkeletonLine className="mt-4 text-sm" width="80%" />
            <div className="mt-4 divide-y divide-white/10 rounded-xl border border-white/10">
              {[0, 1].map((f) => (
                <div key={f} className="px-4 py-3">
                  <SkeletonLine width="12rem" />
                </div>
              ))}
            </div>
            <div className="mt-6 space-y-3">
              <SkeletonLine className="text-xs" width="20rem" />
              <div className="flex flex-wrap gap-2">
                {["6rem", "7rem", "6rem", "5rem"].map((w, i) => (
                  <SkeletonBlock key={i} className="h-[30px]" style={{ width: w }} />
                ))}
              </div>
              <SkeletonBlock className="h-[74px] w-full" />
              <div className="flex flex-wrap gap-3">
                <SkeletonButton>Approve</SkeletonButton>
                <SkeletonButton>Reject</SkeletonButton>
              </div>
            </div>
          </div>
        ))}
      </div>
    </Loading>
  );
}
