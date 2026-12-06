/**
 * Badges a player can earn, in the order profiles show them. Only things the server can check for itself:
 * each badge says exactly what earns it, and lib/server/badges.ts awards it when that happens. A badge, once
 * earned, stays. The icons are in components/badges/BadgeIcon.tsx, keyed by id.
 */
export const BADGES = [
  {
    id: "supporter",
    name: "Supporter",
    description: "Chipped in to support Riffover's development.",
    /** How to earn it, for the player's own settings. */
    how: "Support Riffover with any amount on the download page. Signed in, it's added straight away; otherwise it's added when you verify the email you gave Stripe on an account.",
    color: "#ffb22e",
  },
  {
    id: "pre-alpha",
    name: "Pre-alpha player",
    description: "Made an account while Riffover was in pre-alpha.",
    how: "Make an account while Riffover is in pre-alpha.",
    color: "#ff2e88",
  },
  {
    id: "publisher",
    name: "Publisher",
    description: "Shared a chart that was approved on Explore.",
    how: "Share a chart on Explore, from STUDIO in the game or the upload page, and have it approved.",
    color: "#3ddc84",
  },
] as const;

export type BadgeId = (typeof BADGES)[number]["id"];
export type Badge = (typeof BADGES)[number];

export const badge = (id: string): Badge | undefined => BADGES.find((b) => b.id === id);
export const isBadgeId = (id: string): id is BadgeId => BADGES.some((b) => b.id === id);

/**
 * When pre-alpha ends: accounts made before this get PRE-ALPHA PLAYER. Null while Riffover is still in
 * pre-alpha, so every new account gets it. Set a date (it applies from then on; nothing is taken back).
 */
export const PRE_ALPHA_UNTIL = null as Date | null; // e.g. new Date("2027-06-01T00:00:00Z")

export const inPreAlpha = (at: Date = new Date()) => PRE_ALPHA_UNTIL === null || at < PRE_ALPHA_UNTIL;

/** An earned badge as pages and the API see it. */
export type EarnedBadge = { id: BadgeId; name: string; description: string; awardedAt: Date };
