import { eq } from "drizzle-orm";
import { describe, expect, it } from "vitest";
import { signUp } from "./helpers";

/*
 * Who's online, through the API, against PGlite: PUT/DELETE/GET api.riffover.com/me/presence, and the presence
 * friends (and only friends) see in /me/friends, /me/following and /me/followers. Tokens come from the device
 * flow, like the game's.
 */

const { POST: startAuth } = await import("@/app/api/devices/authorizations/route");
const { POST: tokenRoute } = await import("@/app/api/devices/tokens/route");
const presenceRoute = await import("@/app/api/me/presence/route");
const friendsRoute = await import("@/app/api/me/friends/route");
const followingRoute = await import("@/app/api/me/following/route");
const followersRoute = await import("@/app/api/me/followers/route");
const followOne = await import("@/app/api/me/following/[username]/route");
const { decide } = await import("@/lib/server/devices");
const { getDb } = await import("@/lib/server/db");
const { presence, user } = await import("@/lib/server/db/schema");
const { readPresence, ONLINE_WINDOW_MS } = await import("@/lib/server/presence");

const API = "http://localhost:3100/api";
type Handler = (r: Request) => Promise<Response>;
function call(handler: Handler, method: string, p: string, opts: { body?: unknown; token?: string } = {}) {
  const headers: Record<string, string> = {};
  if (opts.body !== undefined) headers["content-type"] = "application/json";
  if (opts.token) headers.authorization = `Bearer ${opts.token}`;
  return handler(new Request(`${API}${p}`, { method, headers, body: opts.body === undefined ? undefined : JSON.stringify(opts.body) }));
}

type PresenceBody = { online: boolean; activity: string | null; room_code: string | null; last_seen_at: string | null };
type PeopleBody = { items: { username: string; friend: boolean; presence?: PresenceBody }[] };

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

const put = (t: string, body: unknown) => call(presenceRoute.PUT, "PUT", "/me/presence", { token: t, body });
const follow = (t: string, username: string) => call(followOne.PUT, "PUT", `/me/following/${username}`, { token: t });
const unfollow = (t: string, username: string) => call(followOne.DELETE, "DELETE", `/me/following/${username}`, { token: t });
const people = async (h: Handler, path: string, t: string) => ((await (await call(h, "GET", path, { token: t })).json()) as PeopleBody).items;

describe("PUT /me/presence", () => {
  it("needs a token", async () => {
    expect((await call(presenceRoute.PUT, "PUT", "/me/presence", { body: { activity: "menu" } })).status).toBe(401);
  });

  it("says what the player is doing, and a room only while they're in one", async () => {
    const { token: t } = await token("pres-self");
    expect((await put(t, { activity: "room", room: "k7q-2mx" })).status).toBe(204);
    let me = (await (await call(presenceRoute.GET, "GET", "/me/presence", { token: t })).json()) as PresenceBody;
    expect(me).toMatchObject({ online: true, activity: "room", room_code: "K7Q2MX" });
    expect((await put(t, { activity: "playing", room: "K7Q2MX" })).status).toBe(204);
    me = (await (await call(presenceRoute.GET, "GET", "/me/presence", { token: t })).json()) as PresenceBody;
    expect(me).toMatchObject({ online: true, activity: "playing", room_code: null });
  });

  it("refuses what isn't an activity or a room code", async () => {
    const { token: t } = await token("pres-bad");
    expect((await put(t, { activity: "sleeping" })).status).toBe(422);
    expect((await put(t, { activity: "room", room: "NOPE" })).status).toBe(422);
    expect((await put(t, { activity: "menu", extra: 1 })).status).toBe(422);
  });

  it("signs off when the game closes, keeping when they were last on", async () => {
    const { token: t } = await token("pres-off");
    await put(t, { activity: "menu" });
    expect((await call(presenceRoute.DELETE, "DELETE", "/me/presence", { token: t })).status).toBe(204);
    const me = (await (await call(presenceRoute.GET, "GET", "/me/presence", { token: t })).json()) as PresenceBody;
    expect(me.online).toBe(false);
    expect(me.activity).toBeNull();
    expect(Date.now() - Date.parse(me.last_seen_at!)).toBeLessThan(10_000);
  });
});

describe("presence in the friends lists", () => {
  it("only friends see it: following one way shows nothing, following back shows it, unfollowing hides it", async () => {
    const a = await token("pres-amy");
    const b = await token("pres-ben");
    await put(b.token, { activity: "room", room: "ABC234" });

    expect((await follow(a.token, "pres-ben")).status).toBe(204);
    let following = await people(followingRoute.GET, "/me/following", a.token);
    expect(following[0]).toMatchObject({ username: "pres-ben", friend: false });
    expect(following[0].presence).toBeUndefined();
    expect(await people(friendsRoute.GET, "/me/friends", a.token)).toEqual([]);

    // Ben sees Amy as a follower to follow back.
    const followers = await people(followersRoute.GET, "/me/followers", b.token);
    expect(followers[0]).toMatchObject({ username: "pres-amy", friend: false });

    expect((await follow(b.token, "pres-amy")).status).toBe(204);
    const friends = await people(friendsRoute.GET, "/me/friends", a.token);
    expect(friends[0]).toMatchObject({ username: "pres-ben", friend: true, presence: { online: true, activity: "room", room_code: "ABC234" } });
    // Amy has never run the game: Ben sees her as never on.
    expect((await people(friendsRoute.GET, "/me/friends", b.token))[0].presence).toMatchObject({ online: false, last_seen_at: null });

    expect((await unfollow(b.token, "pres-amy")).status).toBe(204);
    following = await people(followingRoute.GET, "/me/following", a.token);
    expect(following[0].friend).toBe(false);
    expect(following[0].presence).toBeUndefined();
    expect(await people(friendsRoute.GET, "/me/friends", a.token)).toEqual([]);
  });

  it("a game that went quiet counts as offline after a few minutes", async () => {
    const { token: t, userId } = await token("pres-quiet");
    await put(t, { activity: "menu" });
    const db = await getDb();
    await db.update(presence).set({ seenAt: new Date(Date.now() - ONLINE_WINDOW_MS - 1000) }).where(eq(presence.userId, userId));
    const me = (await (await call(presenceRoute.GET, "GET", "/me/presence", { token: t })).json()) as PresenceBody;
    expect(me).toMatchObject({ online: false, activity: null, room_code: null });
    expect(me.last_seen_at).not.toBeNull();
  });
});

describe("readPresence", () => {
  it("is offline with no row, and never shows a room when not in one", () => {
    expect(readPresence({ activity: null, roomCode: null, seenAt: null })).toEqual({ online: false, activity: null, roomCode: null, lastSeenAt: null });
    const now = Date.now();
    expect(readPresence({ activity: "menu", roomCode: "ABC234", seenAt: new Date(now - 1000) }, now).roomCode).toBeNull();
  });
});
