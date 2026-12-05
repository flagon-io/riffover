import { readDotChart } from "./formats/dotchart";
import { readMidiChart } from "./formats/midi";

/**
 * Difficulties in order. Expert+ (`expert_plus`) is drums with the 2x kick (note 95 in a notes.mid, `N 32`
 * in a notes.chart); a part lists only the difficulties it has.
 */
export const DIFFICULTIES = ["easy", "medium", "hard", "expert", "expert_plus"] as const;
export type Difficulty = (typeof DIFFICULTIES)[number];

/** The four every chart can have; Expert+ only shows up when a part has it. */
export const STANDARD_DIFFICULTIES = ["easy", "medium", "hard", "expert"] as const satisfies readonly Difficulty[];

/** A difficulty as players see it: "Easy" … "Expert", "Expert+". */
export const difficultyLabel = (d: Difficulty) => (d === "expert_plus" ? "Expert+" : d[0].toUpperCase() + d.slice(1));
/** The parts the game plays (game/src/Charts/MidiChart.cs and DotChart.cs), in the order they're listed. */
export const INSTRUMENTS = ["guitar", "bass", "rhythm", "keys", "drums"] as const;
export type Instrument = (typeof INSTRUMENTS)[number];

/** Note counts per part and difficulty: { guitar: { easy: 212, expert: 701 } }. Only parts and difficulties with notes appear. */
export type ChartParts = Partial<Record<Instrument, Partial<Record<Difficulty, number>>>>;

/** The chart file formats Discover takes. */
export type ChartFormat = "mid" | "chart";

/**
 * What a listing delivers, in the source protocol's terms: a song folder with a notes.mid or notes.chart
 * (files with role `chart`, format `mid` or `chart`), or a package (role `package`, format `sng` or `zip`).
 */
export type SongFormat = ChartFormat | "sng" | "zip";

/** What's in a listing's download: the chart's format, the audio stems (song, guitar, drums…), and the extras. */
export type SongContents = {
  format: SongFormat;
  chart: ChartFormat;
  /** Audio stems by their community names, in the game's order; empty for chart only. */
  stems: string[];
  ini: boolean;
  cover: boolean;
};

export type ChartSummary = {
  parts: ChartParts;
  bpm: number | null;
  /** What the download holds, when the files have been read. */
  contents?: SongContents;
  /** From the song.ini, when there is one. */
  album?: string;
  delayMs?: number;
};

/**
 * Parts, difficulties, note counts and tempo of a notes.mid or notes.chart, read the way the game reads it
 * (game/src/Charts/MidiChart.cs, game/src/Charts/Import/DotChart.cs). Null when the file can't be read or
 * has nothing the game can play.
 */
export function chartSummary(bytes: Uint8Array, kind: ChartFormat): ChartSummary | null {
  try {
    return kind === "chart" ? readDotChart(bytes) : readMidiChart(bytes);
  } catch {
    return null;
  }
}

/** Just the parts (see chartSummary). */
export const chartStats = (bytes: Uint8Array, kind: ChartFormat): ChartParts | null => chartSummary(bytes, kind)?.parts ?? null;

/** The difficulties any part has, in order. */
export function difficultiesOf(parts: ChartParts | null): Difficulty[] {
  if (!parts) return [];
  return DIFFICULTIES.filter((d) => Object.values(parts).some((p) => (p?.[d] ?? 0) > 0));
}

/** The chart format from a file name: notes.mid / .midi → mid, notes.chart → chart. */
export function chartFormatOf(name: string): ChartFormat | null {
  const ext = name.toLowerCase().match(/\.([a-z0-9]+)$/)?.[1];
  return ext === "mid" || ext === "midi" ? "mid" : ext === "chart" ? "chart" : null;
}
