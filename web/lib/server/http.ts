import { error, json } from "@/lib/api";
import { env } from "./env";
import { hit } from "./rate-limit";
import { type CurrentUser, getCurrentUser, isActiveAdmin } from "./session";

/*
 * Helpers for the site's own JSON endpoints (uploads, review). These aren't part of the public REST API
 * at api.riffover.com: they're called by this site's pages with the session cookie, so they live on the
 * site's host. They answer in the API's error shape ({ message, errors? }) all the same.
 */

export { error, json };

/** Browsers always send Origin on POST/PUT; one from another site is a cross-site request and is refused. */
export function sameOrigin(request: Request) {
  const origin = request.headers.get("origin");
  if (!origin) return true;
  const allowed = new Set<string>(env.trustedOrigins());
  const configured = env.authUrl();
  if (configured) allowed.add(new URL(configured).origin);
  const host = request.headers.get("x-forwarded-host") ?? request.headers.get("host");
  if (host) {
    const proto = request.headers.get("x-forwarded-proto") ?? new URL(request.url).protocol.replace(":", "");
    allowed.add(`${proto}://${host}`);
  }
  allowed.add(new URL(request.url).origin);
  return allowed.has(origin);
}

type Guarded = { ok: true; user: CurrentUser } | { ok: false; response: Response };

/** Signed in, and the request comes from this site. */
export async function requireUser(request: Request): Promise<Guarded> {
  if (!sameOrigin(request)) return { ok: false, response: error(403, "Cross-site requests aren't allowed.") };
  const user = await getCurrentUser(request.headers);
  if (!user) return { ok: false, response: error(401, "Sign in first.") };
  return { ok: true, user };
}

/** An admin with two-factor auth turned on. */
export async function requireAdmin(request: Request): Promise<Guarded> {
  const g = await requireUser(request);
  if (!g.ok) return g;
  if (g.user.role !== "admin") return { ok: false, response: error(403, "Only admins can do that.") };
  if (!isActiveAdmin(g.user)) return { ok: false, response: error(403, "Turn on two-factor authentication in your account settings to use admin tools.") };
  return g;
}

export async function limit(key: string, max: number, windowSec: number): Promise<Response | null> {
  const r = await hit(key, max, windowSec);
  if (r.ok) return null;
  return error(429, `Too many requests. Try again in ${r.retryAfterSec} seconds.`, { headers: { "retry-after": String(r.retryAfterSec) } });
}

/** The body as JSON: 415 unless it says it's JSON, 413 over `maxBytes` (64 KB unless given), 400 if it doesn't parse. */
export async function readJson(request: Request, maxBytes = 64 * 1024): Promise<{ ok: true; body: unknown } | { ok: false; response: Response }> {
  const type = request.headers.get("content-type") ?? "";
  if (!type.toLowerCase().startsWith("application/json")) return { ok: false, response: error(415, "Send JSON (Content-Type: application/json).") };
  const text = await request.text();
  if (text.length > maxBytes) return { ok: false, response: error(413, "The request is too large.") };
  try {
    return { ok: true, body: JSON.parse(text) };
  } catch {
    return { ok: false, response: error(400, "The request body isn't valid JSON.") };
  }
}
