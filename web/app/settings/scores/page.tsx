import type { Metadata } from "next";
import Link from "next/link";
import { Suspense } from "react";
import { SettingsHeader, SettingsSection, SectionSkeleton } from "@/components/settings/Section";
import { Loading, SkeletonLine, SkeletonText } from "@/components/skeleton";
import { uploadSummary } from "@/lib/server/scores";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Scores" };

const when = (d: Date) => d.toLocaleDateString("en", { year: "numeric", month: "short", day: "numeric" });
const STATS = ["Scores uploaded", "On leaderboards", "Held for review", "Last upload"] as const;

export default function ScoresSettingsPage() {
  return (
    <>
      <SettingsHeader group="Riffover" title="Scores" intro="What the game has uploaded for you, and how it gets here." />
      <Suspense fallback={<SummarySkeleton />}>
        <Summary />
      </Suspense>
      <SettingsSection title="How uploading works">
        <ol className="max-w-2xl list-decimal space-y-2 pl-5 text-sm leading-relaxed text-white/70">
          <li>
            Sign the game in once, under <span className="eyebrow text-[11px] text-white">Settings → Account → Sign in</span>. Your signed-in copies are listed under{" "}
            <Link href="/settings/devices" className="text-amber underline-offset-4 hover:underline">
              Devices
            </Link>
            .
          </li>
          <li>When you finish a song, the game sends the score with a replay of your inputs.</li>
          <li>The server plays your inputs back against the chart to check the score.</li>
          <li>
            A run that looks impossible is held until a person watches the replay. It never counts against you while it waits. More on{" "}
            <Link href="/fair-play" className="text-amber underline-offset-4 hover:underline">
              fair play
            </Link>
            .
          </li>
        </ol>
      </SettingsSection>
      <SettingsSection title="Your data">
        <p className="max-w-2xl text-sm leading-relaxed text-white/70">Every score you&apos;ve uploaded, as a JSON file: song, part, difficulty, score, accuracy, when you played it and its review status.</p>
        <a
          href="/settings/scores/export"
          download
          className="cut inline-flex h-12 items-center justify-center border border-white/25 px-6 text-sm font-bold uppercase tracking-[0.06em] text-white transition-colors hover:border-white/60 hover:bg-white/5"
        >
          Download my data
        </a>
      </SettingsSection>
    </>
  );
}

const gridClass = "grid grid-cols-2 gap-px border border-white/10 bg-white/10 sm:grid-cols-4";

async function Summary() {
  const user = await settingsUser("/settings/scores");
  const s = await uploadSummary(user.id);
  const values = [s.plays.toLocaleString("en"), s.ranked.toLocaleString("en"), s.flagged.toLocaleString("en"), s.lastUploadAt ? when(s.lastUploadAt) : "Never"];
  return (
    <SettingsSection title="Summary">
      <dl className={gridClass}>
        {STATS.map((label, i) => (
          <div key={label} className="bg-night p-4">
            <dt className="eyebrow text-[10px] text-white/60">{label}</dt>
            <dd className={`mt-2 font-display text-3xl uppercase ${label === "Held for review" && s.flagged > 0 ? "text-amber" : "text-white"}`}>{values[i]}</dd>
          </div>
        ))}
      </dl>
      {s.plays === 0 && <p className="text-sm text-white/60">Nothing uploaded yet. Sign the game in and finish a song.</p>}
    </SettingsSection>
  );
}

function SummarySkeleton() {
  return (
    <Loading label="Loading your scores…">
      <SectionSkeleton title="Summary">
        <div className={gridClass}>
          {STATS.map((label) => (
            <div key={label} className="bg-night p-4">
              <span className="eyebrow block text-[10px]">
                <SkeletonText>{label}</SkeletonText>
              </span>
              <SkeletonLine className="mt-2 font-display text-3xl" width="4rem" />
            </div>
          ))}
        </div>
      </SectionSkeleton>
    </Loading>
  );
}
