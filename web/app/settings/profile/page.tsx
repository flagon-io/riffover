import type { Metadata } from "next";
import { Suspense } from "react";
import ProfileForm from "@/components/settings/ProfileForm";
import { SettingsHeader, SettingsSection, SectionSkeleton } from "@/components/settings/Section";
import { Loading, SkeletonBlock, SkeletonField } from "@/components/skeleton";
import { BIO_MAX, getOwnProfile, MAIN_INSTRUMENTS } from "@/lib/server/profiles";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Public profile" };

export default function ProfileSettingsPage() {
  return (
    <>
      <SettingsHeader group="Profile" title="Public profile" intro="What other players see at your profile address. Your username is under Account." />
      <Suspense fallback={<ProfileSkeleton />}>
        <Profile />
      </Suspense>
    </>
  );
}

async function Profile() {
  const user = await settingsUser("/settings/profile");
  const p = await getOwnProfile(user.id);
  return (
    <SettingsSection title="Profile">
      <ProfileForm
        bioMax={BIO_MAX}
        instruments={MAIN_INSTRUMENTS}
        initial={{ bio: p?.bio ?? "", mainInstrument: p?.mainInstrument ?? "", avatarUrl: p?.image ?? "", profilePublic: p?.profilePublic ?? true }}
      />
    </SettingsSection>
  );
}

function ProfileSkeleton() {
  return (
    <Loading label="Loading your profile…">
      <SectionSkeleton title="Profile">
        <div className="space-y-6">
          <div className="space-y-3">
            <SkeletonBlock className="h-4 w-32" />
            <SkeletonBlock className="h-[7.5rem] w-full sm:h-24" />
          </div>
          <SkeletonField label="Bio" hint="0 of 160 characters. One line about you and what you play." />
          <SkeletonField label="Main instrument" hint="Shown next to your name on your profile." />
          <SkeletonField label="Picture address" hint="An https:// link to a square image. Leave it empty to show your first letter." />
          <SkeletonBlock className="h-12 w-40" />
        </div>
      </SectionSkeleton>
    </Loading>
  );
}
