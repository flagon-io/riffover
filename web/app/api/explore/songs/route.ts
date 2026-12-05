import { absolutize, encodeCursor, parseSongsQuery, withRating } from "@/lib/discover/protocol";
import { ratingsOrEmpty } from "@/lib/server/ratings";
import { CACHE, invalid, readOnly, sourceRoute } from "@/lib/server/discover-api";
import { searchSongs } from "@/lib/server/discover-search";

/** GET api.riffover.com/explore/songs: search (q, artist, title, part, difficulty, min_sec, max_sec, delivers, sort, cursor, limit). */
export const GET = sourceRoute(CACHE.listings, async ({ params, site }) => {
  const parsed = parseSongsQuery(params);
  if (!parsed.ok) return invalid(parsed.errors);
  const q = parsed.value;
  const { hits, more } = await searchSongs(q);
  const ratings = await ratingsOrEmpty(hits.map((h) => h.key));
  return { items: hits.map((h) => withRating(absolutize(h.song, site), ratings.get(h.key))), next: more ? encodeCursor(q.offset + q.limit) : null };
});

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
