import { gameSupportConfig, gameSupportHeaders } from "./game-support";
import { site } from "./site";

/**
 * The REST API's conventions, from the syntaqx.com playbook (API Design Principles, Naming Conventions,
 * JSON Field Conventions, Error Responses, Versioning):
 * - Served at api.riffover.com from this app; next.config.ts rewrites that host to /api. The root lists
 *   API resources only, never the website's pages.
 * - JSON only, on every response, errors and crashes included. Bodies are the resource itself (no
 *   envelope), snake_case, pretty-printed with a trailing newline so curl output reads well.
 * - Errors are { message, code?, errors? }; the status code carries the outcome.
 * - No version in the path: clients pin a dated version with the Api-Version header. No header means the
 *   oldest supported version; an unknown one is a 400 listing the supported versions.
 * - Every response carries a Request-Id (UUID v7).
 * - Paths are plural kebab-case nouns; query parameters are snake_case.
 */
export const docsUrl = `${site.repo}/blob/main/docs/api.md`;

/** Supported Api-Version values, oldest first. A breaking change adds a new date; never edit one in place. */
export const versions = ["2026-12-04"] as const;
export type ApiVersion = (typeof versions)[number];

/**
 * An absolute URL to an API resource, built from the request itself, so links in a response point back
 * where the client is: https://api.riffover.com/charts in production, http://api.localhost:3000/charts
 * or http://localhost:3000/api/charts locally.
 */
export function apiUrl(request: Request, path = "") {
  const url = new URL(request.url);
  const host = request.headers.get("x-forwarded-host") ?? request.headers.get("host") ?? url.host;
  const proto = request.headers.get("x-forwarded-proto") ?? url.protocol.replace(":", "");
  const base = host.startsWith("api.") ? "" : "/api";
  return `${proto}://${host}${base}${path}`;
}

type Body = Record<string, unknown> | unknown[];
type Context = { request: Request; version: ApiVersion; requestId: string; url: (path?: string) => string };
type Handler = (ctx: Context) => Response | Promise<Response>;

/** A JSON response. The wrapper (`route`) adds Request-Id, Api-Version and the shared headers. */
export function json(body: Body, init: { status?: number; headers?: Record<string, string> } = {}) {
  return new Response(`${JSON.stringify(body, null, 2)}\n`, {
    status: init.status ?? 200,
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store", ...init.headers },
  });
}

/**
 * The one error shape: { message } plus field-level `errors` (dot paths → messages) on a 422, and a machine
 * `code` (snake_case) where a client acts on one particular failure (e.g. "finish_a_run").
 */
export function error(status: number, message: string, extra: { code?: string; errors?: Record<string, string[]>; headers?: Record<string, string> } = {}) {
  return json({ message, ...(extra.code ? { code: extra.code } : {}), ...(extra.errors ? { errors: extra.errors } : {}) }, { status, headers: extra.headers });
}

export const notFound = () => error(404, "Not Found");

/**
 * Wraps a handler so every response, including a 400, 406 or a crash, is JSON with the shared headers.
 * Use it for every method a route exports.
 */
export function route(handler: Handler) {
  return async (request: Request): Promise<Response> => {
    const requestId = uuidv7();
    let res: Response;
    let version: ApiVersion = versions[0];
    try {
      const asked = request.headers.get("api-version");
      if (!acceptsJson(request.headers.get("accept"))) {
        res = error(406, "This API only responds with JSON. Send Accept: application/json, or no Accept header.");
      } else if (asked && !versions.includes(asked as ApiVersion)) {
        res = error(400, `Unknown Api-Version "${asked}". Supported versions: ${versions.join(", ")}.`);
      } else {
        version = (asked as ApiVersion | null) ?? versions[0];
        res = await handler({ request, version, requestId, url: (path) => apiUrl(request, path) });
      }
    } catch (e) {
      console.error(`[api] ${requestId}`, e);
      res = error(500, "Something went wrong on our end. Include the Request-Id if you report it.");
    }

    const headers = new Headers(res.headers);
    headers.set("request-id", requestId);
    headers.set("api-version", version);
    headers.set("vary", "Accept, Api-Version");
    headers.set("x-content-type-options", "nosniff");
    // Any origin may call it: authenticated endpoints take a bearer token (the game's), never cookies.
    headers.set("access-control-allow-origin", "*");
    headers.set("access-control-expose-headers", "Request-Id, Api-Version, Link, Deprecation, Sunset, Riffover-Minimum-Build");
    // An old game build hears that it should update, and to which build (lib/game-support.ts). Nothing is refused.
    const support = gameSupportHeaders(request.headers.get("user-agent"), gameSupportConfig(process.env, site.url, `${docsUrl}#old-game-builds`));
    for (const [name, value] of Object.entries(support)) {
      if (name === "link" && headers.has("link")) headers.set("link", `${headers.get("link")}, ${value}`);
      else headers.set(name, value);
    }
    return new Response(res.body, { status: res.status, headers });
  };
}

/** 405 for every method a resource doesn't support, with Allow listing the ones it does. */
export function methodNotAllowed(allow: string[]) {
  return route(() => error(405, "Method Not Allowed", { headers: { allow: allow.join(", ") } }));
}

/** A CORS preflight / OPTIONS answer: 204, the allowed methods, and the request headers clients may send. */
export function preflight(allow: string[]) {
  return route(
    () =>
      new Response(null, {
        status: 204,
        headers: {
          allow: allow.join(", "),
          "access-control-allow-methods": allow.join(", "),
          "access-control-allow-headers": "Accept, Api-Version, Authorization, Content-Encoding, Content-Type, Idempotency-Key",
          "access-control-max-age": "86400",
        },
      }),
  );
}

/** True when the Accept header is absent or admits JSON (application/json, application/*, * / *). */
function acceptsJson(accept: string | null) {
  if (!accept) return true;
  return accept.split(",").some((part) => {
    const [type, ...params] = part.trim().toLowerCase().split(";");
    const q = params.map((p) => p.trim()).find((p) => p.startsWith("q="));
    if (q && Number(q.slice(2)) === 0) return false;
    return type === "application/json" || type === "application/*" || type === "*/*";
  });
}

/** UUID v7: 48-bit Unix milliseconds, then random bits, so IDs sort by time (RFC 9562). */
export function uuidv7() {
  const b = crypto.getRandomValues(new Uint8Array(16));
  const ms = Date.now();
  for (let i = 0; i < 6; i++) b[i] = Math.floor(ms / 2 ** (8 * (5 - i))) & 0xff;
  b[6] = (b[6] & 0x0f) | 0x70;
  b[8] = (b[8] & 0x3f) | 0x80;
  const h = [...b].map((x) => x.toString(16).padStart(2, "0")).join("");
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
}
