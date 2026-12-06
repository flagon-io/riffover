import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { BadgeIcon, since } from "@/components/badges/Badges";
import SupportForm from "@/components/sections/SupportForm";
import { RowSkeleton, SectionSkeleton, SettingsHeader, SettingsSection, Tag } from "@/components/settings/Section";
import { Loading, SkeletonBlock, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { BADGES } from "@/lib/badges";
import { listBadges } from "@/lib/server/badges";
import { listDonations } from "@/lib/server/donations";
import { paymentsEnabled } from "@/lib/server/payments";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Support and badges" };

const when = (d: Date) => new Date(d).toLocaleDateString("en-US", { year: "numeric", month: "short", day: "numeric", timeZone: "UTC" });
const money = (cents: number, currency: string) => new Intl.NumberFormat("en-US", { style: "currency", currency: currency.toUpperCase() }).format(cents / 100);

const intro = "Your badges, and supporting Riffover. The game is free and a tip unlocks nothing in it: it keeps development going and earns the SUPPORTER badge.";

export default function SupportSettingsPage() {
  return (
    <>
      <SettingsHeader group="Account" title="Support and badges" intro={intro} />
      <Suspense fallback={<SupportSkeleton />}>
        <Support />
      </Suspense>
    </>
  );
}

async function Support() {
  const user = await settingsUser("/settings/support");
  const [earned, donations] = await Promise.all([listBadges(user.id), listDonations(user.id)]);
  const at = new Map(earned.map((b) => [b.id, b.awardedAt]));
  return (
    <>
      <SettingsSection title="Badges" aside={<span className="font-mono text-xs text-white/60">{earned.length} of {BADGES.length}</span>}>
        <p className="text-sm text-white/65">
          Earned badges show on{" "}
          <Link href={`/u/${user.username}`} className="text-amber underline-offset-4 hover:underline">
            your profile
          </Link>{" "}
          while it&apos;s public.
        </p>
        <ul className="border-t border-white/8">
          {BADGES.map((b) => {
            const got = at.get(b.id);
            return (
              <li key={b.id} className="flex items-start gap-4 border-b border-white/8 py-4">
                <BadgeIcon id={b.id} dim={!got} />
                <div className="min-w-0 flex-1">
                  <p className="eyebrow text-[12px] font-semibold text-white">{b.name}</p>
                  <p className="mt-1 text-sm text-white/65">{got ? `${b.description} Since ${since(got)}.` : b.how}</p>
                </div>
                {got ? <Tag tone="green">Earned</Tag> : <Tag>Not yet</Tag>}
              </li>
            );
          })}
        </ul>
      </SettingsSection>

      <SettingsSection title="Your support" aside={donations.length > 0 ? <Tag tone="amber">Supporter</Tag> : undefined}>
        {donations.length > 0 ? (
          <>
            <p className="text-sm text-white/65">Thank you. Only you see this list; your profile shows the badge, never amounts.</p>
            <table className="w-full border-collapse text-sm">
              <caption className="sr-only">Your support payments</caption>
              <thead>
                <tr className="border-b border-white/10">
                  <th scope="col" className="eyebrow py-3 pr-4 text-left text-[10px] font-semibold text-white/60">
                    Date
                  </th>
                  <th scope="col" className="eyebrow py-3 text-right text-[10px] font-semibold text-white/60">
                    Amount
                  </th>
                </tr>
              </thead>
              <tbody>
                {donations.map((d) => (
                  <tr key={d.id} className="border-b border-white/8">
                    <td className="py-3 pr-4 text-white/80">{when(d.createdAt)}</td>
                    <td className="py-3 text-right font-mono tabular-nums text-white">{money(d.amount, d.currency)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </>
        ) : (
          <p className="text-sm text-white/65">
            Nothing yet. Support you give while signed in shows up here straight away, and so does support given with{" "}
            <b className="text-white">{user.email}</b> {user.emailVerified ? "from anywhere." : "once you verify it."}
            {!user.emailVerified && (
              <>
                {" "}
                <Link href="/settings/account" className="text-amber underline-offset-4 hover:underline">
                  Verify your email
                </Link>
              </>
            )}
          </p>
        )}
      </SettingsSection>

      <SettingsSection title="Chip in">
        {paymentsEnabled() ? (
          <div className="max-w-xl">
            <SupportForm />
          </div>
        ) : (
          <p className="text-sm text-white/65">Support isn&apos;t switched on right now. Riffover is free either way.</p>
        )}
      </SettingsSection>
    </>
  );
}

function SupportSkeleton() {
  return (
    <Loading label="Loading your badges and support…">
      <SectionSkeleton title="Badges">
        <p className="text-sm">
          <SkeletonText>Earned badges show on your profile while it&apos;s public.</SkeletonText>
        </p>
        <div className="border-t border-white/8">
          {BADGES.map((b) => (
            <div key={b.id} className="flex items-start gap-4 border-b border-white/8 py-4">
              <SkeletonBlock className="size-10 shrink-0" />
              <div className="min-w-0 flex-1">
                <SkeletonLine className="eyebrow text-[12px]" width="8rem" />
                <SkeletonLine className="mt-1 text-sm" width="70%" />
              </div>
              <SkeletonBlock className="h-6 w-16" />
            </div>
          ))}
        </div>
      </SectionSkeleton>
      <SectionSkeleton title="Your support">
        <RowSkeleton action={false} />
      </SectionSkeleton>
    </Loading>
  );
}
