import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { DeleteAccount, Email, EmailPreferences, SignOut, Username } from "@/components/account/AccountSettings";
import { SettingsHeader, SectionSkeleton } from "@/components/settings/Section";
import { Loading, SkeletonBlock, SkeletonField, SkeletonLine } from "@/components/skeleton";
import { emailEnabled } from "@/lib/server/email";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Account" };

export default function AccountSettingsPage() {
  return (
    <>
      <SettingsHeader group="Account" title="Account" intro="Your username, email and sign-in. Password and two-factor are under Access." />
      <Suspense fallback={<AccountSkeleton />}>
        <Account />
      </Suspense>
    </>
  );
}

async function Account() {
  const user = await settingsUser("/settings/account");
  return (
    <>
      {user.role === "admin" && (
        <p className="border-b border-white/10 py-4 text-sm text-white/70">
          You&apos;re an admin.{" "}
          <Link href="/admin/review" className="font-bold text-amber underline-offset-4 hover:underline">
            Upload review →
          </Link>{" "}
          <Link href="/admin/scores" className="ml-3 font-bold text-amber underline-offset-4 hover:underline">
            Score review →
          </Link>
        </p>
      )}
      <Username displayUsername={user.displayUsername} />
      <Email user={{ email: user.email, emailVerified: user.emailVerified }} emailEnabled={emailEnabled()} />
      <EmailPreferences optedIn={user.marketingOptIn} />
      <SignOut />
      <DeleteAccount username={user.displayUsername} />
    </>
  );
}

function AccountSkeleton() {
  return (
    <Loading label="Loading your account…">
      <SectionSkeleton title="Username">
        <SkeletonField label="Username" hint="Shown on everything you share, and your profile address. Letters, numbers, dots, dashes and underscores. After a change, your old address points to the new one for 90 days." />
        <SkeletonBlock className="cut h-12 w-44" />
      </SectionSkeleton>
      <SectionSkeleton title="Email">
        <SkeletonLine className="text-sm" width="16rem" />
        <SkeletonField label="New email" />
        <SkeletonBlock className="cut h-12 w-40" />
      </SectionSkeleton>
      <SectionSkeleton title="Email preferences">
        <SkeletonLine className="text-sm leading-relaxed" width="22rem" />
      </SectionSkeleton>
      <SectionSkeleton title="Sign out">
        <SkeletonBlock className="cut h-12 w-32" />
      </SectionSkeleton>
      <SectionSkeleton title="Delete account">
        <SkeletonLine className="text-sm leading-relaxed" width="90%" />
        <SkeletonLine className="text-sm leading-relaxed" width="70%" />
        <SkeletonBlock className="cut h-12 w-48" />
      </SectionSkeleton>
    </Loading>
  );
}
