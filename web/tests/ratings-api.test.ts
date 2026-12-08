import { randomUUID } from "node:crypto";
import { eq } from "drizzle-orm";
import { beforeAll, describe, expect, it, vi } from "vitest";
import type { ProtocolSong } from "@/lib/explore/protocol";
import { signUp } from "./helpers";

/*
 * Chart ratings through the API, against PGlite: PUT/DELETE/GET api.riffover.com/explore/{id}/rating, the
 * finished-run rule, and the counts on the source's listings. The catalog isn't fetched: it's the songs
 * listed below, stubbed.
 */

const listed = vi.hoisted(() => ({ songs: [] as Record<string, unknown>[] }));
vi.mock("@/lib/server/catalog", async () => {
  const { parseCatalog } = await import("@/lib/explore/catalog");
  return { getCatalog: async () => parseCatalog({ version: 1, base: "https://cdn.example/", updated: "2026-11-01T00:00:00Z", songs: listed.songs }) };
});
vi.mock("@/lib/server/chart-stats", () => ({
  catalogChartParts: async () => ({ parts: { guitar: { expert: 400 } }, bpm: 120 }),
  communityChartParts: async () => null,
}));

const { POST: startAuth } = await import("@/app/api/devices/authorizations/route");
const { POST: tokenRoute } = await import("@/app/api/devices/tokens/route");
const ratingRoute = await import("@/app/api/explore/[id]/rating/route");
const { GET: songsRoute } = await import("@/app/api/explore/songs/route");
const { GET: browseRoute } = await import("@/app/api/explore/browse/route");
const { decide } = await import("@/lib/server/devices");
const { ensureIndex } = await import("@/lib/server/explore-search");
const { getDb } = await import("@/lib/server/db");
const { chart, chartVote, play, user } = await import("@/lib/server/db/schema");

const API = "http://localhost:3100/api";
type Handler = (r: Request) => Promise<Response>;
function call(handler: Handler, method: string, p: string, opts: { body?: unknown; token?: string; raw?: string } = {}) {
  const headers: Record<string, string> = {};
  if (opts.body !== undefined || opts.raw !== undefined) headers["content-type"] = "application/json";
  if (opts.token) headers.authorization = `Bearer ${opts.token}`;
  return handler(new Request(`${API}${p}`, { method, headers, body: opts.raw ?? (opts.body === undefined ? undefined : JSON.stringify(opts.body)) }));
}
const ratingPath = (id: string) => `/explore/${encodeURIComponent(id)}/rating`;
type RatingBody = { id: string; up: number; down: number; vote: "up" | "down" | null };
type ErrorBody = { message: string; code?: string; errors?: Record<string, string[]> };

async function token(username: string) {
  await signUp(username);
  const start = await call(startAuth, "POST", "/devices/authorizations", { body: { device_name: "Riffover on TEST-PC", platform: "windows" } });
  const s = (await start.json()) as { device_code: string; user_code: string };
  const db = await getDb();
  const [u] = await db.select({ id: user.id }).from(user).where(eq(user.username, username));
  expect(await decide(u.id, s.user_code, true)).toBe(true);
  const done = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "urn:ietf:params:oauth:grant-type:device_code", device_code: s.device_code } });
  return { token: ((await done.json()) as { access_token: string }).access_token, userId: u.id };
}

const file = (path: string) => ({ path, size: 100, sha256: "0".repeat(64) });

async function list(id: string, title: string) {
  listed.songs.push({
    id,
    title,
    artist: "Fixtures",
    durationSec: 200,
    license: { id: "cc-by-4.0", name: "CC BY 4.0", url: "https://creativecommons.org/licenses/by/4.0/" },
    credit: `"${title}" by Fixtures. CC BY 4.0.`,
    files: { song: file(`${id}/song.ogg`), chart: file(`${id}/notes.mid`) },
  });
  await ensureIndex(true);
}

const FP_OLD = "a".repeat(64);
const FP_NEW = "b".repeat(64);

