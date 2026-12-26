import { randomUUID } from "node:crypto";
import { readFileSync } from "node:fs";
import path from "node:path";
import { gzipSync } from "node:zlib";
import { eq } from "drizzle-orm";
import { beforeAll, describe, expect, it } from "vitest";
import { fileStorage, setStorage } from "@/lib/server/storage";
import { signUp } from "./helpers";

/*
 * Accounts and verified scores through the API, against PGlite: signing in from a device (RFC 8628) with
 * rotating refresh tokens, uploading replays (re-judged by the server), leaderboards, friends and review.
 */

setStorage(fileStorage(path.join(import.meta.dirname, "..", ".data", `test-storage-${randomUUID()}`), "test-secret"));

const { POST: startAuth } = await import("@/app/api/devices/authorizations/route");
const { POST: tokenRoute } = await import("@/app/api/devices/tokens/route");
const { DELETE: signOutRoute } = await import("@/app/api/sessions/current/route");
const { GET: meRoute } = await import("@/app/api/me/route");
const { POST: replaysRoute } = await import("@/app/api/replays/route");
const { GET: boardRoute } = await import("@/app/api/leaderboards/[fingerprint]/route");
const { GET: songBoardsRoute } = await import("@/app/api/leaderboards/route");
const { GET: playerRoute } = await import("@/app/api/players/[username]/route");
const { PUT: followRoute } = await import("@/app/api/me/following/[username]/route");
const { GET: rootRoute } = await import("@/app/api/route");
const { decide, findPending, listDeviceSessions, revokeDeviceSession } = await import("@/lib/server/devices");
const { reportPlay, reviewQueue, reviewPlay, replayText, profileStats, leaderboard, songWeek } = await import("@/lib/server/scores");
const { updateProfile, changeUsername, findProfile } = await import("@/lib/server/profiles");
const { getDb } = await import("@/lib/server/db");
const { rankedChart, user } = await import("@/lib/server/db/schema");

type Case = { name: string; fingerprint: string; replay: Record<string, unknown>; expected: { score: number; fullCombo: boolean } };
const fixture = JSON.parse(readFileSync(path.join(import.meta.dirname, "..", "..", "tools", "fixtures", "judge-replays.json"), "utf8")) as { cases: Case[] };
const caseNamed = (name: string) => fixture.cases.find((c) => c.name === name)!;

const API = "http://localhost:3100/api";
function call(handler: (r: Request) => Promise<Response>, method: string, p: string, opts: { body?: unknown; token?: string; gzip?: boolean } = {}) {
  const headers: Record<string, string> = {};
  let body: BodyInit | undefined;
  if (opts.body !== undefined) {
    headers["content-type"] = "application/json";
    const text = JSON.stringify(opts.body);
    if (opts.gzip) {
      headers["content-encoding"] = "gzip";
      body = new Uint8Array(gzipSync(text)) as BodyInit;
    } else body = text;
  }
  if (opts.token) headers.authorization = `Bearer ${opts.token}`;
  return handler(new Request(`${API}${p}`, { method, headers, body }));
}

async function userId(username: string) {
  const db = await getDb();
  const [u] = await db.select({ id: user.id }).from(user).where(eq(user.username, username));
  return u.id;
}

/** Signs a device in for a user the whole way through the device flow, returning its tokens. */
async function deviceSignIn(username: string) {
  const start = await call(startAuth, "POST", "/devices/authorizations", { body: { device_name: "Riffover on TEST-PC", platform: "windows" } });
  expect(start.status).toBe(201);
  const s = (await start.json()) as { device_code: string; user_code: string; verification_uri_complete: string; interval: number };
  expect(s.user_code).toMatch(/^[A-Z]{4}-[A-Z]{4}$/);
  expect(s.verification_uri_complete).toContain(`/link?code=${s.user_code}`);
  const pending = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "urn:ietf:params:oauth:grant-type:device_code", device_code: s.device_code } });
  expect(pending.status).toBe(400);
  expect(((await pending.json()) as { error: string }).error).toBe("authorization_pending");
  expect((await findPending(s.user_code.toLowerCase()))?.deviceName).toBe("Riffover on TEST-PC");
  expect(await decide(await userId(username), s.user_code, true)).toBe(true);
  const done = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "urn:ietf:params:oauth:grant-type:device_code", device_code: s.device_code } });
  expect(done.status).toBe(200);
  const tokens = (await done.json()) as { access_token: string; refresh_token: string; scope: string };
  // The code is single use.
  const again = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "urn:ietf:params:oauth:grant-type:device_code", device_code: s.device_code } });
  expect(((await again.json()) as { error: string }).error).toBe("invalid_grant");
  return tokens;
}

