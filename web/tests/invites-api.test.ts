import { eq } from "drizzle-orm";
import { afterEach, describe, expect, it } from "vitest";
import { signUp } from "./helpers";

/*
 * Room invites between friends, through the API, against PGlite: POST/GET api.riffover.com/me/invites and
 * DELETE /me/invites/{id}. Tokens come from the device flow, like the game's.
 */

const { POST: startAuth } = await import("@/app/api/devices/authorizations/route");
const { POST: tokenRoute } = await import("@/app/api/devices/tokens/route");
const invitesRoute = await import("@/app/api/me/invites/route");
const inviteOne = await import("@/app/api/me/invites/[id]/route");
const followOne = await import("@/app/api/me/following/[username]/route");
const root = await import("@/app/api/route");
const { decide } = await import("@/lib/server/devices");
const { getDb } = await import("@/lib/server/db");
const { roomInvite, user } = await import("@/lib/server/db/schema");

const API = "http://localhost:3100/api";
type Handler = (r: Request) => Promise<Response>;
function call(handler: Handler, method: string, p: string, opts: { body?: unknown; token?: string } = {}) {
  const headers: Record<string, string> = {};
  if (opts.body !== undefined) headers["content-type"] = "application/json";
  if (opts.token) headers.authorization = `Bearer ${opts.token}`;
  return handler(new Request(`${API}${p}`, { method, headers, body: opts.body === undefined ? undefined : JSON.stringify(opts.body) }));
}

type InviteBody = {
  id: string;
  from: { username: string; display_name: string; avatar_url: string | null; url: string };
  room_code: string;
  created_at: string;
  expires_at: string;
};

async function token(username: string) {
  await signUp(username);
  const start = await call(startAuth, "POST", "/devices/authorizations", { body: { device_name: "Riffover on TEST-PC", platform: "windows" } });
  const s = (await start.json()) as { device_code: string; user_code: string };
  const db = await getDb();
  const [u] = await db.select({ id: user.id }).from(user).where(eq(user.username, username));
  expect(await decide(u.id, s.user_code, true)).toBe(true);
  const done = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "urn:ietf:params:oauth:grant-type:device_code", device_code: s.device_code } });
  return { token: ((await done.json()) as { access_token: string }).access_token, userId: u.id, username };
}

const follow = (t: string, username: string) => call(followOne.PUT, "PUT", `/me/following/${username}`, { token: t });
const unfollow = (t: string, username: string) => call(followOne.DELETE, "DELETE", `/me/following/${username}`, { token: t });
const invite = (t: string, body: unknown) => call(invitesRoute.POST, "POST", "/me/invites", { token: t, body });
const list = async (t: string) => ((await (await call(invitesRoute.GET, "GET", "/me/invites", { token: t })).json()) as { items: InviteBody[] }).items;
const remove = (t: string, id: string) => call(inviteOne.DELETE, "DELETE", `/me/invites/${id}`, { token: t });

async function friends(prefix: string) {
  const a = await token(`${prefix}-a`);
  const b = await token(`${prefix}-b`);
  expect((await follow(a.token, b.username)).status).toBe(204);
  expect((await follow(b.token, a.username)).status).toBe(204);
  return { a, b };
}

