import type { Metadata } from "next";
import { Suspense } from "react";
import { Password, TwoFactor } from "@/components/account/AccountSettings";
import { SettingsHeader, SectionSkeleton } from "@/components/settings/Section";
import { Loading, SkeletonBlock, SkeletonField, SkeletonLine } from "@/components/skeleton";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Password and two-factor" };

export default function SecuritySettingsPage() {
  return (
    <>
      <SettingsHeader group="Access" title="Password and two-factor" intro="How you prove it's you when you sign in on the website." />
      <Password />
      <Suspense fallback={<TwoFactorSkeleton />}>
        <TwoFactorSection />
      </Suspense>
    </>
  );
}

async function TwoFactorSection() {
  const user = await settingsUser("/settings/security");
  return <TwoFactor enabled={user.twoFactorEnabled} isAdmin={user.role === "admin"} />;
}

function TwoFactorSkeleton() {
  return (
    <Loading label="Loading two-factor settings…">
      <SectionSkeleton title="Two-factor authentication">
        <SkeletonLine className="text-sm leading-relaxed" width="80%" />
        <SkeletonField label="Your password" />
        <SkeletonBlock className="cut h-12 w-48" />
      </SectionSkeleton>
    </Loading>
  );
}