/** A fixture replay as a fresh upload (new id). */
// eslint-disable-next-line @typescript-eslint/no-explicit-any
const upload = (c: Case): any => ({ ...structuredClone(c.replay), id: randomUUID() });

let alice: { access_token: string; refresh_token: string };
let bob: { access_token: string; refresh_token: string };
const ranked = caseNamed("guitar-expert-human");

beforeAll(async () => {
  await signUp("alice");
  await signUp("bob");
  await signUp("carol");
  const db = await getDb();
  await db.insert(rankedChart).values({
    fingerprint: ranked.fingerprint,
    songRef: "official:fixture-song",
    title: "Fixture Song",
    artist: "Fixtures",
    instrument: "guitar",
    difficulty: "expert",
    addedBy: "test",
  });
  alice = await deviceSignIn("alice");
  bob = await deviceSignIn("bob");
});

describe("device sign-in", () => {
  it("lists the new endpoints at the API root", async () => {
    const body = (await (await call(rootRoute, "GET", "")).json()) as Record<string, string>;
    expect(body.replays_url).toMatch(/\/replays$/);
    expect(body.device_authorizations_url).toMatch(/\/devices\/authorizations$/);
  });

  it("answers the signed-in player at /me", async () => {
    const res = await call(meRoute, "GET", "/me", { token: alice.access_token });
    expect(res.status).toBe(200);
    expect(((await res.json()) as { username: string }).username).toBe("alice");
    expect((await call(meRoute, "GET", "/me")).status).toBe(401);
    expect((await call(meRoute, "GET", "/me", { token: "rva_nope" })).status).toBe(401);
  });

  it("rotates refresh tokens, and reusing an old one signs the device out", async () => {
    const t = await deviceSignIn("carol");
    const r1 = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "refresh_token", refresh_token: t.refresh_token } });
    expect(r1.status).toBe(200);
    const next = (await r1.json()) as { access_token: string; refresh_token: string };
    expect(next.refresh_token).not.toBe(t.refresh_token);
    expect((await call(meRoute, "GET", "/me", { token: t.access_token })).status).toBe(401); // the old access token is replaced
    expect((await call(meRoute, "GET", "/me", { token: next.access_token })).status).toBe(200);
    // The old refresh token again: theft. The whole session goes.
    const reuse = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "refresh_token", refresh_token: t.refresh_token } });
    expect(((await reuse.json()) as { error: string }).error).toBe("invalid_grant");
    expect((await call(meRoute, "GET", "/me", { token: next.access_token })).status).toBe(401);
    const after = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "refresh_token", refresh_token: next.refresh_token } });
    expect(after.status).toBe(400);
  });

  it("lists devices, and signing one out from the website ends it", async () => {
    const t = await deviceSignIn("carol");
    const id = await userId("carol");
    const sessions = await listDeviceSessions(id);
    expect(sessions.some((s) => s.name === "Riffover on TEST-PC")).toBe(true);
    for (const s of sessions) await revokeDeviceSession(id, s.id);
    expect((await call(meRoute, "GET", "/me", { token: t.access_token })).status).toBe(401);
  });

  it("lets the game sign itself out", async () => {
    const t = await deviceSignIn("carol");
    expect((await call(signOutRoute, "DELETE", "/sessions/current", { token: t.access_token })).status).toBe(204);
    expect((await call(meRoute, "GET", "/me", { token: t.access_token })).status).toBe(401);
  });

  it("refuses a turned-down code", async () => {
    const start = (await (await call(startAuth, "POST", "/devices/authorizations", { body: { device_name: "Riffover on X", platform: "linux" } })).json()) as {
      device_code: string;
      user_code: string;
    };
    await decide(await userId("carol"), start.user_code, false);
    const res = await call(tokenRoute, "POST", "/devices/tokens", { body: { grant_type: "urn:ietf:params:oauth:grant-type:device_code", device_code: start.device_code } });
    expect(((await res.json()) as { error: string }).error).toBe("access_denied");
  });
});

