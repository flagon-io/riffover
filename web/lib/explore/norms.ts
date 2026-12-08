import { DIFFICULTIES, type Difficulty, difficultyLabel, INSTRUMENTS } from "@riffover/source/chart-stats";
import { formatLabel, formatShort, type ExploreItem } from "./listings";

/**
 * What almost every listing in view has in common: its kind, format, parts, difficulties and chart origin.
 * Explore states these once above the results, and a card only mentions where it differs, so 67
 * cards don't all repeat "GUITAR · DRUMS" and the same four difficulty bars.
 */
export type Norms = {
  kind: ExploreItem["kind"] | null;
  /** How it's delivered (a notes.mid song folder, a notes.chart, a .sng, a zip): the protocol's file formats. */
  format: ExploreItem["format"];
  instruments: string | null;
  difficulties: string | null;
  origin: ExploreItem["chartOrigin"];
};

/** A value counts as the norm when at least this share of the listings have it. */
const NORM_SHARE = 0.6;

const setKey = (values: readonly string[]) => [...values].sort().join(",");

function mode<T>(values: T[]): T | null {
  if (values.length < 2) return null;
  const counts = new Map<T, number>();
  for (const v of values) counts.set(v, (counts.get(v) ?? 0) + 1);
  let best: T | null = null;
  let n = 0;
  for (const [v, c] of counts) if (c > n) [best, n] = [v, c];
  return n / values.length >= NORM_SHARE ? best : null;
}

export function listingNorms(items: ExploreItem[]): Norms {
  return {
    kind: mode(items.map((i) => i.kind)),
    format: mode(items.map((i) => i.format ?? null)),
    instruments: mode(items.map((i) => setKey(i.instruments))),
    difficulties: mode(items.map((i) => setKey(i.difficulties))),
    origin: mode(items.map((i) => i.chartOrigin)),
  };
}

const cap = (s: string) => s[0].toUpperCase() + s.slice(1);

/** "Easy–Expert", "Expert only", "Medium, Expert". */
export function difficultyRange(ds: readonly Difficulty[]) {
  const idx = DIFFICULTIES.map((d, n) => (ds.includes(d) ? n : -1)).filter((n) => n >= 0);
  if (!idx.length) return "";
  const first = idx[0];
  const last = idx[idx.length - 1];
  const label = (n: number) => difficultyLabel(DIFFICULTIES[n]);
  if (first === last) return `${label(first)} only`;
  if (last - first + 1 === idx.length) return `${label(first)}–${label(last)}`;
  return idx.map(label).join(", ");
}

const instrumentsLine = (list: readonly string[]) => INSTRUMENTS.filter((i) => list.includes(i)).map(cap).join(" · ");

/** The shared facts, for the line above the results: ["Guitar · Drums", "Easy–Expert"]. */
export function normLine(norms: Norms): string[] {
  const out: string[] = [];
  if (norms.instruments) out.push(instrumentsLine(norms.instruments.split(",")));
  if (norms.difficulties) out.push(difficultyRange(norms.difficulties.split(",") as Difficulty[]));
  if (norms.format) out.push(formatLabel[norms.format]);
  return out.filter(Boolean);
}

/** What a card says because it differs from the norm, e.g. ["Guitar", "Expert only", "Hand-made chart"]. */
export function differences(item: ExploreItem, norms: Norms, originLabel: (i: ExploreItem) => string): string[] {
  const out: string[] = [];
  if (setKey(item.instruments) !== norms.instruments && item.instruments.length) out.push(instrumentsLine(item.instruments));
  if (setKey(item.difficulties) !== norms.difficulties && item.difficulties.length) out.push(difficultyRange(item.difficulties));
  if (item.chartOrigin !== norms.origin && item.chartOrigin) out.push(originLabel(item));
  if (item.format && item.format !== norms.format) out.push(formatShort[item.format]);
  return out;
}
