import { error, json, methodNotAllowed, preflight, route } from "@/lib/api";
import { site } from "@/lib/site";
import { absolutize, withRating } from "@/lib/explore/protocol";
import type { Answer, Present } from "@riffover/source/endpoints";
import { hit } from "./rate-limit";
import { ratingsOrEmpty } from "./ratings";

/**
 * Shared plumbing for Riffover's official source (app/api/explore/*, the source protocol in
 * docs/search-protocol.md). The endpoints themselves are packages/source's (the same code the song server
 * players run answers with); this adds what's the website's own: open CORS for GET (from route()),
 * Cache-Control, absolute links into the site, players' ratings, and a per-address rate limit
 * in the database-backed limiter the uploads use. The protocol's own conventions win over the REST API's
 * where they differ: camelCase Song fields and { items, next } bodies, because every source answers in
 * that shape (see docs/api.md).
 */

/** Requests per minute from one address. Generous: the game types into /suggest, and the CDN absorbs repeats. */
export const RATE_LIMIT = { max: 300, windowSec: 60 };

export const CACHE = {
  /** Listings change when the catalog or an approval does; a minute in the browser, five at the edge. */
  listings: "public, max-age=60, s-maxage=300, stale-while-revalidate=600",
  suggest: "public, max-age=300, s-maxage=600, stale-while-revalidate=3600",
  manifest: "public, max-age=3600, s-maxage=3600",
};

function clientAddress(request: Request) {
  const fwd = request.headers.get("x-forwarded-for");
  return (fwd?.split(",")[0] ?? request.headers.get("x-real-ip") ?? "unknown").trim().slice(0, 64) || "unknown";
}

/**
 * The website's own origin, for links into it (an upload's files and page). On the API host that's the
 * site's host: https://www.riffover.com in production, the same host without "api." elsewhere.
 */
export function siteOrigin(request: Request) {
  const url = new URL(request.url);
  const host = request.headers.get("x-forwarded-host") ?? request.headers.get("host") ?? url.host;
  const proto = request.headers.get("x-forwarded-proto") ?? url.protocol.replace(":", "");
  if (host === "api.riffover.com") return site.url;
  return `${proto}://${host.startsWith("api.") ? host.slice(4) : host}`;
}

type Ctx = { request: Request; params: URLSearchParams; site: string };

/** A GET handler for a source endpoint: rate-limited, cacheable JSON, CORS from route(). */
export function sourceRoute(cache: string, handler: (ctx: Ctx) => Promise<Response | Record<string, unknown>>) {
  return route(async ({ request }) => {
    const limit = await hit(`explore:${clientAddress(request)}`, RATE_LIMIT.max, RATE_LIMIT.windowSec).catch(() => ({ ok: true as const }));
    if (!limit.ok) {
      return error(429, `Too many requests. Try again in ${limit.retryAfterSec} seconds.`, { headers: { "retry-after": String(limit.retryAfterSec) } });
    }
    const out = await handler({ request, params: new URL(request.url).searchParams, site: siteOrigin(request) });
    return out instanceof Response ? out : json(out, { headers: { "cache-control": cache } });
  });
}

/** OPTIONS and 405s for a read-only source endpoint. */
export function readOnly() {
  const notAllowed = methodNotAllowed(["GET", "HEAD", "OPTIONS"]);
  return { OPTIONS: preflight(["GET", "HEAD", "OPTIONS"]), POST: notAllowed, PUT: notAllowed, PATCH: notAllowed, DELETE: notAllowed };
}

export const invalid = (errors: Record<string, string[]>) => error(422, "The given data was invalid.", { errors });

/** The site's songs as a response carries them: its relative links made absolute, with players' 👍/👎. */
export function presentFor(site: string): Present {
  return async (hits) => {
    const ratings = await ratingsOrEmpty(hits.map((h) => h.key));
    return hits.map((h) => withRating(absolutize(h.song, site), ratings.get(h.key)));
  };
}

/** A shared endpoint's answer as this API answers: the body, or its one 422 shape. */
export const answered = (a: Answer) => (a.status === 200 ? a.body : invalid(a.errors));
