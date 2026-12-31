/**
 * What the game sends (game/src/Platform/UsageCounts.cs). Anything that isn't exactly this is refused, so nothing else
 * can be stored, by mistake or on purpose.
 */
export interface Ping {
  /** The game was opened, or a song was played to its end. */
  event: "opened" | "played";
  /** The build number; 0 for one built by hand. */
  build: number;
  os: "windows" | "macos" | "linux";
  /** What this is the first such ping of, on that PC (UTC; weeks start on Monday). Always has "day". */
  first: ("day" | "week" | "month")[];
}

export const MAX_PING_BYTES = 256;

const KEYS = ["build", "event", "first", "os"];
const FIRSTS = ["day", "week", "month"];

/** The ping in a request's body, or null when it isn't one. */
export function parsePing(body: string): Ping | null {
  if (body.length > MAX_PING_BYTES) return null;
  let p: unknown;
  try {
    p = JSON.parse(body);
  } catch {
    return null;
  }
  if (typeof p !== "object" || p === null || Array.isArray(p)) return null;
  if (Object.keys(p).sort().join() !== KEYS.join()) return null;
  const { event, build, os, first } = p as Record<string, unknown>;
  if (event !== "opened" && event !== "played") return null;
  if (typeof build !== "number" || !Number.isInteger(build) || build < 0 || build > 1_000_000) return null;
  if (os !== "windows" && os !== "macos" && os !== "linux") return null;
  if (!Array.isArray(first) || !first.includes("day") || new Set(first).size !== first.length) return null;
  if (!first.every((f) => FIRSTS.includes(f))) return null;
  return { event, build, os, first };
}

/** One row. scripts/counts.ts reads the columns by position: change both together. */
export function toDataPoint(p: Ping): AnalyticsEngineDataPoint {
  const is = (f: Ping["first"][number]) => (p.first.includes(f) ? 1 : 0);
  return {
    indexes: [p.event],
    blobs: [p.event, p.os, String(p.build)],
    doubles: [is("day"), is("week"), is("month")],
  };
}
