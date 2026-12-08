import type { Metadata } from "next";
import { Suspense } from "react";
import { PeopleList } from "@/components/settings/FriendsLists";
import { RowSkeleton, SettingsHeader, SettingsSection, SectionSkeleton } from "@/components/settings/Section";
import { Loading } from "@/components/skeleton";
import { listFollows } from "@/lib/server/profiles";
import { followBack, unfollow } from "../actions";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Friends" };

const count = (n: number) => <span className="eyebrow text-[11px] text-white/60">{n}</span>;

export default function FriendsSettingsPage() {
  return (
    <>
      <SettingsHeader
        group="Riffover"
        title="Friends"
        intro="Follow a player from their profile to see their scores. When you follow each other, you're friends: you see when each other is online in Riffover, and can join each other's rooms. Nobody is told when you unfollow them."
      />
      <Suspense fallback={<FriendsSkeleton />}>
        <Friends />
      </Suspense>
    </>
  );
}

async function Friends() {
  const user = await settingsUser("/settings/friends");
  const [following, followers] = await Promise.all([listFollows(user.id, "following"), listFollows(user.id, "followers")]);
  // Friends who are online first.
  following.sort((a, b) => Number(b.presence?.online ?? false) - Number(a.presence?.online ?? false));
  return (
    <>
      <SettingsSection title="Following" aside={count(following.length)}>
        {following.length === 0 ? (
          <p className="text-sm text-white/60">You don&apos;t follow anyone yet. Open a player&apos;s profile from a leaderboard and choose Follow.</p>
        ) : (
          <PeopleList people={following} verb="Followed" unfollow={unfollow} />
        )}
      </SettingsSection>
      <SettingsSection title="Followers" aside={count(followers.length)}>
        {followers.length === 0 ? <p className="text-sm text-white/60">Nobody follows you yet.</p> : <PeopleList people={followers} verb="Followed you" followBack={followBack} />}
      </SettingsSection>
    </>
  );
}

function FriendsSkeleton() {
  return (
    <Loading label="Loading your friends…">
      <SectionSkeleton title="Following">
        <div className="border-t border-white/[0.08]">
          <RowSkeleton />
          <RowSkeleton />
        </div>
      </SectionSkeleton>
      <SectionSkeleton title="Followers">
        <div className="border-t border-white/[0.08]">
          <RowSkeleton action={false} />
        </div>
      </SectionSkeleton>
    </Loading>
  );
}
