import type { Metadata } from "next";
import { Suspense } from "react";
import AvatarEditor from "@/components/settings/AvatarEditor";
import ProfileForm from "@/components/settings/ProfileForm";
import {
    SettingsHeader,
    SettingsSection,
    SectionSkeleton,
} from "@/components/settings/Section";
import { Loading, SkeletonBlock, SkeletonField } from "@/components/skeleton";
import { refreshGravatarLater } from "@/lib/server/avatars";
import {
    BIO_MAX,
    getOwnProfile,
    MAIN_INSTRUMENTS,
} from "@/lib/server/profiles";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Public profile" };

export default function ProfileSettingsPage() {
    return (
        <>
            <SettingsHeader
                group="Profile"
                title="Public profile"
                intro="What other players see at your profile address. Your username is under Account."
            />
            <Suspense fallback={<ProfileSkeleton />}>
                <Profile />
            </Suspense>
        </>
    );
}

async function Profile() {
    const user = await settingsUser("/settings/profile");
    const p = await getOwnProfile(user.id);
    // Keep the cached Gravatar fresh (at most weekly), after the page is sent.
    refreshGravatarLater(user.id);
    return (
        <>
            <SettingsSection title="Avatar">
                <AvatarEditor
                    name={user.displayUsername}
                    image={p?.image ?? null}
                    hasUpload={!!p?.avatarId}
                    useGravatar={p?.useGravatar ?? true}
                />
            </SettingsSection>
            <SettingsSection title="Profile">
                <ProfileForm
                    bioMax={BIO_MAX}
                    instruments={MAIN_INSTRUMENTS}
                    initial={{
                        bio: p?.bio ?? "",
                        mainInstrument: p?.mainInstrument ?? "",
                        profilePublic: p?.profilePublic ?? true,
                    }}
                />
            </SettingsSection>
        </>
    );
}

function ProfileSkeleton() {
    return (
        <Loading label="Loading your profile…">
            <SectionSkeleton title="Avatar">
                <div className="space-y-5">
                    <div className="flex flex-wrap items-center gap-5">
                        <SkeletonBlock className="cut-lg size-24" />
                        <SkeletonBlock className="cut h-10 w-48" />
                    </div>
                    <SkeletonBlock className="h-5 w-full max-w-xl" />
                    <SkeletonBlock className="h-16 w-full" />
                </div>
            </SectionSkeleton>
            <SectionSkeleton title="Profile">
                <div className="space-y-6">
                    <div className="space-y-3">
                        <SkeletonBlock className="h-4 w-32" />
                        <SkeletonBlock className="h-[7.5rem] w-full sm:h-24" />
                    </div>
                    <SkeletonField
                        label="Bio"
                        hint="0 of 160 characters. One line about you and what you play."
                    />
                    <SkeletonField
                        label="Main instrument"
                        hint="Shown next to your name on your profile."
                    />
                    <SkeletonBlock className="cut h-12 w-40" />
                </div>
            </SectionSkeleton>
        </Loading>
    );
}
