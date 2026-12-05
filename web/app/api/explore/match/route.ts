import { absolutize, parseMatchQuery, withRating } from "@/lib/discover/protocol";
import { ratingsOrEmpty } from "@/lib/server/ratings";
import { CACHE, invalid, readOnly, sourceRoute } from "@/lib/server/discover-api";
import { matchSongs } from "@/lib/server/discover-search";

/** GET api.riffover.com/explore/match: charts for the recording that's playing (artist, title, duration_sec, album). */
export const GET = sourceRoute(CACHE.listings, async ({ params, site }) => {
  const parsed = parseMatchQuery(params);
  if (!parsed.ok) return invalid(parsed.errors);
  const hits = await matchSongs(parsed.value);
  const ratings = await ratingsOrEmpty(hits.map((h) => h.key));
  return { items: hits.map((h) => withRating(absolutize(h.song, site), ratings.get(h.key))), next: null };
});

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
