import file from "../../game/patch_notes.json";
import type { DevBuild } from "@/lib/builds";

/**
 * What changed in each build, newest first: the file the game carries (game/patch_notes.json), so the site, the game
 * and the release say the same. The top entry has no build number while it's being worked on.
 */
export type PatchNote = {
  build?: number;
  /** ISO date, once published. */
  date?: string;
  title: string;
  summary: string;
  groups: { area: string; items: string[] }[];
};

export const patchNotes: PatchNote[] = file;

/**
 * The notes with the top entry's number and date, once the newest build turns out to be the one it describes (its
 * manifest carries the same notes). Until the number is written into the file, the manifest is what knows it.
 */
export function numbered(notes: PatchNote[], latest: Pick<DevBuild, "build" | "date" | "whatsNew"> | null): PatchNote[] {
  const [top, ...rest] = notes;
  if (!top || top.build || !latest) return notes;
  const carried = latest.whatsNew?.[0];
  return carried?.build === latest.build && carried.title === top.title ? [{ ...top, build: latest.build, date: latest.date }, ...rest] : notes;
}
