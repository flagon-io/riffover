import { absolutize } from "@/lib/discover/protocol";
import { CACHE, readOnly, sourceRoute } from "@/lib/server/discover-api";
import { browse } from "@/lib/server/discover-search";

/** GET api.riffover.com/discover/browse: rows for the game's Discover front page (New, Free songs, Hand-made, Generated, by instrument). */
export const GET = sourceRoute(CACHE.listings, async ({ site }) => ({
  rows: (await browse()).map((r) => ({ id: r.id, title: r.title, items: r.items.map((h) => absolutize(h.song, site)) })),
}));

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
