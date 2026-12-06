import type { ReactNode } from "react";
import { badge, type BadgeId } from "@/lib/badges";
import { cn } from "@/lib/utils";

/*
 * Badges as the site draws them: a small cut-corner tile in the badge's colour, with a line icon in the same
 * stroke style as the site's other icons (48-unit box, round caps), and the name in the tracked eyebrow type.
 */

const icon = {
  viewBox: "0 0 48 48",
  fill: "none",
  stroke: "currentColor",
  strokeWidth: 3,
  strokeLinecap: "round" as const,
  strokeLinejoin: "round" as const,
  "aria-hidden": true,
};

const ICONS: Record<BadgeId, ReactNode> = {
  // A guitar pick with a heart in it.
  supporter: (
    <svg {...icon}>
      <path d="M24 43C15 34 7 24 7 15c0-5 6-8 17-8s17 3 17 8c0 9-8 19-17 28z" />
      <path d="M24 30l-6.2-6.3a3.8 3.8 0 0 1 5.4-5.4l.8.8.8-.8a3.8 3.8 0 0 1 5.4 5.4z" />
    </svg>
  ),
  // An alpha, on the strike line.
  "pre-alpha": (
    <svg {...icon}>
      <path d="M35 14c-2 8-4 14-5 18s1 6 4 6" />
      <path d="M32 24c-2-7-6-10-11-10-6 0-9 5-9 11s3 11 9 11c6 0 10-6 11-12" />
      <path d="M6 43h36" opacity={0.6} />
    </svg>
  ),
  // A highway with gems on it, going up.
  publisher: (
    <svg {...icon}>
      <path d="M14 43L19 5h10l5 38z" />
      <path d="M24 29V15M18.5 20.5L24 15l5.5 5.5" />
      <path d="M16 36h6M26 36h6" />
    </svg>
  ),
};

/** The icon tile on its own. */
export function BadgeIcon({ id, size = "md", dim = false }: { id: BadgeId; size?: "sm" | "md" | "lg"; dim?: boolean }) {
  const b = badge(id);
  const box = { sm: "size-7 p-1", md: "size-10 p-1.5", lg: "size-14 p-2" }[size];
  return (
    <span
      className={cn("cut-sm inline-flex shrink-0 items-center justify-center border [&>svg]:size-full", box, dim && "opacity-40 grayscale")}
      style={{ color: b?.color, borderColor: `${b?.color}66`, background: `${b?.color}1f` }}
    >
      {ICONS[id]}
    </span>
  );
}

/** A row of earned badges for a profile header: icon and name, the description as a tooltip and for screen readers. */
export function BadgeRow({ badges, className }: { badges: { id: BadgeId; name: string; description: string; awardedAt: Date }[]; className?: string }) {
  if (badges.length === 0) return null;
  return (
    <ul aria-label="Badges" className={cn("flex flex-wrap gap-2", className)}>
      {badges.map((b) => (
        <li key={b.id} title={`${b.description} Since ${since(b.awardedAt)}.`} className="cut-sm flex items-center gap-2 border border-white/12 bg-white/4 py-1 pr-3 pl-1">
          <BadgeIcon id={b.id} size="sm" />
          <span className="eyebrow text-[11px] font-semibold text-white">{b.name}</span>
          <span className="sr-only">
            : {b.description} Since {since(b.awardedAt)}.
          </span>
        </li>
      ))}
    </ul>
  );
}

export const since = (d: Date) => new Date(d).toLocaleDateString("en-US", { year: "numeric", month: "long", timeZone: "UTC" });
