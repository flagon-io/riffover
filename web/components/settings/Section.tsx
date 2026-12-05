import type { ReactNode } from "react";
import { Loading, SkeletonLine, SkeletonText } from "@/components/skeleton";

/*
 * The pieces of a /settings page, in the site's console language: a tracked mono eyebrow, an Anton title,
 * then sections separated by thin rules. No rounded cards.
 */

/** The top of a settings page: "Settings · Access" over the section's name and a line about it. */
export function SettingsHeader({ group, title, intro }: { group: string; title: string; intro?: ReactNode }) {
  return (
    <header className="border-b border-white/10 pb-6">
      <p className="eyebrow text-[11px] text-amber">
        Settings <span className="text-white/60">·</span> {group}
      </p>
      <h1 className="mt-2 font-display text-4xl uppercase leading-[0.95] sm:text-5xl">{title}</h1>
      {intro && <p className="mt-3 max-w-2xl text-white/65">{intro}</p>}
    </header>
  );
}

/** One block of settings under a rule. `aside` sits on the title's line (a link, a count). */
export function SettingsSection({ title, id, aside, children, tone }: { title: string; id?: string; aside?: ReactNode; children: ReactNode; tone?: "danger" }) {
  return (
    <section id={id} className="scroll-mt-24 border-b border-white/10 py-8 last:border-b-0">
      <div className="flex flex-wrap items-baseline justify-between gap-3">
        <h2 className={`font-display text-2xl uppercase sm:text-3xl ${tone === "danger" ? "text-lane-red" : ""}`}>{title}</h2>
        {aside}
      </div>
      <div className="mt-5 space-y-5">{children}</div>
    </section>
  );
}

/** A section as it loads: its known title drawn as bars, then whatever skeleton the content needs. */
export function SectionSkeleton({ title, aside, children }: { title: string; aside?: ReactNode; children: ReactNode }) {
  return (
    <div className="border-b border-white/10 py-8 last:border-b-0">
      <div className="flex flex-wrap items-baseline justify-between gap-3">
        <span className="font-display text-2xl uppercase sm:text-3xl">
          <SkeletonText>{title}</SkeletonText>
        </span>
        {aside}
      </div>
      <div className="mt-5 space-y-5">{children}</div>
    </div>
  );
}

/** A list row skeleton like SettingsRow: a name line and a detail line, with room for a button on the right. */
export function RowSkeleton({ action = true }: { action?: boolean }) {
  return (
    <div className="flex flex-col gap-3 border-b border-white/[0.08] py-4 sm:flex-row sm:items-center sm:justify-between">
      <div className="min-w-0 flex-1">
        <SkeletonLine className="font-semibold" width="12rem" />
        <SkeletonLine className="mt-1 text-sm" width="18rem" />
      </div>
      {action && <span className="skeleton cut-sm block h-9 w-28" />}
    </div>
  );
}

export function SettingsLoading({ label, children }: { label: string; children: ReactNode }) {
  return <Loading label={label}>{children}</Loading>;
}

/** A small square-cornered state label: "This device", "Friend", "Confirmed". */
export function Tag({ children, tone = "muted" }: { children: ReactNode; tone?: "muted" | "amber" | "green" | "red" }) {
  const tones = { muted: "bg-white/10 text-white/60", amber: "bg-amber/15 text-amber", green: "bg-lane-green/15 text-lane-green", red: "bg-lane-red/15 text-lane-red" };
  return <span className={`cut-xs eyebrow inline-flex h-6 items-center px-2 text-[10px] font-semibold whitespace-nowrap ${tones[tone]}`}>{children}</span>;
}

/** Ghost button in the small cut, for small row actions (sign out a device, unfollow). */
export const rowButtonClass =
  "cut-sm inline-flex h-9 items-center justify-center border border-white/20 px-4 font-mono text-[11px] font-semibold uppercase tracking-[0.18em] text-white/85 transition-colors hover:border-white/50 hover:bg-white/5 disabled:cursor-not-allowed disabled:opacity-50";
