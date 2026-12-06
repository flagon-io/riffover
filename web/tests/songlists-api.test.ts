import { and, eq } from "drizzle-orm";
import { beforeAll, describe, expect, it } from "vitest";
import { signUp } from "./helpers";

/*
 * Favorites and songlists through the API, against PGlite: POST api.riffover.com/me/songlists/sync (last write
 * wins, tombstones, `since`, Favorites, limits, validation), GET /me/songlists, the library:write scope and
 * how a refresh brings an older session's scope up to date, and the website's edits.
 */

const { POST: startAuth } = await import("@/app/api/devices/authorizations/route");
const { POST: tokenRoute } = await import("@/app/api/devices/tokens/route");
const syncRoute = await import("@/app/api/me/songlists/sync/route");
const listRoute = await import("@/app/api/me/songlists/route");
const { decide } = await import("@/lib/server/devices");
const { getDb } = await import("@/lib/server/db");
const { deviceSession, songlist, songlistItem, user } = await import("@/lib/server/db/schema");
const { deleteSonglist, listSonglists, removeSong, renameSonglist, MAX_ITEMS_PER_LIST, MAX_LISTS } = await import("@/lib/server/songlists");

const API = "http://localhost:3100/api";
type Handler = (r: Request) => Promise<Response>;
function call(handler: Handler, method: string, p: string, opts: { body?: unknown; token?: string; raw?: string } = {}) {
  const headers: Record<string, string> = {};
  if (opts.body !== undefined || opts.raw !== undefined) headers["content-type"] = "application/json";
  if (opts.token) headers.authorization = `Bearer ${opts.token}`;
  return handler(new Request(`${API}${p}`, { method, headers, body: opts.raw ?? (opts.body === undefined ? undefined : JSON.stringify(opts.body)) }));
}

type ListOut = { id: string; name: string; updated_at: string; deleted: boolean };
type ItemOut = { list: string; key: string; title: string; artist: string; added_at: string; updated_at: string; deleted: boolean };
type SyncBody = { rev: number; lists: ListOut[]; items: ItemOut[]; skipped: number };
type ErrorBody = { message: string; errors?: Record<string, string[]> };
type Tokens = { access_token: string; refresh_token: string; scope: string };

async function signIn(username: string): Promise<Tokens & { userId: string }> {
  await signUp(username);
  const start = await call(startAuth, "POST", "/devices/authorizations", { body: { device_name: "Riffover on TEST-PC", platform: "windows" } });
  const s = (await start.json()) as { device_code: string; user_code: string };
  const db = await getDb();
  const [u] = await db.select({ id: user.id }).from(user).where(eq(user.username, username));
  expect(await decide(u.id, s.user_code, true)).toBe(true);
  const done = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "urn:ietf:params:oauth:grant-type:device_code", device_code: s.device_code } });
  return { ...((await done.json()) as Tokens), userId: u.id };
}

async function sync(token: string, body: unknown) {
  const res = await call(syncRoute.POST, "POST", "/me/songlists/sync", { body, token });
  expect(res.status).toBe(200);
  return (await res.json()) as SyncBody;
}

const T = (min: number) => new Date(Date.UTC(2026, 11, 1, 12, min)).toISOString();
const item = (list: string, key: string, min: number, extra: Partial<ItemOut> = {}) => ({ list, key, title: `Title ${key}`, artist: "Artist", added_at: T(0), updated_at: T(min), deleted: false, ...extra });

let alice: Tokens & { userId: string };
let bob: Tokens & { userId: string };

beforeAll(async () => {
  alice = await signIn("lists-alice");
  bob = await signIn("lists-bob");
});