async function played(userId: string, songSource: string, o: { completed: boolean; fingerprint?: string; status?: "ok" | "removed"; playedAt?: string }) {
  const db = await getDb();
  await db.insert(play).values({
    id: randomUUID(),
    userId,
    replayId: randomUUID(),
    fingerprint: o.fingerprint ?? FP_OLD,
    instrument: "guitar",
    difficulty: "expert",
    songTitle: "Song",
    songArtist: "Fixtures",
    songSource,
    score: 1000,
    accuracy: 0.9,
    hits: 90,
    misses: 10,
    perfects: 50,
    overstrums: 0,
    maxStreak: 40,
    playable: 100,
    notes: 100,
    fullCombo: false,
    surgeActivations: 0,
    completed: o.completed,
    durationMs: 200_000,
    leniency: "standard",
    device: "guitar",
    tapMode: false,
    noFail: false,
    game: "test",
    ranked: false,
    status: o.status ?? "ok",
    flags: [],
    stats: {},
    playedAt: new Date(o.playedAt ?? "2026-12-01T00:00:00Z"),
  });
}

const A = "official:fixture-a";
const B = "official:fixture-b";
let alice: { token: string; userId: string };
let bob: { token: string; userId: string };
let carol: { token: string; userId: string };

beforeAll(async () => {
  const db = await getDb();
  for (const fp of [FP_OLD, FP_NEW]) await db.insert(chart).values({ fingerprint: fp, instrument: "guitar", difficulty: "expert", canonical: "x", noteCount: 100 });
  await list("fixture-a", "Alpha");
  await list("fixture-b", "Bravo");
  alice = await token("rater-alice");
  bob = await token("rater-bob");
  carol = await token("rater-carol");
});

describe("rating a chart", () => {
  it("needs a token to vote", async () => {
    expect((await call(ratingRoute.PUT, "PUT", ratingPath(A), { body: { vote: "up" } })).status).toBe(401);
    expect((await call(ratingRoute.PUT, "PUT", ratingPath(A), { body: { vote: "up" }, token: "rva_nope" })).status).toBe(401);
    expect((await call(ratingRoute.DELETE, "DELETE", ratingPath(A))).status).toBe(401);
  });

  it("needs a finished run of the chart", async () => {
    const before = await call(ratingRoute.PUT, "PUT", ratingPath(A), { body: { vote: "up" }, token: alice.token });
    expect(before.status).toBe(403);
    expect((await before.json()) as ErrorBody).toEqual({ message: "Finish a run of this chart to rate it.", code: "finish_a_run" });
    await played(alice.userId, A, { completed: false });
    await played(alice.userId, A, { completed: true, status: "removed" });
    await played(alice.userId, B, { completed: true });
    expect((await call(ratingRoute.PUT, "PUT", ratingPath(A), { body: { vote: "up" }, token: alice.token })).status).toBe(403);
  });

  it("records a vote, replaces it, and clears it", async () => {
    await played(alice.userId, A, { completed: true, fingerprint: FP_OLD, playedAt: "2026-12-01T00:00:00Z" });
    await played(alice.userId, A, { completed: true, fingerprint: FP_NEW, playedAt: "2026-12-02T00:00:00Z" });
    const up = await call(ratingRoute.PUT, "PUT", ratingPath(A), { body: { vote: "up" }, token: alice.token });
    expect(up.status).toBe(200);
    expect(await up.json()).toEqual({ id: A, up: 1, down: 0, vote: "up" });
    const db = await getDb();
    const [row] = await db.select().from(chartVote).where(eq(chartVote.userId, alice.userId));
    expect(row.fingerprint).toBe(FP_NEW);
    expect(row.vote).toBe(1);

    const down = await call(ratingRoute.PUT, "PUT", ratingPath(A), { body: { vote: "down" }, token: alice.token });
    expect(await down.json()).toEqual({ id: A, up: 0, down: 1, vote: "down" });

    await played(bob.userId, A, { completed: true });
    expect(await (await call(ratingRoute.PUT, "PUT", ratingPath(A), { body: { vote: "up" }, token: bob.token })).json()).toEqual({ id: A, up: 1, down: 1, vote: "up" });

    const cleared = await call(ratingRoute.DELETE, "DELETE", ratingPath(A), { token: alice.token });
    expect(cleared.status).toBe(200);
    expect(await cleared.json()).toEqual({ id: A, up: 1, down: 0, vote: null });
    // Clearing again is fine.
    expect(await (await call(ratingRoute.DELETE, "DELETE", ratingPath(A), { token: alice.token })).json()).toEqual({ id: A, up: 1, down: 0, vote: null });
  });

  it("answers the counts, and the caller's own vote with a token", async () => {
    expect(await (await call(ratingRoute.GET, "GET", ratingPath(A))).json()).toEqual({ id: A, up: 1, down: 0, vote: null });
    expect(await (await call(ratingRoute.GET, "GET", ratingPath(A), { token: bob.token })).json()).toEqual({ id: A, up: 1, down: 0, vote: "up" });
    expect(await (await call(ratingRoute.GET, "GET", ratingPath(A), { token: carol.token })).json()).toEqual({ id: A, up: 1, down: 0, vote: null });
    expect((await call(ratingRoute.GET, "GET", ratingPath(A), { token: "rva_nope" })).status).toBe(401);
    // The id works without encoding too.
    expect(((await (await call(ratingRoute.GET, "GET", `/explore/${A}/rating`)).json()) as RatingBody).up).toBe(1);
  });

  it("refuses unknown listings and bad votes", async () => {
    for (const id of ["official:not-listed", "imported", "sectoid-feelings", "community:00000000-0000-0000-0000-000000000000"]) {
      expect((await call(ratingRoute.GET, "GET", ratingPath(id))).status).toBe(404);
      expect((await call(ratingRoute.PUT, "PUT", ratingPath(id), { body: { vote: "up" }, token: alice.token })).status).toBe(404);
      expect((await call(ratingRoute.DELETE, "DELETE", ratingPath(id), { token: alice.token })).status).toBe(404);
    }
    for (const body of [{ vote: "meh" }, { vote: 1 }, {}, ["up"]]) {
      const res = await call(ratingRoute.PUT, "PUT", ratingPath(A), { body, token: alice.token });
      expect(res.status).toBe(422);
      expect(((await res.json()) as ErrorBody).errors?.vote).toBeDefined();
    }
    expect((await call(ratingRoute.PUT, "PUT", ratingPath(A), { raw: "{nope", token: alice.token })).status).toBe(400);
    expect((await call(ratingRoute.POST, "POST", ratingPath(A))).status).toBe(405);
  });
});