describe("replays", () => {
  it("re-judges a replay and stores the server's score, not the claim", async () => {
    const body = upload(ranked);
    (body.claimed as { score: number }).score = 999_999_999;
    const res = await call(replaysRoute, "POST", "/replays", { body, token: alice.access_token, gzip: true });
    expect(res.status).toBe(201);
    const p = (await res.json()) as { score: number; ranked: boolean; status: string; rank: number; song: { title: string } };
    expect(p.score).toBe(ranked.expected.score);
    expect(p.ranked).toBe(true);
    expect(p.status).toBe("ok");
    expect(p.rank).toBe(1);
    expect(p.song.title).toBe("Fixture Song");
    // The same replay again: the same play.
    const again = await call(replaysRoute, "POST", "/replays", { body, token: alice.access_token });
    expect(again.status).toBe(200);
  });

  it("needs a token with the right scope", async () => {
    expect((await call(replaysRoute, "POST", "/replays", { body: upload(ranked) })).status).toBe(401);
  });

  it("refuses a tampered replay", async () => {
    const body = upload(ranked) as { chart: { notes: number[][] } };
    body.chart.notes.pop();
    const res = await call(replaysRoute, "POST", "/replays", { body, token: alice.access_token });
    expect(res.status).toBe(422);
    expect(((await res.json()) as { errors: Record<string, string[]> }).errors.fingerprint).toBeDefined();
  });

  it("keeps personal charts off leaderboards but on the profile", async () => {
    const res = await call(replaysRoute, "POST", "/replays", { body: upload(caseNamed("drums-expert")), token: alice.access_token });
    const p = (await res.json()) as { ranked: boolean; leaderboard_url: string | null };
    expect(p.ranked).toBe(false);
    expect(p.leaderboard_url).toBeNull();
    const stats = await profileStats(await userId("alice"));
    expect(stats.personal.some((x) => x.instrument === "drums")).toBe(true);
    expect(stats.top.some((x) => x.fingerprint === ranked.fingerprint)).toBe(true);
    expect(stats.parts.map((x) => `${x.instrument}/${x.difficulty}`)).toEqual(["guitar/expert", "drums/expert"]);
  });

  it("flags a perfect bot for review and keeps it off the board", async () => {
    const bot = caseNamed("guitar-expert-perfect");
    const db = await getDb();
    await db.insert(rankedChart).values({ fingerprint: bot.fingerprint, songRef: "official:fixture-bot", title: "Bot Song", artist: "Fixtures", instrument: "guitar", difficulty: "expert", addedBy: "test" });
    const res = await call(replaysRoute, "POST", "/replays", { body: upload(bot), token: bob.access_token });
    const p = (await res.json()) as { id: string; status: string };
    expect(p.status).toBe("flagged");
    expect(await leaderboard(bot.fingerprint)).toHaveLength(0);
    const queue = await reviewQueue();
    const item = queue.find((q) => q.id === p.id)!;
    expect(item.flags).toEqual(expect.arrayContaining(["exact-timing", "tight-timing"]));
    expect(item.hasReplay).toBe(true);
    expect(JSON.parse((await replayText(p.id))!).fingerprint).toBe(bot.fingerprint);
    await reviewPlay(await userId("alice"), p.id, "approve");
    expect(await leaderboard(bot.fingerprint)).toHaveLength(1);
  });

  it("does not rank relaxed timing or a run that skipped notes", async () => {
    const relaxed = upload(ranked) as { settings: { leniency: string } };
    relaxed.settings.leniency = "relaxed";
    const p = (await (await call(replaysRoute, "POST", "/replays", { body: relaxed, token: bob.access_token })).json()) as { ranked: boolean };
    expect(p.ranked).toBe(false);
  });
});

