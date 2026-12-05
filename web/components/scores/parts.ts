import { difficultyLabel, instrumentLabel } from "@/lib/scores/labels";

/** What a part filter needs to know about a ranked chart. */
export type BoardPart = { fingerprint: string; instrument: string; difficulty: string; source: string };

export type PartOption = {
  fingerprint: string;
  /** The ?part= value: "guitar.expert", or "guitar.expert.2" for a part's second ranked chart. Never a hash. */
  key: string;
  /** What the filter shows: "Expert", "Guitar Expert", or "Guitar Expert · Chart 2". */
  label: string;
  /** Where the chart came from ("Catalog chart"), for the tooltip; null when the part has one chart. */
  title: string | null;
};

/**
 * The song board's part filter. Parts are in the order given (songBoards: part order, a part's charts oldest
 * first). A part with two ranked charts (a reviewer ranked a regenerated chart beside the catalog's) shows them as
 * Chart 1 and Chart 2, with where each came from in the tooltip: players never see fingerprints.
 */
export function partOptions(boards: BoardPart[]): PartOption[] {
  const total = new Map<string, number>();
  for (const b of boards) total.set(`${b.instrument}.${b.difficulty}`, (total.get(`${b.instrument}.${b.difficulty}`) ?? 0) + 1);
  const seen = new Map<string, number>();
  const instruments = new Set(boards.map((b) => b.instrument));
  return boards.map((b) => {
    const part = `${b.instrument}.${b.difficulty}`;
    const n = (seen.get(part) ?? 0) + 1;
    seen.set(part, n);
    const many = total.get(part)! > 1;
    const name = `${instruments.size > 1 ? `${instrumentLabel(b.instrument)} ` : ""}${difficultyLabel(b.difficulty)}`;
    return { fingerprint: b.fingerprint, key: many && n > 1 ? `${part}.${n}` : part, label: many ? `${name} · Chart ${n}` : name, title: many ? b.source : null };
  });
}