describe("ratings on listings", () => {
  it("puts the counts on every listing of the source, and sort=popular ranks by them", async () => {
    // B: two 👍 (alice and carol), so it outranks A's single 👍.
    expect((await call(ratingRoute.PUT, "PUT", ratingPath(B), { body: { vote: "up" }, token: alice.token })).status).toBe(200);
    await played(carol.userId, B, { completed: true });
    expect((await call(ratingRoute.PUT, "PUT", ratingPath(B), { body: { vote: "up" }, token: carol.token })).status).toBe(200);

    const page = (await (await call(songsRoute, "GET", "/explore/songs?sort=new")).json()) as { items: ProtocolSong[] };
    const byId = Object.fromEntries(page.items.map((s) => [s.id, s.rating]));
    expect(byId["fixture-a"]).toEqual({ up: 1, down: 0 });
    expect(byId["fixture-b"]).toEqual({ up: 2, down: 0 });

    const popular = (await (await call(songsRoute, "GET", "/explore/songs?sort=popular")).json()) as { items: ProtocolSong[]; next: string | null };
    expect(popular.items.map((s) => s.id).slice(0, 2)).toEqual(["fixture-b", "fixture-a"]);
    const one = (await (await call(songsRoute, "GET", "/explore/songs?sort=popular&limit=1")).json()) as { items: ProtocolSong[]; next: string | null };
    expect(one.items.map((s) => s.id)).toEqual(["fixture-b"]);
    expect(one.next).not.toBeNull();

    const rows = (await (await call(browseRoute, "GET", "/explore/browse")).json()) as { rows: { items: ProtocolSong[] }[] };
    expect(rows.rows[0].items.find((s) => s.id === "fixture-b")?.rating).toEqual({ up: 2, down: 0 });
  });
});
