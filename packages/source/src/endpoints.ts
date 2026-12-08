import { absolutize, encodeCursor, parseMatchQuery, parseSongsQuery, PROTOCOL, type ProtocolSong } from "./protocol";
import type { Hit, RatingsLookup, SongIndex } from "./song-index";

/**
 * The source protocol's endpoints (docs/search-protocol.md), answered from a SongIndex. Riffover's
 * official source (web/app/api/explore/*) calls these from its routes, which add its rate limit and cache
 * headers; the song server players run (src/server.ts) serves them through `sourceHandler` below.
 */

export type Manifest = {
  protocol: typeof PROTOCOL;
  name: string;
  description: string;
  homepage?: string;
  contact?: string;
  policies?: { terms?: string; content?: string };
  capabilities: string[];
  delivers: ("chart" | "package")[];
};

export const CAPABILITIES = ["search", "match", "suggest", "browse"];

/** A 200 with a body, or a 422 with field errors (the API's one error shape). */
export type Answer = { status: 200; body: Record<string, unknown> } | { status: 422; errors: Record<string, string[]> };

/** Turns index hits into the Songs a response carries: links made absolute, ratings added. */
export type Present = (hits: Hit[]) => Promise<ProtocolSong[]> | ProtocolSong[];

export type EndpointOptions = { present?: Present; ratings?: RatingsLookup };

const plain: Present = (hits) => hits.map((h) => h.song);

export async function songsAnswer(params: URLSearchParams, index: SongIndex, opts: EndpointOptions = {}): Promise<Answer> {
  const parsed = parseSongsQuery(params);
  if (!parsed.ok) return { status: 422, errors: parsed.errors };
  const q = parsed.value;
  const { hits, more } = await index.search(q, opts.ratings);
  return { status: 200, body: { items: await (opts.present ?? plain)(hits), next: more ? encodeCursor(q.offset + q.limit) : null } };
}

export async function matchAnswer(params: URLSearchParams, index: SongIndex, opts: EndpointOptions = {}): Promise<Answer> {
  const parsed = parseMatchQuery(params);
  if (!parsed.ok) return { status: 422, errors: parsed.errors };
  return { status: 200, body: { items: await (opts.present ?? plain)(index.match(parsed.value)), next: null } };
}

export function suggestAnswer(params: URLSearchParams, index: SongIndex): Answer {
  return { status: 200, body: { suggestions: index.suggest((params.get("q") ?? "").slice(0, 100)) } };
}

export async function browseAnswer(index: SongIndex, opts: EndpointOptions = {}): Promise<Answer> {
  const present = opts.present ?? plain;
  const rows = index.browse();
  const songs = await present(rows.flatMap((r) => r.items));
  let i = 0;
  return { status: 200, body: { rows: rows.map((r) => ({ id: r.id, title: r.title, items: r.items.map(() => songs[i++]) })) } };
}

/* ---------- Serving a source over HTTP (the song server) ---------- */

export type SourceSite = {
  /** The manifest, given the source's own address (to link pages under it). */
  manifest: (base: string) => Omit<Manifest, "protocol" | "capabilities"> & { capabilities?: string[] };
  index: () => SongIndex | Promise<SongIndex>;
  /** A song's file by the song's id and the file's role, or null when there's no such file. */
  file?: (id: string, role: string, request: Request) => Promise<Response | null> | Response | null;
  ratings?: RatingsLookup;
  /** The address players reach this source at, when a proxy in front changes it (a tunnel, a reverse proxy). */
  publicUrl?: string;
  /** Path the source is served under ("/explore"); default the root. */
  basePath?: string;
};

const CORS = { "access-control-allow-origin": "*", "access-control-expose-headers": "content-length, etag" };
const LISTING_CACHE = "public, max-age=30";

/** JSON the way api.riffover.com answers: pretty-printed, one trailing newline. */
export function jsonResponse(body: unknown, status = 200, headers: Record<string, string> = {}) {
  return new Response(`${JSON.stringify(body, null, 2)}\n`, {
    status,
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store", ...CORS, ...headers },
  });
}

export const errorResponse = (status: number, message: string, extra: { errors?: Record<string, string[]>; headers?: Record<string, string> } = {}) =>
  jsonResponse({ message, ...(extra.errors ? { errors: extra.errors } : {}) }, status, extra.headers);

const answerResponse = (a: Answer, cache: string) =>
  a.status === 200 ? jsonResponse(a.body, 200, { "cache-control": cache }) : errorResponse(422, "The given data was invalid.", { errors: a.errors });

/** The address a request reached this source at: the public URL when one is set, else the request's own (proxy headers honored). */
export function sourceBase(request: Request, site: Pick<SourceSite, "publicUrl" | "basePath">) {
  if (site.publicUrl) return site.publicUrl.replace(/\/+$/, "");
  const url = new URL(request.url);
  const host = request.headers.get("x-forwarded-host") ?? request.headers.get("host") ?? url.host;
  const proto = request.headers.get("x-forwarded-proto") ?? url.protocol.replace(":", "");
  return `${proto}://${host}${site.basePath ?? ""}`;
}

/** A fetch handler serving a source: the manifest at its base, the four endpoints, and its files. */
export function sourceHandler(site: SourceSite) {
  const prefix = (site.basePath ?? "").replace(/\/+$/, "");
  return async (request: Request): Promise<Response> => {
    try {
      const url = new URL(request.url);
      if (!url.pathname.startsWith(prefix)) return errorResponse(404, "Not Found");
      const path = url.pathname.slice(prefix.length).replace(/\/+$/, "") || "/";
      if (request.method === "OPTIONS") {
        return new Response(null, {
          status: 204,
          headers: { ...CORS, allow: "GET, HEAD, OPTIONS", "access-control-allow-methods": "GET, HEAD, OPTIONS", "access-control-allow-headers": "Accept, Range", "access-control-max-age": "86400" },
        });
      }
      if (request.method !== "GET" && request.method !== "HEAD") return errorResponse(405, "Method Not Allowed", { headers: { allow: "GET, HEAD, OPTIONS" } });
      const base = sourceBase(request, site);
      const present: Present = (hits) => hits.map((h) => absolutize(h.song, base));
      const opts = { present, ratings: site.ratings };
      const params = url.searchParams;
      if (path === "/") {
        const m = site.manifest(base);
        return jsonResponse({ protocol: PROTOCOL, capabilities: CAPABILITIES, ...m }, 200, { "cache-control": LISTING_CACHE });
      }
      if (path === "/songs") return answerResponse(await songsAnswer(params, await site.index(), opts), LISTING_CACHE);
      if (path === "/match") return answerResponse(await matchAnswer(params, await site.index(), opts), LISTING_CACHE);
      if (path === "/suggest") return answerResponse(suggestAnswer(params, await site.index()), LISTING_CACHE);
      if (path === "/browse") return answerResponse(await browseAnswer(await site.index(), opts), LISTING_CACHE);
      const file = path.match(/^\/files\/([A-Za-z0-9_-]{1,64})\/([a-z]{1,16})$/);
      if (file && site.file) {
        const res = await site.file(file[1], file[2], request);
        if (res) {
          for (const [k, v] of Object.entries(CORS)) res.headers.set(k, v);
          return res;
        }
      }
      return errorResponse(404, "Not Found");
    } catch (e) {
      console.error("[source]", e);
      return errorResponse(500, "Something went wrong on this source.");
    }
  };
}