describe("POST /me/invites", () => {
  it("needs a token", async () => {
    expect((await call(invitesRoute.POST, "POST", "/me/invites", { body: { to: "x", room: "K7Q2MX" } })).status).toBe(401);
  });

  it("invites a friend into a room, and they see it", async () => {
    const { a, b } = await friends("inv-ok");
    const res = await invite(a.token, { to: "INV-OK-B", room: "k7q-2mx" });
    expect(res.status).toBe(201);
    const body = (await res.json()) as InviteBody;
    expect(body).toMatchObject({ room_code: "K7Q2MX", from: { username: "inv-ok-a", display_name: "inv-ok-a", avatar_url: null, url: `${API}/players/inv-ok-a` } });
    expect(Date.parse(body.expires_at) - Date.parse(body.created_at)).toBe(10 * 60_000);
    expect(await list(b.token)).toEqual([body]);
    // Invites go one way: the sender has none.
    expect(await list(a.token)).toEqual([]);
  });

  it("only to a friend: someone you follow one way, or nobody, is 404", async () => {
    const a = await token("inv-one-a");
    const b = await token("inv-one-b");
    await follow(a.token, b.username);
    let res = await invite(a.token, { to: b.username, room: "K7Q2MX" });
    expect(res.status).toBe(404);
    expect(((await res.json()) as { message: string }).message).toBe("No friend by that name.");
    res = await invite(a.token, { to: "inv-nobody", room: "K7Q2MX" });
    expect(res.status).toBe(404);
    expect(((await res.json()) as { message: string }).message).toBe("No friend by that name.");
    expect(await list(b.token)).toEqual([]);
  });

  it("refuses inviting yourself, and what isn't a room code", async () => {
    const a = await token("inv-self");
    const res = await invite(a.token, { to: "inv-self", room: "K7Q2MX" });
    expect(res.status).toBe(422);
    expect(((await res.json()) as { message: string }).message).toBe("You can't invite yourself.");
    const { a: c } = await friends("inv-bad");
    const bad = await invite(c.token, { to: "inv-bad-b", room: "NOPE" });
    expect(bad.status).toBe(422);
    expect(((await bad.json()) as { errors: Record<string, string[]> }).errors.room).toBeDefined();
    expect((await invite(c.token, { to: "inv-bad-b", room: "K7Q2M0" })).status).toBe(422);
    expect((await invite(c.token, { to: "inv-bad-b" })).status).toBe(422);
  });

  it("inviting again replaces the old invite, even a dismissed one", async () => {
    const { a, b } = await friends("inv-again");
    const first = (await (await invite(a.token, { to: b.username, room: "ABC234" })).json()) as InviteBody;
    expect((await remove(b.token, first.id)).status).toBe(204);
    expect(await list(b.token)).toEqual([]);
    const second = (await (await invite(a.token, { to: b.username, room: "XYZ789" })).json()) as InviteBody;
    expect(second.id).not.toBe(first.id);
    const items = await list(b.token);
    expect(items).toHaveLength(1);
    expect(items[0]).toMatchObject({ id: second.id, room_code: "XYZ789" });
  });

  it("has a rate limit", async () => {
    const { a, b } = await friends("inv-limit");
    process.env.RIFFOVER_DISABLE_RATE_LIMIT = "0";
    for (let i = 0; i < 20; i++) expect((await invite(a.token, { to: b.username, room: "ABC234" })).status).toBe(201);
    const res = await invite(a.token, { to: b.username, room: "ABC234" });
    expect(res.status).toBe(429);
    expect(Number(res.headers.get("retry-after"))).toBeGreaterThan(0);
  });

  afterEach(() => {
    process.env.RIFFOVER_DISABLE_RATE_LIMIT = "1";
  });
});

describe("GET /me/invites", () => {
  it("lists live invites from friends, newest first, and hides expired, dismissed and unfriended ones", async () => {
    const me = await token("inv-list-me");
    const others = [];
    for (const n of ["one", "two", "three", "four"]) {
      const o = await token(`inv-list-${n}`);
      await follow(o.token, me.username);
      await follow(me.token, o.username);
      others.push(o);
    }
    const sent: InviteBody[] = [];
    for (const o of others) sent.push((await (await invite(o.token, { to: me.username, room: "ABC234" })).json()) as InviteBody);
    const db = await getDb();
    // Newest first, whatever order they were made in.
    for (let i = 0; i < sent.length; i++) await db.update(roomInvite).set({ createdAt: new Date(Date.now() - (sent.length - i) * 1000) }).where(eq(roomInvite.id, sent[i].id));
    expect((await list(me.token)).map((i) => i.id)).toEqual([...sent].reverse().map((i) => i.id));

    // one: expired. two: dismissed. three: no longer a friend (they unfollowed). four stays.
    await db.update(roomInvite).set({ expiresAt: new Date(Date.now() - 1000) }).where(eq(roomInvite.id, sent[0].id));
    expect((await remove(me.token, sent[1].id)).status).toBe(204);
    expect((await unfollow(others[2].token, me.username)).status).toBe(204);
    expect((await list(me.token)).map((i) => i.id)).toEqual([sent[3].id]);
  });
});

describe("DELETE /me/invites/{id}", () => {
  it("the recipient dismisses it; the sender takes it back; anyone else gets 404", async () => {
    const { a, b } = await friends("inv-del");
    const stranger = await token("inv-del-c");
    const sent = (await (await invite(a.token, { to: b.username, room: "ABC234" })).json()) as InviteBody;

    expect((await remove(stranger.token, sent.id)).status).toBe(404);
    expect((await remove(stranger.token, "not-a-uuid")).status).toBe(404);
    expect((await remove(b.token, "00000000-0000-4000-8000-000000000000")).status).toBe(404);

    expect((await remove(b.token, sent.id)).status).toBe(204);
    const db = await getDb();
    const [row] = await db.select().from(roomInvite).where(eq(roomInvite.id, sent.id));
    expect(row.dismissedAt).not.toBeNull();

    expect((await remove(a.token, sent.id)).status).toBe(204);
    expect(await db.select().from(roomInvite).where(eq(roomInvite.id, sent.id))).toEqual([]);
    expect((await remove(a.token, sent.id)).status).toBe(404);
  });

  it("other methods are 405, and the root lists invites_url", async () => {
    expect((await call(inviteOne.GET, "GET", "/me/invites/x")).status).toBe(405);
    expect((await call(invitesRoute.PUT, "PUT", "/me/invites")).status).toBe(405);
    const body = (await (await call(root.GET, "GET", "/")).json()) as Record<string, string>;
    expect(body.invites_url).toBe(`${API}/me/invites`);
  });
});
