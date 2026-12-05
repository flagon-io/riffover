import { absolutize, parseMatchQuery } from "@/lib/discover/protocol";
import { CACHE, invalid, readOnly, sourceRoute } from "@/lib/server/discover-api";
import { matchSongs } from "@/lib/server/discover-search";

/** GET api.riffover.com/discover/match: charts for the recording that's playing (artist, title, duration_sec, album). */
export const GET = sourceRoute(CACHE.listings, async ({ params, site }) => {
  const parsed = parseMatchQuery(params);
  if (!parsed.ok) return invalid(parsed.errors);
  const hits = await matchSongs(parsed.value);
  return { items: hits.map((h) => absolutize(h.song, site)), next: null };
});

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
