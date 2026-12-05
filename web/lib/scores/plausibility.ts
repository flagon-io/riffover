import { lastNoteEnd } from "./chart";
import type { Replay, ReplayResult } from "./replay";

/**
 * Checks for runs no person plays. They flag a score for review; they never reject it. A flagged score
 * stays off public leaderboards until an admin looks at its replay (web/app/admin/scores). The game is
 * open source, so nothing here is a secret: a careful bot can stay under every threshold, and that's
 * what reports and replay review are for. Thresholds are deliberately loose so real players are never
 * flagged for being good.
 */

export type Flag = "tight-timing" | "exact-timing" | "input-rate" | "duration";

export const PLAUSIBILITY = {
  /** Hits needed before timing statistics mean anything. */
  minHits: 50,
  /** Standard deviation of hit timing below this (seconds) is inhumanly tight. Good players sit around 15 to 30 ms. */
  minStdDev: 0.004,
  /** A hit within this of the note's exact time (seconds) counts as "exactly on" it. */
  exactWithin: 0.0002,
  /** More than this share of hits exactly on the note is a script (a person lands about 1% there). */
  maxExactShare: 0.2,
  /** Most strums (and taps) in any one second. Fast tremolo picking is about 15 a second. */
  maxStrumsPerSec: 28,
  /** Most inputs of any kind in any one second. */
  maxInputsPerSec: 90,
  /** A completed run may end at most this long after the chart's last note (seconds), the song's tail included. */
  maxTailSec: 15 * 60,
};

export type Plausibility = { flags: Flag[]; stats: { hitStdDevMs: number | null; exactShare: number | null; peakStrumsPerSec: number; peakInputsPerSec: number } };

export function checkPlausibility(replay: Replay, result: ReplayResult): Plausibility {
  const flags: Flag[] = [];
  const o = result.offsets;
  let std: number | null = null;
  let exact: number | null = null;
  if (o.length >= PLAUSIBILITY.minHits) {
    const mean = o.reduce((s, x) => s + x, 0) / o.length;
    std = Math.sqrt(o.reduce((s, x) => s + (x - mean) ** 2, 0) / o.length);
    exact = o.filter((x) => Math.abs(x) <= PLAUSIBILITY.exactWithin).length / o.length;
    if (std < PLAUSIBILITY.minStdDev) flags.push("tight-timing");
    if (exact > PLAUSIBILITY.maxExactShare) flags.push("exact-timing");
  }

  const strums = replay.events.filter((e) => e[1] === "S" || e[1] === "T" || e[1] === "O").map((e) => e[0]);
  const all = replay.events.map((e) => e[0]);
  const peakStrums = peakPerSecond(strums);
  const peakInputs = peakPerSecond(all);
  if (peakStrums > PLAUSIBILITY.maxStrumsPerSec || peakInputs > PLAUSIBILITY.maxInputsPerSec) flags.push("input-rate");

  // A "completed" run must reach the end of the chart, and not run on absurdly long after it.
  const end = replay.endedAt / 1e6;
  const last = lastNoteEnd(replay.chart);
  if (replay.outcome === "completed" && (!result.resolved || end > last + PLAUSIBILITY.maxTailSec)) flags.push("duration");

  return {
    flags,
    stats: { hitStdDevMs: std === null ? null : Math.round(std * 10000) / 10, exactShare: exact, peakStrumsPerSec: peakStrums, peakInputsPerSec: peakInputs },
  };
}

/** The most timestamps (µs, sorted) in any one-second window. */
export function peakPerSecond(times: number[]) {
  let best = 0;
  let lo = 0;
  for (let hi = 0; hi < times.length; hi++) {
    while (times[hi] - times[lo] >= 1_000_000) lo++;
    best = Math.max(best, hi - lo + 1);
  }
  return best;
}
