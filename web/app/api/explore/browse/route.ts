import { browseAnswer } from "@riffover/source/endpoints";
import { answered, CACHE, presentFor, readOnly, sourceRoute } from "@/lib/server/explore-api";
import { exploreIndex } from "@/lib/server/explore-search";

/** GET api.riffover.com/explore/browse: rows for the game's Explore front page (New, Free songs, Hand-made, Generated, by instrument). */
export const GET = sourceRoute(CACHE.listings, async ({ site }) => answered(await browseAnswer(await exploreIndex(), { present: presentFor(site) })));

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