describe("songlist sync", () => {
  it("starts empty and answers since when there's nothing", async () => {
    expect(await sync(alice.access_token, { since: 0 })).toEqual({ rev: 0, lists: [], items: [], skipped: 0 });
    expect(await sync(alice.access_token, {})).toEqual({ rev: 0, lists: [], items: [], skipped: 0 });
  });

  it("creates lists and songs, and answers them with the same field names", async () => {
    const r = await sync(alice.access_token, {
      since: 0,
      lists: [{ id: "road-trip", name: "  Road trip  ", updated_at: T(1), deleted: false }],
      items: [item("road-trip", "muldjord|armygeddon|198", 1), item("favorites", "a|b|100", 1)],
    });
    expect(r.skipped).toBe(0);
    expect(r.rev).toBeGreaterThan(0);
    expect(r.lists.map((l) => l.id).sort()).toEqual(["favorites", "road-trip"]);
    expect(r.lists.find((l) => l.id === "road-trip")).toEqual({ id: "road-trip", name: "Road trip", updated_at: "2026-12-01T12:01:00.000Z", deleted: false });
    // Favorites was made on demand, named Favorites.
    expect(r.lists.find((l) => l.id === "favorites")?.name).toBe("Favorites");
    expect(r.items.find((i) => i.key === "muldjord|armygeddon|198")).toEqual({
      list: "road-trip",
      key: "muldjord|armygeddon|198",
      title: "Title muldjord|armygeddon|198",
      artist: "Artist",
      added_at: "2026-12-01T12:00:00.000Z",
      updated_at: "2026-12-01T12:01:00.000Z",
      deleted: false,
    });
    // Another player's lists are their own.
    expect((await sync(bob.access_token, { since: 0 })).lists).toEqual([]);
  });

  it("keeps the newest write: an older update is ignored, a newer one wins", async () => {
    const before = await sync(alice.access_token, { since: 0 });
    const older = await sync(alice.access_token, { since: before.rev, lists: [{ id: "road-trip", name: "Old name", updated_at: T(0) }] });
    expect(older.lists).toEqual([]);
    expect(older.rev).toBe(before.rev);
    const same = await sync(alice.access_token, { since: before.rev, lists: [{ id: "road-trip", name: "Same time", updated_at: T(1) }] });
    expect(same.lists).toEqual([]);
    const newer = await sync(alice.access_token, { since: before.rev, lists: [{ id: "road-trip", name: "Road trip 2", updated_at: T(2) }], items: [item("road-trip", "muldjord|armygeddon|198", 0, { title: "Stale" })] });
    expect(newer.lists).toEqual([{ id: "road-trip", name: "Road trip 2", updated_at: T(2), deleted: false }]);
    expect(newer.items).toEqual([]);
    expect(newer.rev).toBeGreaterThan(before.rev);
  });

  it("pulls only rows written after since, lists and songs together", async () => {
    const base = (await sync(alice.access_token, { since: 0 })).rev;
    const r = await sync(alice.access_token, { since: base, items: [item("road-trip", "new|song|1", 3)] });
    expect(r.lists).toEqual([]);
    expect(r.items.map((i) => i.key)).toEqual(["new|song|1"]);
    expect((await sync(alice.access_token, { since: r.rev })).items).toEqual([]);
    // A since ahead of anything the server has answers everything.
    const ahead = await sync(alice.access_token, { since: r.rev + 1000 });
    expect(ahead.lists.length).toBe(2);
    expect(ahead.rev).toBe(r.rev);
  });

  it("round-trips tombstones, and a newer write undeletes", async () => {
    const base = (await sync(alice.access_token, { since: 0 })).rev;
    const gone = await sync(alice.access_token, { since: base, lists: [{ id: "road-trip", name: "Road trip 2", updated_at: T(4), deleted: true }], items: [item("road-trip", "new|song|1", 4, { deleted: true })] });
    expect(gone.lists).toEqual([{ id: "road-trip", name: "Road trip 2", updated_at: T(4), deleted: true }]);
    expect(gone.items).toEqual([expect.objectContaining({ key: "new|song|1", deleted: true })]);
    // A full pull still has the tombstones.
    const all = await sync(alice.access_token, { since: 0 });
    expect(all.lists.find((l) => l.id === "road-trip")?.deleted).toBe(true);
    expect(all.items.find((i) => i.key === "new|song|1")?.deleted).toBe(true);
    // Undelete by a newer write.
    const back = await sync(alice.access_token, { since: gone.rev, lists: [{ id: "road-trip", name: "Back again", updated_at: T(5), deleted: false }], items: [item("road-trip", "new|song|1", 5)] });
    expect(back.lists).toEqual([{ id: "road-trip", name: "Back again", updated_at: T(5), deleted: false }]);
    expect(back.items).toEqual([expect.objectContaining({ key: "new|song|1", deleted: false })]);
  });

  it("never deletes or renames Favorites", async () => {
    const r = await sync(alice.access_token, { since: 0, lists: [{ id: "favorites", name: "Mine", updated_at: T(30), deleted: true }] });
    expect(r.lists.find((l) => l.id === "favorites")).toEqual(expect.objectContaining({ name: "Favorites", deleted: false }));
  });

  it("skips songs on lists that don't exist", async () => {
    const r = await sync(alice.access_token, { since: 0, items: [item("no-such-list", "x|y|1", 1)] });
    expect(r.skipped).toBe(1);
    expect(r.items.some((i) => i.list === "no-such-list")).toBe(false);
  });

  it("pulls back timestamps from the future", async () => {
    const r = await sync(alice.access_token, { since: 0, lists: [{ id: "future", name: "Future", updated_at: "2099-01-01T00:00:00Z" }] });
    const stored = new Date(r.lists.find((l) => l.id === "future")!.updated_at).getTime();
    expect(stored).toBeLessThanOrEqual(Date.now() + 5 * 60 * 1000 + 1000);
    // So a real edit a while later still wins.
    const later = new Date(Date.now() + 10 * 60 * 1000).toISOString();
    const r2 = await sync(alice.access_token, { since: r.rev, lists: [{ id: "future", name: "Fixed", updated_at: later }] });
    expect(r2.lists[0]?.name).toBe("Fixed");
  });

  it("keeps the newest of duplicate rows in one request", async () => {
    const r = await sync(alice.access_token, {
      since: 0,
      lists: [
        { id: "dupes", name: "Second", updated_at: T(2) },
        { id: "dupes", name: "First", updated_at: T(1) },
      ],
      items: [item("dupes", "k|k|1", 2, { title: "Second" }), item("dupes", "k|k|1", 1, { title: "First" })],
    });
    expect(r.lists.find((l) => l.id === "dupes")?.name).toBe("Second");
    expect(r.items.find((i) => i.list === "dupes")?.title).toBe("Second");
  });

  it("limits live lists per player and songs per list", async () => {
    const carol = await signIn("lists-carol");
    const lists = Array.from({ length: MAX_LISTS + 3 }, (_, i) => ({ id: `l-${i}`, name: `List ${i}`, updated_at: T(1) }));
    const r = await sync(carol.access_token, { since: 0, lists: [...lists, { id: "favorites", name: "", updated_at: T(1) }] });
    expect(r.skipped).toBe(3);
    expect(r.lists.filter((l) => !l.deleted && l.id !== "favorites").length).toBe(MAX_LISTS);
    // Deleting one makes room for another in the same request.
    const r2 = await sync(carol.access_token, { since: r.rev, lists: [{ id: "extra", name: "Extra", updated_at: T(2) }, { id: "l-0", name: "List 0", updated_at: T(2), deleted: true }] });
    expect(r2.skipped).toBe(0);
    expect(r2.lists.map((l) => l.id).sort()).toEqual(["extra", "l-0"]);

    const db = await getDb();
    await db.insert(songlistItem).values(
      Array.from({ length: MAX_ITEMS_PER_LIST - 1 }, (_, i) => ({ userId: carol.userId, listId: "favorites", songKey: `s|${i}|1`, title: "t", artist: "a", addedAt: new Date(T(0)), updatedAt: new Date(T(0)) })),
    );
    const filled = (await sync(carol.access_token, { since: 0 })).rev;
    const r3 = await sync(carol.access_token, { since: filled, items: [item("favorites", "one|more|1", 1), item("favorites", "too|many|1", 1), item("favorites", "s|0|1", 5, { title: "updated" })] });
    expect(r3.skipped).toBe(1);
    expect(r3.items.map((i) => i.key).sort()).toEqual(["one|more|1", "s|0|1"]);
  });

  it("refuses invalid data with field errors", async () => {
    const bad = [
      [{ since: -1 }, "since"],
      [{ since: 1.5 }, "since"],
      [{ lists: {} }, "lists"],
      [{ lists: [{ id: "Bad Id", name: "x", updated_at: T(1) }] }, "lists.0.id"],
      [{ lists: [{ id: "ok", name: "   ", updated_at: T(1) }] }, "lists.0.name"],
      [{ lists: [{ id: "ok", name: "x".repeat(61), updated_at: T(1) }] }, "lists.0.name"],
      [{ lists: [{ id: "ok", name: "x", updated_at: "yesterday" }] }, "lists.0.updated_at"],
      [{ lists: [{ id: "ok", name: "x", updated_at: T(1), deleted: "yes" }] }, "lists.0.deleted"],
      [{ items: [item("favorites", "", 1)] }, "items.0.key"],
      [{ items: [item("favorites", "k".repeat(301), 1)] }, "items.0.key"],
      [{ items: [item("favorites", "k", 1, { title: "t".repeat(201) })] }, "items.0.title"],
      [{ items: [item("favorites", "k", 1, { artist: 5 as unknown as string })] }, "items.0.artist"],
      [{ items: [item("favorites", "k", 1, { added_at: "nope" })] }, "items.0.added_at"],
      [{ items: [{ ...item("favorites", "k", 1), list: "../x" }] }, "items.0.list"],
    ] as const;
    for (const [body, field] of bad) {
      const res = await call(syncRoute.POST, "POST", "/me/songlists/sync", { body, token: alice.access_token });
      expect(res.status, field).toBe(422);
      expect(((await res.json()) as ErrorBody).errors?.[field], field).toBeDefined();
    }
    const tooMany = await call(syncRoute.POST, "POST", "/me/songlists/sync", { body: { lists: Array.from({ length: 501 }, (_, i) => ({ id: `x-${i}`, name: "x", updated_at: T(1) })) }, token: alice.access_token });
    expect(tooMany.status).toBe(413);
    expect((await call(syncRoute.POST, "POST", "/me/songlists/sync", { raw: "{nope", token: alice.access_token })).status).toBe(400);
    expect((await call(syncRoute.GET, "GET", "/me/songlists/sync", { token: alice.access_token })).status).toBe(405);
  });
});

