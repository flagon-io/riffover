/*
 * Chart ratings: 👍 or 👎 from players who finished a run of the chart (docs/api.md, "Rating a chart").
 * Pure, so the website, the API and tests share it.
 */

export type Rating = { up: number; down: number };

/** z for a 95% confidence interval. */
const Z = 1.96;

/**
 * The lower bound of the Wilson score interval on the 👍 share: what a listing ranks by. A chart with a few
 * votes, all 👍, ranks below one with hundreds that are nearly all 👍, because it might just be lucky so far.
 * 0 with no votes.
 */
export function wilsonLowerBound({ up, down }: Rating, z = Z): number {
  const n = up + down;
  if (n <= 0) return 0;
  const p = up / n;
  const z2 = z * z;
  return (p + z2 / (2 * n) - z * Math.sqrt((p * (1 - p) + z2 / (4 * n)) / n)) / (1 + z2 / n);
}

export const ratingCount = (r: Rating | null | undefined) => (r ? r.up + r.down : 0);

/** The 👍 share as a whole percent, or null with no votes. */
export function upPercent(r: Rating | null | undefined): number | null {
  const n = ratingCount(r);
  return r && n > 0 ? Math.round((r.up / n) * 100) : null;
}

/** "94% liked · 210 ratings", or "No ratings yet". */
export function ratingSummary(r: Rating | null | undefined): string {
  const pct = upPercent(r);
  if (pct === null) return "No ratings yet";
  const n = ratingCount(r);
  return `${pct}% liked · ${n.toLocaleString("en-US")} rating${n === 1 ? "" : "s"}`;
}

/** The request body's vote: "up" → 1, "down" → -1, anything else → null. */
export function parseVote(v: unknown): 1 | -1 | null {
  return v === "up" ? 1 : v === "down" ? -1 : null;
}

export const voteName = (v: number | null | undefined): "up" | "down" | null => (v === 1 ? "up" : v === -1 ? "down" : null);

/** The listings that can be rated: Riffover's own source, as play.song_source and Explore's index keys name them. */
export const RATEABLE_ID = /^(official:[a-z0-9][a-z0-9-]{0,63}|community:[0-9a-f-]{36})$/;
