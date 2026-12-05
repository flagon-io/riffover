import type { ReactNode } from "react";
import { Loading, SkeletonBlock, SkeletonButton, SkeletonField, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { PASSWORD_HINT, USERNAME_HINT } from "@/lib/account-rules";

/**
 * The account page while it loads: who's signed in, the uploads card (as it looks with none) and the
 * settings cards with their fields, at their real sizes. Mirrors app/account/page.tsx and AccountSettings.
 */

function Card({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="rounded-2xl border border-white/10 bg-panel/70 p-5 sm:p-8">
      <span className="block text-xl font-bold uppercase tracking-tight">
        <SkeletonText>{title}</SkeletonText>
      </span>
      <div className="mt-5 space-y-5">{children}</div>
    </div>
  );
}

export default function AccountSkeleton() {
  return (
    <Loading className="space-y-6" label="Loading your account…">
      <SkeletonLine width="16rem" />
      <div className="rounded-2xl border border-white/10 bg-panel/70 p-5 sm:p-8">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <span className="text-xl font-bold uppercase tracking-tight">
            <SkeletonText>Your uploads</SkeletonText>
          </span>
          <span className="text-sm font-bold uppercase tracking-[0.12em]">
            <SkeletonText>Share a song or chart →</SkeletonText>
          </span>
        </div>
        <p className="mt-4 text-sm">
          <SkeletonText>Nothing yet. Songs and charts you upload show up here while they wait for review.</SkeletonText>
        </p>
      </div>
      <div className="space-y-6">
        <Card title="Username">
          <div className="space-y-5">
            <SkeletonField label="Username" hint={`Shown on everything you share. ${USERNAME_HINT}`} />
            <SkeletonButton>Save username</SkeletonButton>
          </div>
        </Card>
        <Card title="Email">
          <SkeletonLine className="text-sm" width="18rem" />
          <div className="space-y-5">
            <SkeletonField label="New email" />
            <SkeletonButton>Change email</SkeletonButton>
          </div>
        </Card>
        <Card title="Password">
          <div className="space-y-5">
            <SkeletonField label="Current password" />
            <SkeletonField label="New password" hint={PASSWORD_HINT} />
            <SkeletonButton>Change password</SkeletonButton>
          </div>
        </Card>
        <Card title="Email preferences">
          <span className="flex gap-3 text-sm leading-relaxed">
            <SkeletonBlock className="mt-0.5 size-5 shrink-0" />
            <SkeletonText>Receive occasional product updates and announcements</SkeletonText>
          </span>
        </Card>
        <Card title="Two-factor authentication">
          <p className="text-sm leading-relaxed">
            <SkeletonText>Off. Turn it on to ask for a code from an authenticator app whenever you sign in.</SkeletonText>
          </p>
          <div className="space-y-5">
            <SkeletonField label="Your password" />
            <SkeletonButton>Set up two-factor</SkeletonButton>
          </div>
        </Card>
        <Card title="Sign out">
          <SkeletonButton>Sign out</SkeletonButton>
        </Card>
      </div>
    </Loading>
  );
}
