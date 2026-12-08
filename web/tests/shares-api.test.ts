import { eq } from "drizzle-orm";
import { describe, expect, it } from "vitest";
import { signUp } from "./helpers";

/*
 * Shared songs through the API, against PGlite: GET/PATCH api.riffover.com/me/share, POST /me/share/code and
 * GET /me/following/shares. Tokens come from the device flow, like the game's.
 */

const { POST: startAuth } = await import("@/app/api/devices/authorizations/route");
const { POST: tokenRoute } = await import("@/app/api/devices/tokens/route");
const shareRoute = await import("@/app/api/me/share/route");
const codeRoute = await import("@/app/api/me/share/code/route");
const followingSharesRoute = await import("@/app/api/me/following/shares/route");
const { decide } = await import("@/lib/server/devices");
const { followUser } = await import("@/lib/server/profiles");
const { getDb } = await import("@/lib/server/db");
const { follow, user } = await import("@/lib/server/db/schema");

const API = "http://localhost:3100/api";
type Handler = (r: Request) => Promise<Response>;
function call(handler: Handler, method: string, p: string, opts: { body?: unknown; token?: string } = {}) {
  const headers: Record<string, string> = {};
  if (opts.body !== undefined) headers["content-type"] = "application/json";
  if (opts.token) headers.authorization = `Bearer ${opts.token}`;
  return handler(new Request(`${API}${p}`, { method, headers, body: opts.body === undefined ? undefined : JSON.stringify(opts.body) }));
}

type ShareBody = { code: string; display_code: string; url: string; name: string; followers: boolean };
type ErrorBody = { message: string; errors?: Record<string, string[]> };
type SharingBody = { items: { username: string; display_name: string; friend: boolean; url: string; share: { name: string; url: string; code: string; display_code: string } }[] };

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

const getShare = async (t: string) => {
  const res = await call(shareRoute.GET, "GET", "/me/share", { token: t });
  expect(res.status).toBe(200);
  return (await res.json()) as ShareBody;
};
const patchShare = (t: string, body: unknown) => call(shareRoute.PATCH, "PATCH", "/me/share", { token: t, body });

