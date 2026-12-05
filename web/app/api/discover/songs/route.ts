import { absolutize, encodeCursor, parseSongsQuery } from "@/lib/discover/protocol";
import { CACHE, invalid, readOnly, sourceRoute } from "@/lib/server/discover-api";
import { searchSongs } from "@/lib/server/discover-search";

/** GET api.riffover.com/discover/songs: search (q, artist, title, part, difficulty, min_sec, max_sec, delivers, sort, cursor, limit). */
export const GET = sourceRoute(CACHE.listings, async ({ params, site }) => {
  const parsed = parseSongsQuery(params);
  if (!parsed.ok) return invalid(parsed.errors);
  const q = parsed.value;
  const { hits, more } = await searchSongs(q);
  return { items: hits.map((h) => absolutize(h.song, site)), next: more ? encodeCursor(q.offset + q.limit) : null };
});

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