describe("songlist access", () => {
  it("needs a token with library:write", async () => {
    expect((await call(syncRoute.POST, "POST", "/me/songlists/sync", { body: {} })).status).toBe(401);
    expect(alice.scope.split(" ")).toContain("library:write");
  });

  it("brings an older session's scope up to date on refresh", async () => {
    const dave = await signIn("lists-dave");
    const db = await getDb();
    await db.update(deviceSession).set({ scope: "scores:write profile:read friends:read" }).where(eq(deviceSession.userId, dave.userId));
    const refused = await call(syncRoute.POST, "POST", "/me/songlists/sync", { body: {}, token: dave.access_token });
    expect(refused.status).toBe(403);
    expect(((await refused.json()) as ErrorBody).message).toContain("library:write");
    // GET /me/songlists also takes profile:read.
    expect((await call(listRoute.GET, "GET", "/me/songlists", { token: dave.access_token })).status).toBe(200);

    const r = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "refresh_token", refresh_token: dave.refresh_token } });
    expect(r.status).toBe(200);
    const next = (await r.json()) as Tokens;
    expect(next.scope.split(" ")).toContain("library:write");
    const [s] = await db.select({ scope: deviceSession.scope }).from(deviceSession).where(eq(deviceSession.userId, dave.userId));
    expect(s.scope.split(" ")).toContain("library:write");
    expect((await call(syncRoute.POST, "POST", "/me/songlists/sync", { body: {}, token: next.access_token })).status).toBe(200);
  });

  it("answers everything at GET /me/songlists", async () => {
    const res = await call(listRoute.GET, "GET", "/me/songlists", { token: alice.access_token });
    expect(res.status).toBe(200);
    expect(await res.json()).toEqual(await sync(alice.access_token, { since: 0 }));
    expect((await call(listRoute.GET, "GET", "/me/songlists")).status).toBe(401);
  });
});

