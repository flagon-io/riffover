import { error, json, methodNotAllowed, preflight, route } from "@/lib/api";
import { authenticate, type DeviceCaller } from "./devices";
import { hit } from "./rate-limit";
import type { BoardEntry, PlayView, ProfileStats } from "./scores";
import type { Invite } from "./invites";
import { presenceJson } from "./presence";
import type { Person, Profile } from "./profiles";

/*
 * Shared pieces of the accounts and scores endpoints at api.riffover.com (docs/api.md): bearer-token auth for
 * the game's device sessions, rate limits, and the JSON shapes (snake_case, absolute *_url links).
 */

export type Ctx = Parameters<Parameters<typeof route>[0]>[0];

/** The path segment after `after` (e.g. the username in /players/<username>/plays), decoded. */
export function segment(request: Request, after: string) {
  const parts = new URL(request.url).pathname.split("/").filter(Boolean);
  const i = parts.indexOf(after);
  return i >= 0 && i + 1 < parts.length ? decodeURIComponent(parts[i + 1]) : "";
}

export function clientIp(request: Request) {
  return (request.headers.get("x-vercel-forwarded-for") ?? request.headers.get("x-forwarded-for") ?? "unknown").split(",")[0].trim();
}

/** null when allowed, else a 429. */
export async function throttle(key: string, max: number, windowSec: number) {
  const r = await hit(`api:${key}`, max, windowSec);
  return r.ok ? null : error(429, `Too many requests. Try again in ${r.retryAfterSec} seconds.`, { headers: { "retry-after": String(r.retryAfterSec) } });
}

const UNAUTHORIZED = () =>
  error(401, "Sign in from the game first, or the token has expired: refresh it.", { headers: { "www-authenticate": 'Bearer realm="riffover", error="invalid_token"' } });

/** A handler for a device session: 401 without a valid bearer token, 403 without the scope (or any one of several). */
export function withDevice(scope: string | string[], handler: (ctx: Ctx, caller: DeviceCaller) => Response | Promise<Response>) {
  const anyOf = Array.isArray(scope) ? scope : [scope];
  return route(async (ctx) => {
    const caller = await authenticate(ctx.request);
    if (!caller) return UNAUTHORIZED();
    if (!anyOf.some((s) => caller.scope.includes(s))) return error(403, `This token can't do that (it needs ${anyOf.join(" or ")}).`);
    return handler(ctx, caller);
  });
}

export function allowOnly(methods: string[]) {
  const all = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE"];
  const notAllowed = methodNotAllowed([...methods, "OPTIONS"]);
  const out: Record<string, ReturnType<typeof route>> = { OPTIONS: preflight([...methods, "OPTIONS"]) };
  for (const m of all) if (!methods.includes(m)) out[m] = notAllowed;
  return out;
}

export const iso = (d: Date | null) => (d ? d.toISOString() : null);

/**
 * A player's avatar as an absolute URL (512 px), or null. Avatars are website files (/avatars/<id>/<size>), not
 * API resources: the API's own origin is api.riffover.com (or …/api locally), so the website's is derived from it.
 */
export function avatarJson(path: string | null, url: (path?: string) => string) {
  if (!path || !/^\/avatars\/[0-9a-f]{32}$/.test(path)) return null;
  const api = new URL(url("/"));
  const site = api.pathname.startsWith("/api") ? api.origin : `${api.protocol}//${api.host.replace(/^api\.localhost/, "localhost").replace(/^api\./, "www.")}`;
  return `${site}${path}/512`;
}

export function playJson(p: PlayView, url: (path?: string) => string) {
  return {
    id: p.id,
    player: { username: p.username, display_name: p.displayName, avatar_url: avatarJson(p.avatarUrl, url), url: url(`/players/${p.username}`) },
    song: { title: p.title, artist: p.artist, ref: p.songRef },
    chart: { fingerprint: p.fingerprint, instrument: p.instrument, difficulty: p.difficulty },
    score: p.score,
    accuracy: p.accuracy,
    max_streak: p.maxStreak,
    full_combo: p.fullCombo,
    notes_hit: p.hits,
    notes: p.notes,
    misses: p.misses,
    overstrums: p.overstrums,
    ghost_inputs: p.ghostInputs,
    surge_activations: p.surgeActivations,
    completed: p.completed,
    ranked: p.ranked,
    status: p.status,
    leniency: p.leniency,
    device: p.device,
    no_fail: p.noFail,
    played_at: iso(p.playedAt),
    leaderboard_url: p.ranked ? url(`/leaderboards/${p.fingerprint}`) : null,
  };
}

export const boardJson = (e: BoardEntry, url: (path?: string) => string) => ({ rank: e.rank, ...playJson(e, url) });

export function profileJson(p: Profile, stats: ProfileStats | null, url: (path?: string) => string, site: string) {
  const base = {
    username: p.username,
    display_name: p.displayName,
    avatar_url: avatarJson(p.avatarUrl, url),
    profile_url: `${site}/u/${p.username}`,
    private: !p.isPublic,
  };
  if (!stats) return base;
  return {
    ...base,
    joined_at: iso(p.joinedAt),
    bio: p.bio,
    main_instrument: p.mainInstrument,
    followers: p.followers,
    following: p.following,
    badges: p.badges.map((b) => ({ id: b.id, name: b.name, description: b.description, awarded_at: iso(b.awardedAt) })),
    lifetime: {
      plays: stats.lifetime.plays,
      songs: stats.lifetime.songs,
      notes_hit: stats.lifetime.notesHit,
      accuracy: stats.lifetime.accuracy,
      full_combos: stats.lifetime.fullCombos,
      surge_activations: stats.lifetime.surgeActivations,
      time_played_sec: Math.round(stats.lifetime.timePlayedMs / 1000),
    },
    parts: stats.parts.map((s) => ({ instrument: s.instrument, difficulty: s.difficulty, plays: s.plays, best_score: s.bestScore, best_accuracy: s.bestAccuracy, full_combos: s.fullCombos })),
    plays_url: url(`/players/${p.username}/plays`),
  };
}

export const personJson = (p: Person, url: (path?: string) => string) => ({
  username: p.username,
  display_name: p.displayName,
  avatar_url: avatarJson(p.avatarUrl, url),
  friend: p.mutual,
  since: iso(p.since),
  url: url(`/players/${p.username}`),
  // Friends only: whether they're online, what they're doing, and a room to join (lib/server/presence.ts).
  ...(p.presence ? { presence: presenceJson(p.presence) } : {}),
});

/** A room invite from a friend (lib/server/invites.ts). */
export const inviteJson = (i: Invite, url: (path?: string) => string) => ({
  id: i.id,
  from: { username: i.from.username, display_name: i.from.displayName, avatar_url: avatarJson(i.from.avatarUrl, url), url: url(`/players/${i.from.username}`) },
  room_code: i.roomCode,
  created_at: i.createdAt.toISOString(),
  expires_at: i.expiresAt.toISOString(),
});

export { error, json };
