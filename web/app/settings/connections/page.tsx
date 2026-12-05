import type { Metadata } from "next";
import { headers } from "next/headers";
import { Suspense } from "react";
import { RowSkeleton, SettingsHeader, SettingsSection, SectionSkeleton, Tag } from "@/components/settings/Section";
import { Loading } from "@/components/skeleton";
import { getAuth } from "@/lib/server/auth";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Connections" };

const when = (d: Date) => new Date(d).toLocaleDateString("en", { year: "numeric", month: "short", day: "numeric" });
const PROVIDERS: Record<string, { name: string; text: string }> = {
  credential: { name: "Email and password", text: "Sign in with your email address and password." },
};

export default function ConnectionsSettingsPage() {
  return (
    <>
      <SettingsHeader group="Access" title="Connections" intro="The ways you can sign in to your Riffover account." />
      <Suspense fallback={<ConnectionsSkeleton />}>
        <Connections />
      </Suspense>
      <SettingsSection title="Coming later">
        <div className="border-t border-white/[0.08]">
          <div className="flex flex-col gap-3 border-b border-white/[0.08] py-4 sm:flex-row sm:items-center sm:justify-between">
            <div className="min-w-0">
              <p className="font-semibold text-white">Steam</p>
              <p className="mt-1 max-w-xl text-sm leading-relaxed text-white/60">
                Sign in with your Steam account, and let the game sign in through Steam without a code. Not available yet; until then, sign in with your email and password.
              </p>
            </div>
            <Tag>Coming later</Tag>
          </div>
        </div>
      </SettingsSection>
    </>
  );
}

async function Connections() {
  await settingsUser("/settings/connections");
  const auth = await getAuth();
  const accounts = await auth.api.listUserAccounts({ headers: await headers() });
  return (
    <SettingsSection title="Connected">
      <ul className="border-t border-white/[0.08]">
        {accounts.map((a) => {
          const p = PROVIDERS[a.providerId] ?? { name: a.providerId, text: "" };
          return (
            <li key={a.id} className="flex flex-col gap-3 border-b border-white/[0.08] py-4 sm:flex-row sm:items-center sm:justify-between">
              <div className="min-w-0">
                <p className="font-semibold text-white">{p.name}</p>
                <p className="mt-1 text-sm text-white/60">{[p.text, `since ${when(a.createdAt)}`].filter(Boolean).join(" · ")}</p>
              </div>
              <Tag tone="green">Connected</Tag>
            </li>
          );
        })}
      </ul>
    </SettingsSection>
  );
}

function ConnectionsSkeleton() {
  return (
    <Loading label="Loading your connections…">
      <SectionSkeleton title="Connected">
        <div className="border-t border-white/[0.08]">
          <RowSkeleton />
        </div>
      </SectionSkeleton>
    </Loading>
  );
}
