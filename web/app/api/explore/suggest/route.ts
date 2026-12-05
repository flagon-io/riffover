import { CACHE, readOnly, sourceRoute } from "@/lib/server/explore-api";
import { suggest } from "@/lib/server/explore-search";

/** GET api.riffover.com/explore/suggest?q=: up to ten "Artist — Title" completions, from two letters on. */
export const GET = sourceRoute(CACHE.suggest, async ({ params }) => ({ suggestions: await suggest((params.get("q") ?? "").slice(0, 100)) }));

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