describe("GET /me/share", () => {
  it("needs a token", async () => {
    expect((await call(shareRoute.GET, "GET", "/me/share")).status).toBe(401);
  });

  it("makes the share on the first call, with a code friends can type and the relay's address", async () => {
    const { token: t } = await token("share-first");
    const s = await getShare(t);
    expect(s.code).toMatch(/^[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{8}$/);
    expect(s.display_code).toBe(`${s.code.slice(0, 4)}-${s.code.slice(4)}`);
    expect(s.url).toBe(`https://rooms.riffover.com/shares/${s.code}`);
    expect(s.name).toBe("share-first's songs");
    expect(s.followers).toBe(true);
    expect(Object.keys(s).sort()).toEqual(["code", "display_code", "followers", "name", "url"]);
  });

  it("answers the same share every time", async () => {
    const { token: t } = await token("share-stable");
    const a = await getShare(t);
    const b = await getShare(t);
    expect(b).toEqual(a);
  });

  it("answers 405 for methods it doesn't take", async () => {
    const { token: t } = await token("share-405");
    const res = await call(shareRoute.DELETE as Handler, "DELETE", "/me/share", { token: t });
    expect(res.status).toBe(405);
    expect(res.headers.get("allow")).toContain("PATCH");
  });
});

describe("PATCH /me/share", () => {
  it("renames the share and switches followers, answering the same shape", async () => {
    const { token: t } = await token("share-patch");
    const before = await getShare(t);
    const res = await patchShare(t, { name: "  Late night set  ", followers: false });
    expect(res.status).toBe(200);
    const after = (await res.json()) as ShareBody;
    expect(after).toEqual({ ...before, name: "Late night set", followers: false });
    expect(await getShare(t)).toEqual(after);

    const back = (await (await patchShare(t, { followers: true })).json()) as ShareBody;
    expect(back.followers).toBe(true);
    expect(back.name).toBe("Late night set");
  });

  it("refuses an empty name, a name over 40 characters and a followers that isn't a boolean", async () => {
    const { token: t } = await token("share-invalid");
    for (const name of ["", "   ", "x".repeat(41)]) {
      const res = await patchShare(t, { name });
      expect(res.status).toBe(422);
      const body = (await res.json()) as ErrorBody;
      expect(body.message).toBe("The given data was invalid.");
      expect(body.errors?.name?.length).toBeGreaterThan(0);
    }
    expect((await patchShare(t, { name: "x".repeat(40) })).status).toBe(200);

    const bad = await patchShare(t, { followers: "yes" });
    expect(bad.status).toBe(422);
    expect(((await bad.json()) as ErrorBody).errors?.followers?.length).toBeGreaterThan(0);
    expect((await patchShare(t, { name: 7 })).status).toBe(422);
    expect((await patchShare(t, ["nope"])).status).toBe(422);
  });

  it("needs a token and a JSON body", async () => {
    expect((await call(shareRoute.PATCH, "PATCH", "/me/share", { body: { name: "x" } })).status).toBe(401);
    const { token: t } = await token("share-nojson");
    const res = await shareRoute.PATCH(new Request(`${API}/me/share`, { method: "PATCH", headers: { authorization: `Bearer ${t}` }, body: "name=x" }));
    expect(res.status).toBe(415);
  });
});

describe("POST /me/share/code", () => {
  it("replaces the code and keeps the rest", async () => {
    const { token: t } = await token("share-rotate");
    await patchShare(t, { name: "Rotating", followers: false });
    const before = await getShare(t);
    const res = await call(codeRoute.POST, "POST", "/me/share/code", { token: t });
    expect(res.status).toBe(200);
    const after = (await res.json()) as ShareBody;
    expect(after.code).toMatch(/^[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{8}$/);
    expect(after.code).not.toBe(before.code);
    expect(after.url).toBe(`https://rooms.riffover.com/shares/${after.code}`);
    expect(after).toMatchObject({ name: "Rotating", followers: false });
    expect(await getShare(t)).toEqual(after);
  });

  it("needs a token", async () => {
    expect((await call(codeRoute.POST, "POST", "/me/share/code")).status).toBe(401);
  });
});

describe("GET /me/following/shares", () => {
  it("lists followed players who share with followers, by display name, never the caller", async () => {
    const me = await token("sharer-me");
    const zed = await token("zed-shares");
    const amy = await token("amy-shares");
    const optedOut = await token("quiet-sharer");
    const stranger = await token("stranger-sharer");
    await token("no-share-yet");

    for (const t of [me, zed, amy, optedOut, stranger]) await getShare(t.token);
    await patchShare(amy.token, { name: "Amy's crate" });
    expect((await patchShare(optedOut.token, { followers: false })).status).toBe(200);

    for (const name of ["zed-shares", "amy-shares", "quiet-sharer", "no-share-yet"]) expect((await followUser(me.userId, name)).ok).toBe(true);
    expect((await followUser(amy.userId, "sharer-me")).ok).toBe(true);
    // Not possible through followUser, but the list must never answer the caller.
    const db = await getDb();
    await db.insert(follow).values({ followerId: me.userId, followeeId: me.userId });

    const res = await call(followingSharesRoute.GET, "GET", "/me/following/shares", { token: me.token });
    expect(res.status).toBe(200);
    const body = (await res.json()) as SharingBody;
    expect(body.items.map((p) => p.username)).toEqual(["amy-shares", "zed-shares"]);

    const amyShare = await getShare(amy.token);
    const [a] = body.items;
    expect(a).toMatchObject({
      username: "amy-shares",
      display_name: "amy-shares",
      friend: true,
      share: { name: "Amy's crate", code: amyShare.code, display_code: amyShare.display_code, url: amyShare.url },
    });
    expect(Object.keys(a).sort()).toEqual(["avatar_url", "display_name", "friend", "share", "since", "url", "username"]);
    expect(body.items[1].friend).toBe(false);
  });

  it("needs a token", async () => {
    expect((await call(followingSharesRoute.GET, "GET", "/me/following/shares")).status).toBe(401);
  });
});
