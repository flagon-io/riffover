import { CACHE, readOnly, sourceRoute } from "@/lib/server/discover-api";
import { suggest } from "@/lib/server/discover-search";

/** GET api.riffover.com/discover/suggest?q=: up to ten "Artist — Title" completions, from two letters on. */
export const GET = sourceRoute(CACHE.suggest, async ({ params }) => ({ suggestions: await suggest((params.get("q") ?? "").slice(0, 100)) }));

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
