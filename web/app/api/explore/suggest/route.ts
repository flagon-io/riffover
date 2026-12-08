import { suggestAnswer } from "@riffover/source/endpoints";
import { answered, CACHE, readOnly, sourceRoute } from "@/lib/server/explore-api";
import { exploreIndex } from "@/lib/server/explore-search";

/** GET api.riffover.com/explore/suggest?q=: up to ten "Artist — Title" completions, from two letters on. */
export const GET = sourceRoute(CACHE.suggest, async ({ params }) => answered(suggestAnswer(params, await exploreIndex())));

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
