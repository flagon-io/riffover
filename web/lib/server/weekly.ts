import { weekEnd, weeklySong, weekStart } from "@/lib/weekly";
import { getCatalog } from "./catalog";
import { type BoardEntry, songWeek } from "./scores";

export type WeeklyBoard = { song: { id: string; title: string; artist: string }; start: Date; end: Date; entries: BoardEntry[] };

/** This week's song and its board. Null when the catalog can't be read. */
export async function weeklyBoard(limit = 5, now = new Date()): Promise<WeeklyBoard | null> {
  const catalog = await getCatalog();
  const id = catalog && weeklySong(now, catalog.songs.map((s) => s.id));
  const song = id ? catalog.songs.find((s) => s.id === id) : null;
  if (!song) return null;
  const start = weekStart(now);
  return { song: { id: song.id, title: song.title, artist: song.artist }, start, end: weekEnd(now), entries: await songWeek(`official:${song.id}`, start, limit) };
}
