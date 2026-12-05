import { absolutize, withRating } from "@/lib/discover/protocol";
import { ratingsOrEmpty } from "@/lib/server/ratings";
import { CACHE, readOnly, sourceRoute } from "@/lib/server/discover-api";
import { browse } from "@/lib/server/discover-search";

/** GET api.riffover.com/explore/browse: rows for the game's Explore front page (New, Free songs, Hand-made, Generated, by instrument). */
export const GET = sourceRoute(CACHE.listings, async ({ site }) => {
  const rows = await browse();
  const ratings = await ratingsOrEmpty(rows.flatMap((r) => r.items.map((h) => h.key)));
  return { rows: rows.map((r) => ({ id: r.id, title: r.title, items: r.items.map((h) => withRating(absolutize(h.song, site), ratings.get(h.key))) })) };
});

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
