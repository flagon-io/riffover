import { matchAnswer } from "@riffover/source/endpoints";
import { answered, CACHE, presentFor, readOnly, sourceRoute } from "@/lib/server/explore-api";
import { exploreIndex } from "@/lib/server/explore-search";

/** GET api.riffover.com/explore/match: charts for the recording that's playing (artist, title, duration_sec, album). */
export const GET = sourceRoute(CACHE.listings, async ({ params, site }) => answered(await matchAnswer(params, await exploreIndex(), { present: presentFor(site) })));

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