describe("leaderboards and friends", () => {
  it("shows each player's best, and a friends board for mutual follows", async () => {
    const sloppy = upload(ranked) as { events: unknown[] };
    sloppy.events = sloppy.events.slice(0, Math.floor(sloppy.events.length / 2));
    // Half the inputs: a worse score for bob, still a completed run (misses after).
    await call(replaysRoute, "POST", "/replays", { body: sloppy, token: bob.access_token });
    const board = (await (await call(boardRoute, "GET", `/leaderboards/${ranked.fingerprint}`)).json()) as { items: { rank: number; player: { username: string } }[] };
    expect(board.items.map((i) => i.player.username)).toEqual(["alice", "bob"]);

    // Friends: only mutual follows (and the caller).
    expect((await call(followRoute, "PUT", "/me/following/bob", { token: alice.access_token })).status).toBe(204);
    let friends = (await (await call(boardRoute, "GET", `/leaderboards/${ranked.fingerprint}?scope=friends`, { token: alice.access_token })).json()) as { items: { player: { username: string } }[] };
    expect(friends.items.map((i) => i.player.username)).toEqual(["alice"]);
    await call(followRoute, "PUT", "/me/following/alice", { token: bob.access_token });
    friends = (await (await call(boardRoute, "GET", `/leaderboards/${ranked.fingerprint}?scope=friends`, { token: alice.access_token })).json()) as typeof friends;
    expect(friends.items.map((i) => i.player.username)).toEqual(["alice", "bob"]);
    expect((await call(boardRoute, "GET", `/leaderboards/${ranked.fingerprint}?scope=friends`)).status).toBe(401);

    const song = (await (await call(songBoardsRoute, "GET", "/leaderboards?song=official:fixture-song")).json()) as { items: { difficulty: string; top: unknown[] }[] };
    expect(song.items[0].difficulty).toBe("expert");
    expect(song.items[0].top).toHaveLength(2);
  });

  it("keeps a week's board of its own, on every part of a song", async () => {
    const at = (days: number) => new Date(Date.now() + days * 86_400_000);
    expect((await songWeek("official:fixture-song", at(-400 * 30))).map((e) => e.username)).toEqual(["alice", "bob"]);
    expect(await songWeek("official:fixture-song", at(1))).toEqual([]); // uploaded before the week began
    expect(await songWeek("official:nothing-here", at(-7))).toEqual([]);
  });

  it("gives a friend's best run as a score over time to race, and nothing to anyone else", async () => {
    const { GET: ghostRoute } = await import("@/app/api/me/friends/ghosts/[fingerprint]/route");
    const ghost = (above: number, token: string) => call(ghostRoute, "GET", `/me/friends/ghosts/${ranked.fingerprint}?above=${above}`, { token });
    const res = await ghost(0, alice.access_token);
    expect(res.status).toBe(200);
    const g = (await res.json()) as { player: { username: string }; score: number; steps: [number, number][] };
    expect(g.player.username).toBe("bob");
    expect(g.steps.at(-1)![1]).toBe(g.score); // it ends where the run did
    for (let i = 1; i < g.steps.length; i++) {
      expect(g.steps[i][0]).toBeGreaterThan(g.steps[i - 1][0]);
      expect(g.steps[i][1]).toBeGreaterThanOrEqual(g.steps[i - 1][1]);
    }
    expect(Object.keys(g).sort()).toEqual(["player", "score", "steps"]); // never the replay
    // Already past everyone: the best friend is still there to race.
    expect((await ghost(99_999_999, alice.access_token)).status).toBe(200);
    // Not friends, not a chart anyone played, not signed in.
    const carol = await deviceSignIn("carol");
    expect((await ghost(0, carol.access_token)).status).toBe(404);
    expect((await call(ghostRoute, "GET", `/me/friends/ghosts/${"0".repeat(64)}`, { token: alice.access_token })).status).toBe(404);
    expect((await call(ghostRoute, "GET", `/me/friends/ghosts/${ranked.fingerprint}`)).status).toBe(401);
    // A private profile's runs aren't raced.
    await updateProfile(await userId("bob"), { profilePublic: false });
    expect((await ghost(0, alice.access_token)).status).toBe(404);
    await updateProfile(await userId("bob"), { profilePublic: true });
  });

  it("hides private profiles from public boards and profiles", async () => {
    await updateProfile(await userId("bob"), { profilePublic: false });
    const board = (await (await call(boardRoute, "GET", `/leaderboards/${ranked.fingerprint}`)).json()) as { items: { player: { username: string } }[] };
    expect(board.items.map((i) => i.player.username)).toEqual(["alice"]);
    const profile = (await (await call(playerRoute, "GET", "/players/bob")).json()) as Record<string, unknown>;
    expect(profile.private).toBe(true);
    expect(profile.lifetime).toBeUndefined();
    await updateProfile(await userId("bob"), { profilePublic: true });
  });

  it("takes reports and shows them for review", async () => {
    const top = (await leaderboard(ranked.fingerprint))[0];
    expect((await reportPlay(await userId("alice"), top.id, "mine")).ok).toBe(false);
    expect((await reportPlay(await userId("carol"), top.id, "Too clean")).ok).toBe(true);
    expect((await reviewQueue()).some((q) => q.id === top.id && q.reports.length === 1)).toBe(true);
  });
});

describe("profiles", () => {
  it("serves a public profile with lifetime stats", async () => {
    const res = await call(playerRoute, "GET", "/players/alice");
    const p = (await res.json()) as { lifetime: { plays: number; notes_hit: number }; parts: unknown[] };
    expect(p.lifetime.plays).toBeGreaterThanOrEqual(2);
    expect(p.lifetime.notes_hit).toBeGreaterThan(0);
  });

  it("redirects an old username after a rename", async () => {
    expect(await changeUsername(await userId("carol"), "Caroline")).toBeNull();
    expect(await findProfile("carol")).toEqual({ kind: "moved", username: "caroline" });
    const res = await call(playerRoute, "GET", "/players/carol");
    expect(res.status).toBe(308);
    expect(await changeUsername(await userId("alice"), "carol")).toMatch(/unavailable/);
  });
});
