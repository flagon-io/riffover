/**
 * This week's song: one free catalog song for everyone, Monday to Monday (UTC). The game works out the same one by itself
 * (game/src/Game/WeeklySong.cs), so it needs no server; tests on both sides hold the same answers.
 */

const DAY = 86_400_000;

/** The Monday, 00:00 UTC, that a moment's week starts on. */
export function weekStart(at: Date): Date {
  const day = Math.floor(at.getTime() / DAY);
  return new Date((day - ((day + 3) % 7)) * DAY); // 1970-01-01 was a Thursday
}

export const weekEnd = (at: Date) => new Date(weekStart(at).getTime() + 7 * DAY);

/** FNV-1a over ASCII, then mixed so nearby texts land far apart. */
function hash(text: string): number {
  let h = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 0x01000193);
  h = Math.imul(h ^ (h >>> 16), 0x85ebca6b);
  h = Math.imul(h ^ (h >>> 13), 0xc2b2ae35);
  return (h ^ (h >>> 16)) >>> 0;
}

/** Ids by how high they score that week: each song's score is its own, so adding one to the catalog rarely changes the pick. */
const ranked = (start: Date, ids: string[]) => {
  const week = start.toISOString().slice(0, 10);
  return ids.map((id) => ({ id, h: hash(`${week}:${id}`) })).sort((a, b) => b.h - a.h || (a.id < b.id ? -1 : 1));
};

/** The week's song, or null with no songs. Never the one the week before would have led with. */
export function weeklySong(at: Date, ids: string[]): string | null {
  const start = weekStart(at);
  const now = ranked(start, ids);
  if (now.length < 2) return now[0]?.id ?? null;
  return now[0].id === ranked(new Date(start.getTime() - 7 * DAY), ids)[0].id ? now[1].id : now[0].id;
}
