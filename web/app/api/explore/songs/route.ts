import { songsAnswer } from "@riffover/source/endpoints";
import { answered, CACHE, presentFor, readOnly, sourceRoute } from "@/lib/server/explore-api";
import { exploreIndex } from "@/lib/server/explore-search";
import { ratingsFor } from "@/lib/server/ratings";

/** GET api.riffover.com/explore/songs: search (q, artist, title, part, difficulty, min_sec, max_sec, delivers, ids, sort, cursor, limit). */
export const GET = sourceRoute(CACHE.listings, async ({ params, site }) => answered(await songsAnswer(params, await exploreIndex(), { present: presentFor(site), ratings: ratingsFor })));

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
