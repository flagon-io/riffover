import type { Difficulty, ChartParts, ChartSummary, Instrument } from "../chart-stats";
import { decodeText } from "./text";

/**
 * The community notes.chart text format, read the way game/src/Charts/Import/DotChart.cs reads it:
 * `[Section]` headers, each followed by a `{ … }` block of `tick = TYPE values` lines.
 *  - [Song]: Key = value metadata (Resolution, Offset, Name, Artist…);
 *  - [SyncTrack]: `B 120000` tempo in thousandths of a BPM, `TS 4` time signatures;
 *  - [Events]: sections;
 *  - instrument tracks [EasySingle] … [ExpertSingle] (lead guitar; DoubleGuitar when there's no lead),
 *    DoubleBass (or SingleBass), DoubleRhythm, Keyboard, Drums. `N lane length`: guitar lanes 0-4 and 7
 *    (open); drum lanes 0-5, and 32 is Expert+'s double kick.
 */

const DIFFS: [Difficulty, string][] = [
  ["easy", "Easy"],
  ["medium", "Medium"],
  ["hard", "Hard"],
  ["expert", "Expert"],
];

const TRACKS: [Instrument, string[]][] = [
  ["guitar", ["Single", "DoubleGuitar"]],
  ["bass", ["DoubleBass", "SingleBass"]],
  ["rhythm", ["DoubleRhythm"]],
  ["keys", ["Keyboard"]],
  ["drums", ["Drums"]],
];

export const DOUBLE_KICK_LANE = 32;

/** Sections by name (case-insensitive), each a list of lines. Throws when it isn't a .chart file. */
export function parseChartSections(input: Uint8Array | string) {
  const text = typeof input === "string" ? input : decodeText(input);
  const sections = new Map<string, string[]>();
  let current: string[] | null = null;
  for (const raw of text.split("\n")) {
    const line = raw.trim().replace(/^[﻿\0]+|[﻿\0]+$/g, "");
    if (!line || line.startsWith("//")) continue;
    if (line[0] === "[" && line.endsWith("]")) {
      const name = line.slice(1, -1).trim().toLowerCase();
      current = sections.get(name) ?? [];
      sections.set(name, current);
      continue;
    }
    if (line === "{" || line === "}") continue;
    current?.push(line);
  }
  if (!sections.has("song") && !sections.has("synctrack")) throw new Error("it isn't a .chart file (no [Song] or [SyncTrack] section)");
  return sections;
}

/** "768 = N 2 192" → [768, "N", ["2", "192"]]. */
function event(line: string): [number, string, string[]] | null {
  const eq = line.indexOf("=");
  if (eq <= 0) return null;
  const tick = Number(line.slice(0, eq).trim());
  if (!Number.isInteger(tick) || tick < 0) return null;
  const body = line.slice(eq + 1).trim().split(/[ \t]+/);
  const type = (body[0] ?? "").toUpperCase();
  return type ? [tick, type, body.slice(1)] : null;
}

/** The [Song] section's key/value pairs (quotes removed, keys lower-case). */
export function chartSongPairs(sections: Map<string, string[]>): [string, string][] {
  const out: [string, string][] = [];
  for (const line of sections.get("song") ?? []) {
    const eq = line.indexOf("=");
    if (eq <= 0) continue;
    const v = line.slice(eq + 1).trim();
    out.push([line.slice(0, eq).trim().toLowerCase(), v.length >= 2 && v.startsWith('"') && v.endsWith('"') ? v.slice(1, -1) : v]);
  }
  return out;
}

/** Parts, note counts and tempo of a notes.chart. Throws (with a reason a person can read) when it isn't one the game can play. */
export function readDotChart(bytes: Uint8Array | string): ChartSummary {
  const sections = parseChartSections(bytes);
  const parts: ChartParts = {};
  for (const [inst, names] of TRACKS) {
    const drums = inst === "drums";
    for (const name of names) {
      const counts: Partial<Record<Difficulty, number>> = {};
      let doubleKicks = 0;
      for (const [d, prefix] of DIFFS) {
        const lines = sections.get(`${prefix}${name}`.toLowerCase());
        if (!lines) continue;
        let n = 0;
        for (const line of lines) {
          const e = event(line);
          if (!e || e[1] !== "N" || !e[2].length) continue;
          const lane = Number(e[2][0]);
          if (!Number.isInteger(lane)) continue;
          if ((lane >= 0 && lane <= 4) || (drums && lane === 5) || (!drums && lane === 7)) n++;
          else if (drums && lane === DOUBLE_KICK_LANE && d === "expert") doubleKicks++;
        }
        if (n > 0) counts[d] = n;
      }
      if (drums && counts.expert && doubleKicks > 0) counts.expert_plus = counts.expert + doubleKicks;
      if (Object.keys(counts).length) {
        parts[inst] = counts;
        break;
      }
    }
  }
  if (!Object.keys(parts).length) throw new Error("it has no part Riffover can play ([ExpertSingle], [ExpertDoubleBass], [ExpertDrums] and so on, with notes)");
  let bpm: number | null = null;
  for (const line of sections.get("synctrack") ?? []) {
    const e = event(line);
    const milli = e && e[1] === "B" ? Number(e[2][0]) : NaN;
    if (milli > 0) {
      bpm = Math.round(milli / 1000);
      break;
    }
  }
  return { parts, bpm };
}