describe("website edits", () => {
  it("lists Favorites first, then by name, without deleted rows", async () => {
    const lists = await listSonglists(alice.userId);
    expect(lists[0].favorites).toBe(true);
    const names = lists.slice(1).map((l) => l.name);
    expect(names).toEqual([...names].sort((a, b) => a.localeCompare(b, "en", { sensitivity: "base" })));
    expect(lists.find((l) => l.id === "road-trip")?.songs.map((s) => s.key).sort()).toEqual(["muldjord|armygeddon|198", "new|song|1"]);
  });

  it("renames, removes songs and deletes lists as new writes the game pulls", async () => {
    const base = (await sync(alice.access_token, { since: 0 })).rev;
    expect(await renameSonglist(alice.userId, "road-trip", "  Renamed  ")).toEqual({ ok: true });
    expect(await removeSong(alice.userId, "road-trip", "new|song|1")).toEqual({ ok: true });
    const pulled = await sync(alice.access_token, { since: base });
    expect(pulled.lists).toEqual([expect.objectContaining({ id: "road-trip", name: "Renamed", deleted: false })]);
    expect(pulled.items).toEqual([expect.objectContaining({ key: "new|song|1", deleted: true })]);
    // The edit's time is later than the client's, so the game's older copy doesn't bring it back.
    const echo = await sync(alice.access_token, { since: pulled.rev, lists: [{ id: "road-trip", name: "Back again", updated_at: T(5) }] });
    expect(echo.lists).toEqual([]);

    expect(await deleteSonglist(alice.userId, "road-trip")).toEqual({ ok: true });
    expect(await deleteSonglist(alice.userId, "road-trip")).toEqual({ ok: false, message: "That list was already deleted." });
    expect((await deleteSonglist(alice.userId, "favorites")).ok).toBe(false);
    expect((await renameSonglist(alice.userId, "favorites", "Mine")).ok).toBe(false);
    expect((await renameSonglist(alice.userId, "dupes", " ")).ok).toBe(false);
    const db = await getDb();
    const [row] = await db.select().from(songlist).where(and(eq(songlist.userId, alice.userId), eq(songlist.id, "road-trip")));
    expect(row.deleted).toBe(true);
    expect((await listSonglists(alice.userId)).some((l) => l.id === "road-trip")).toBe(false);
    // Bob can't touch Alice's lists.
    expect((await renameSonglist(bob.userId, "dupes", "Mine now")).ok).toBe(false);
  });
});
