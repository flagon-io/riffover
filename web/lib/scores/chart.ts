import { createHash } from "node:crypto";

/**
 * The canonical judge chart and its fingerprint: the TypeScript twin of game/src/Online/JudgeChart.cs.
 *
 * A judge chart is exactly what the judge reads for one part: the notes of one instrument at one difficulty
 * (with their flags), the beat grid and tempo, the natural HOPO threshold, the part's Surge phrases
 * (the chart's own, or the ones the game planned with SurgePlanner), and the markers that change scoring:
 * lanes (rolls, tremolos, trills), solos, drum fills and the big rock ending. Every number is an integer (times in tenths of a millisecond, tempo
 * in thousandths of a BPM, HOPO threshold in millionths of a beat), so the serialization below is byte for
 * byte the game's. The fingerprint is the SHA-256 of that serialization: it identifies the notes, not the
 * file they came from. Shared fixtures: tools/fixtures/judge-replays.json.
 */

export const TIME_SCALE = 10000;
export const FLAG_OPEN = 1;
export const FLAG_HOPO = 2;
export const FLAG_STRUM = 4;
export const FLAG_TAP = 8;

/** Open-ended ids ("guitar", "expert", "expert_plus", …): charts carry whatever parts and difficulties they have. */
const ID = /^[a-z][a-z0-9_]{0,31}$/;

export type JudgeChart = {
  instrument: string;
  difficulty: string;
  bpm: number;
  hopoThreshold: number | null;
  beats: number[];
  /** [time, lane, length, flags] */
  notes: [number, number, number, number][];
  /** [time, length]: the chart's own phrases, or the ones the game planned for it. */
  surge: [number, number][];
  /** [time, length, kind]: kind 0 = single (roll, tremolo), 1 = double (swell, trill). */
  lanes: [number, number, number][];
  /** [time, length] */
  solos: [number, number][];
  /** [time, length]: drum fills (empty on other parts). */
  fills: [number, number][];
  /** [time, length] of the big rock ending, or null. */
  ending: [number, number] | null;
};

/** Limits on an uploaded chart: generous for any real song, small enough to keep uploads cheap. */
export const CHART_LIMITS = { notes: 20000, beats: 20000, surge: 500, maxTime: 60 * 60 * TIME_SCALE };

const int = (v: unknown, min: number, max: number): v is number => typeof v === "number" && Number.isSafeInteger(v) && v >= min && v <= max;

/** Validates an untrusted chart. Returns the chart or a reason it was refused. Must already be canonical (sorted, deduplicated). */
export function parseJudgeChart(v: unknown): { ok: true; chart: JudgeChart } | { ok: false; reason: string } {
  if (!v || typeof v !== "object") return { ok: false, reason: "chart must be an object" };
  const c = v as Record<string, unknown>;
  if (typeof c.instrument !== "string" || !ID.test(c.instrument)) return { ok: false, reason: "chart.instrument is invalid" };
  if (typeof c.difficulty !== "string" || !ID.test(c.difficulty)) return { ok: false, reason: "chart.difficulty is invalid" };
  if (!int(c.bpm, 1, 10_000_000)) return { ok: false, reason: "chart.bpm is invalid" };
  if (c.hopo_threshold !== null && !int(c.hopo_threshold, 0, 100_000_000)) return { ok: false, reason: "chart.hopo_threshold is invalid" };
  const { notes: maxNotes, beats: maxBeats, surge: maxSurge, maxTime } = CHART_LIMITS;
  if (!Array.isArray(c.beats) || c.beats.length > maxBeats || !c.beats.every((b) => int(b, -maxTime, maxTime))) return { ok: false, reason: "chart.beats is invalid" };
  for (let i = 1; i < c.beats.length; i++) if ((c.beats[i] as number) < (c.beats[i - 1] as number)) return { ok: false, reason: "chart.beats must be in order" };
  if (!Array.isArray(c.notes) || c.notes.length === 0 || c.notes.length > maxNotes) return { ok: false, reason: "chart.notes is invalid" };
  for (const n of c.notes) {
    if (!Array.isArray(n) || n.length !== 4 || !int(n[0], -maxTime, maxTime) || !int(n[1], 0, 15) || !int(n[2], 0, maxTime) || !int(n[3], 0, 15))
      return { ok: false, reason: "chart.notes has an invalid note" };
  }
  const notes = c.notes as JudgeChart["notes"];
  for (let i = 1; i < notes.length; i++) if (compareNotes(notes[i - 1], notes[i]) >= 0) return { ok: false, reason: "chart.notes must be sorted and without duplicates" };
  if (!Array.isArray(c.surge) || c.surge.length > maxSurge) return { ok: false, reason: "chart.surge is invalid" };
  for (const p of c.surge) if (!Array.isArray(p) || p.length !== 2 || !int(p[0], -maxTime, maxTime) || !int(p[1], 0, maxTime)) return { ok: false, reason: "chart.surge is invalid" };
  const surge = c.surge as [number, number][];
  if (!inOrder(surge)) return { ok: false, reason: "chart.surge must be in order" };
  const spans = (key: "solos" | "fills") => {
    const v = c[key];
    if (!Array.isArray(v) || v.length > maxSurge) return null;
    for (const p of v) if (!Array.isArray(p) || p.length !== 2 || !int(p[0], -maxTime, maxTime) || !int(p[1], 0, maxTime)) return null;
    return inOrder(v as [number, number][]) ? (v as [number, number][]) : null;
  };
  const solos = spans("solos");
  if (!solos) return { ok: false, reason: "chart.solos is invalid" };
  const fills = spans("fills");
  if (!fills) return { ok: false, reason: "chart.fills is invalid" };
  if (!Array.isArray(c.lanes) || c.lanes.length > maxSurge) return { ok: false, reason: "chart.lanes is invalid" };
  for (const l of c.lanes) if (!Array.isArray(l) || l.length !== 3 || !int(l[0], -maxTime, maxTime) || !int(l[1], 0, maxTime) || !int(l[2], 0, 1)) return { ok: false, reason: "chart.lanes is invalid" };
  const lanes = c.lanes as [number, number, number][];
  if (!inOrder(lanes)) return { ok: false, reason: "chart.lanes must be in order" };
  const e = c.ending;
  if (e !== null && (!Array.isArray(e) || e.length !== 2 || !int(e[0], -maxTime, maxTime) || !int(e[1], 0, maxTime))) return { ok: false, reason: "chart.ending is invalid" };
  return {
    ok: true,
    chart: {
      instrument: c.instrument,
      difficulty: c.difficulty,
      bpm: c.bpm,
      hopoThreshold: c.hopo_threshold as number | null,
      beats: c.beats as number[],
      notes,
      surge,
      lanes,
      solos,
      fills,
      ending: e as [number, number] | null,
    },
  };
}

/** Rows sorted by each column in turn, as JudgeChart orders them. */
function inOrder(rows: number[][]) {
  for (let i = 1; i < rows.length; i++) {
    const a = rows[i - 1];
    const b = rows[i];
    for (let k = 0; k < a.length; k++) {
      if (a[k] < b[k]) break;
      if (a[k] > b[k]) return false;
    }
  }
  return true;
}

/** The canonical order (time, lane, open, longest first); notes equal on (time, lane, open) are duplicates. */
function compareNotes(a: JudgeChart["notes"][number], b: JudgeChart["notes"][number]) {
  if (a[0] !== b[0]) return a[0] - b[0];
  if (a[1] !== b[1]) return a[1] - b[1];
  return (a[3] & FLAG_OPEN) - (b[3] & FLAG_OPEN);
}

/** The canonical serialization: fixed key order, integers only, no whitespace. */
export function canonicalJson(c: JudgeChart): string {
  const list = (rows: number[][]) => rows.map((r) => `[${r.join(",")}]`).join(",");
  return (
    `{"instrument":${JSON.stringify(c.instrument)},"difficulty":${JSON.stringify(c.difficulty)},"bpm":${c.bpm},"hopo_threshold":${c.hopoThreshold === null ? "null" : c.hopoThreshold}` +
    `,"beats":[${c.beats.join(",")}],"notes":[${list(c.notes)}],"surge":[${list(c.surge)}]` +
    `,"lanes":[${list(c.lanes)}],"solos":[${list(c.solos)}],"fills":[${list(c.fills)}],"ending":${c.ending === null ? "null" : `[${c.ending.join(",")}]`}}`
  );
}

export const fingerprint = (c: JudgeChart) => createHash("sha256").update(canonicalJson(c), "utf8").digest("hex");

export const lastNoteEnd = (c: JudgeChart) => c.notes.reduce((m, n) => Math.max(m, n[0] + n[2]), 0) / TIME_SCALE;

export const isFingerprint = (s: unknown): s is string => typeof s === "string" && /^[0-9a-f]{64}$/.test(s);

/** Chart.BeatLengthAt: seconds per beat near a song time, from the beat grid (falls back to the BPM). */
export function beatLengthAt(beatsSec: number[], bpm: number, t: number) {
  const fallback = 60.0 / Math.min(240, Math.max(40, bpm));
  if (beatsSec.length < 2) return fallback;
  let i = binarySearch(beatsSec, t);
  if (i < 0) i = ~i;
  i = Math.min(beatsSec.length - 1, Math.max(1, i));
  const len = beatsSec[i] - beatsSec[i - 1];
  return len > 0.2 && len < 1.5 ? len : fallback;
}

/** List<double>.BinarySearch: the index of an equal element, or the bitwise complement of the insertion point. */
function binarySearch(a: number[], v: number) {
  let lo = 0;
  let hi = a.length - 1;
  while (lo <= hi) {
    const mid = lo + ((hi - lo) >> 1);
    if (a[mid] === v) return mid;
    if (a[mid] < v) lo = mid + 1;
    else hi = mid - 1;
  }
  return ~lo;
}
