/**
 * The same tests against both hosts, with real WebSocket clients: the Node server, and the Worker with its
 * Durable Objects run locally by wrangler (workerd, no Cloudflare account).
 */
import { afterAll, beforeAll, beforeEach, describe, expect, it } from "vitest";
import { unstable_dev } from "wrangler";
import { JOIN_FAILURES, MAX_PCS, ROOM_OPENS, WIDE_LIMIT_FACTOR, authFromApi } from "../src/core/index.ts";
import { startServer } from "../src/node/server.ts";
import { TestClient, startFakeApi } from "./client.ts";

interface Host {
  url: string;
  /** The header the host takes the client's address from (Fly's proxy, or Cloudflare's edge, sets it in production). */
  ipHeader: string;
  stop(): Promise<void>;
}

const hosts: [string, (api: string) => Promise<Host>][] = [
  [
    "Node",
    async (api) => {
      const server = await startServer({ port: 0, host: "127.0.0.1", trustProxy: true, ...authFromApi(api) });
      return { url: `ws://127.0.0.1:${server.port}/rooms`, ipHeader: "Fly-Client-IP", stop: () => server.close() };
    },
  ],
  [
    "Cloudflare (Worker + Durable Object, local)",
    async (api) => {
      const worker = await unstable_dev("src/worker/index.ts", {
        config: "wrangler.toml",
        ip: "127.0.0.1",
        vars: { RIFFOVER_API: api },
        persist: false,
        logLevel: "none",
        experimental: { disableExperimentalWarning: true, disableDevRegistry: true },
      });
      // Locally, a CF-Connecting-IP the client sends is kept (on Cloudflare, the edge sets it).
      return { url: `ws://127.0.0.1:${worker.port}/rooms`, ipHeader: "CF-Connecting-IP", stop: () => worker.stop() };
    },
  ],
];

for (const [label, start] of hosts) {
  describe(label, () => {
    let api: Awaited<ReturnType<typeof startFakeApi>>;
    let host: Host;
    const clients: TestClient[] = [];

    beforeAll(async () => {
      api = await startFakeApi();
      host = await start(api.url);
    });

    afterAll(async () => {
      for (const c of clients) c.close();
      await host?.stop();
      await api?.close();
    });

    // Each test's PCs come from their own address, so the room-code limits of one test don't reach the next.
    let test = 0;
    beforeEach(() => {
      test++;
    });
    const address = (n = 1) => `10.${test}.0.${n}`;

    const connect = async (from = address()) => {
      const client = await TestClient.connect(host.url, { [host.ipHeader]: from });
      clients.push(client);
      return client;
    };

    /** Opens a room as Chase (signed in). */
    const open = async (from = address()) => {
      const client = await connect(from);
      client.send({ type: "hello", name: "ignored", token: "good", build: "0.9.0", room: null });
      const room = await client.next("room");
      return { client, room, code: room.code as string };
    };

    const join = async (code: string, name = "Guest", token: string | null = null, from = address()) => {
      const client = await connect(from);
      client.send({ type: "hello", name, token, build: "0.9.0", room: code });
      return client;
    };

    /** The error a join gets, once its socket has closed. */
    const joinError = async (code: string, from: string, rejoin?: string) => {
      const client = await connect(from);
      client.send({ type: "hello", name: "G", token: null, build: "0.9.0", room: code, rejoin });
      const error = await client.next("error");
      await client.closed;
      return error;
    };

    it("creates a room: the signed-in opener is PC 1 and hosts", async () => {
      const { room, code } = await open();
      expect(code).toMatch(/^[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{6}$/);
      expect(room).toEqual({
        type: "room",
        code,
        you: 1,
        host: 1,
        pcs: [{ id: 1, name: "Chase Account", signedIn: true }],
        rejoin: expect.stringMatching(/^[0-9a-f]{32}$/),
      });
    });

    it("won't let a guest open a room (sign-in)", async () => {
      const guest = await connect();
      guest.send({ type: "hello", name: "G", token: null, build: "0.9.0", room: null });
      expect(await guest.next("error")).toMatchObject({ code: "sign-in" });
      await guest.closed;
      const refused = await connect();
      refused.send({ type: "hello", name: "G", token: "nope", build: "0.9.0", room: null });
      expect(await refused.next("error")).toMatchObject({ code: "sign-in" });
    });

    it("joins: guests and signed-in PCs, everyone gets the room", async () => {
      const a = await open();
      const b = await join(a.code, "  Bea  ");
      const pcs2 = [
        { id: 1, name: "Chase Account", signedIn: true },
        { id: 2, name: "Bea", signedIn: false },
      ];
      expect(await b.next("room")).toEqual({ type: "room", code: a.code, you: 2, host: 1, pcs: pcs2, rejoin: expect.any(String) });
      expect(await a.client.next("room")).toEqual({ type: "room", code: a.code, you: 1, host: 1, pcs: pcs2, rejoin: a.room.rejoin });
      const c = await join(a.code.toLowerCase().replace(/^(...)/, "$1-"), "typed", "nameless");
      expect(await c.next("room")).toMatchObject({ you: 3, pcs: [{}, {}, { id: 3, name: "nameless", signedIn: true }] });
    });

    it("forwards with from, to everyone else or only to `to`", async () => {
      const a = await open();
      const b = await join(a.code);
      await b.next("room");
      const c = await join(a.code);
      await c.next("room");
      await a.client.drain(100);
      await b.drain(0);

      c.send({ type: "snap", seat: 0, seq: 1, first: 0, marks: "HM.", from: 42 });
      const expected = { type: "snap", seat: 0, seq: 1, first: 0, marks: "HM.", from: 3 };
      expect(await a.client.next("snap")).toEqual(expected);
      expect(await b.next("snap")).toEqual(expected);

      a.client.send({ type: "chart", key: "k", to: 2, part: 1, of: 1, data: "AA==" });
      expect(await b.next("chart")).toEqual({ type: "chart", key: "k", to: 2, part: 1, of: 1, data: "AA==", from: 1 });
      expect(await c.drain()).toEqual([]);
    });

    it("drops host-only messages from anyone but the host", async () => {
      const a = await open();
      const b = await join(a.code);
      await b.next("room");
      await a.client.next("room");
      b.send({ type: "start", key: "k", at: 1 });
      b.send({ type: "song", key: "k" });
      b.send({ type: "remove", pc: 1 });
      b.send({ type: "pause", at: 3 });
      expect(await a.client.next()).toEqual({ type: "pause", at: 3, from: 2 }); // only the pause got through
      a.client.send({ type: "start", key: "k", at: 5 });
      expect(await b.next()).toEqual({ type: "start", key: "k", at: 5, from: 1 });
    });

    it("remove: the target gets removed and is closed", async () => {
      const a = await open();
      const b = await join(a.code);
      await b.next("room");
      await a.client.next("room");
      a.client.send({ type: "remove", pc: 2 });
      expect(await b.next("error")).toMatchObject({ code: "removed" });
      await b.closed;
      expect(await a.client.next("room")).toMatchObject({ pcs: [{ id: 1 }] });
    });

    it("host-left: when the host leaves with bye, everyone gets host-left and the room is gone", async () => {
      const a = await open();
      const b = await join(a.code);
      await b.next("room");
      a.client.send({ type: "bye" });
      expect(await b.next("error")).toMatchObject({ code: "host-left" });
      await b.closed;
      const late = await join(a.code);
      expect(await late.next("error")).toMatchObject({ code: "not-found" });
    });

    it("passing on: the host leaving gives the room to a signed-in PC, over a guest", async () => {
      const a = await open();
      const b = await join(a.code);
      await b.next("room");
      const c = await join(a.code, "ignored", "good");
      await c.next("room");
      await b.next("room"); // C joined
      a.client.send({ type: "bye" });
      expect(await b.next("room")).toMatchObject({ host: 3, pcs: [{ id: 2 }, { id: 3 }] });
      expect(await c.next("room")).toMatchObject({ you: 3, host: 3 });
      c.send({ type: "host", pc: 2 }); // a guest can't host here
      c.send({ type: "start", key: "k", at: 5 });
      expect(await b.next("start")).toEqual({ type: "start", key: "k", at: 5, from: 3 });
    });

    it("away and rejoin: a dropped socket leaves the PC away, and its secret brings it back as the same PC", async () => {
      const a = await open();
      const b = await join(a.code, "Bea");
      const token = (await b.next("room")).rejoin as string;
      await a.client.next("room");
      b.close();
      expect(await a.client.next("room")).toMatchObject({ pcs: [{ id: 1 }, { id: 2, name: "Bea", away: true }] });
      const again = await connect();
      again.send({ type: "hello", name: "Bea", token: null, build: "0.9.0", room: a.code, rejoin: token });
      expect(await again.next("room")).toMatchObject({ you: 2, host: 1, rejoin: token, pcs: [{ id: 1 }, { id: 2, name: "Bea", signedIn: false }] });
      const seen = await a.client.next("room");
      expect((seen.pcs as object[])[1]).toEqual({ id: 2, name: "Bea", signedIn: false });
    });

    it("a rejoin takes over a PC whose old socket is still open; the old one closes with replaced", async () => {
      const a = await open();
      const b = await join(a.code, "Bea");
      const token = (await b.next("room")).rejoin as string;
      const again = await connect();
      again.send({ type: "hello", name: "Bea", token: null, build: "0.9.0", room: a.code, rejoin: token });
      expect(await again.next("room")).toMatchObject({ you: 2, pcs: [{ id: 1 }, { id: 2 }] });
      expect(await b.closed).toMatchObject({ reason: "replaced" });
      expect(await b.drain(0)).toEqual([]);
      a.client.send({ type: "pause", at: 2 });
      expect(await again.next("pause")).toEqual({ type: "pause", at: 2, from: 1 });
    });

    it("the host's socket dropping keeps the room; the host rejoins and still hosts", async () => {
      const a = await open();
      const b = await join(a.code);
      await b.next("room");
      a.client.close();
      expect(await b.next("room")).toMatchObject({ host: 1, pcs: [{ id: 1, away: true }, { id: 2 }] });
      const host = await connect();
      host.send({ type: "hello", name: "x", token: "good", build: "0.9.0", room: a.code, rejoin: a.room.rejoin });
      expect(await host.next("room")).toMatchObject({ you: 1, host: 1, pcs: [{ id: 1, name: "Chase Account" }, { id: 2 }] });
      await b.next("room");
      host.send({ type: "start", key: "k", at: 5 });
      expect(await b.next("start")).toEqual({ type: "start", key: "k", at: 5, from: 1 });
    });

    it("full: a PC past the room's eight is turned away", async () => {
      const a = await open();
      for (let i = 1; i < MAX_PCS; i++) await (await join(a.code)).next("room");
      const extra = await join(a.code);
      expect(await extra.next("error")).toMatchObject({ code: "full" });
      await extra.closed;
    });

    it("not-found: no such room, or not a code at all", async () => {
      for (const code of ["222222", "K7Q2M0"]) {
        const c = await join(code);
        expect(await c.next("error")).toMatchObject({ code: "not-found" });
        await c.closed;
      }
    });

    it("bad-message: a first message that isn't hello, or junk", async () => {
      const c = await connect();
      c.send({ type: "ping", t: 1 });
      expect(await c.next("error")).toMatchObject({ code: "bad-message" });
      const d = await connect();
      d.send("not json");
      expect(await d.next("error")).toMatchObject({ code: "bad-message" });
      const e = await open();
      e.client.send({ type: "seat", pad: "x".repeat(70 * 1024) });
      expect(await e.client.next("error")).toMatchObject({ code: "bad-message" });
    });

    it("rate: too many messages too fast", async () => {
      const a = await open();
      for (let i = 0; i < 600; i++) a.client.send({ type: "seat", seats: [] });
      expect(await a.client.next("error")).toMatchObject({ code: "rate" });
      await a.client.closed;
    });

    it("slow-down: after 10 failed joins (full or not-found) an address is refused, whatever code it tries", async () => {
      const a = await open(address(1));
      for (let i = 1; i < MAX_PCS; i++) await (await join(a.code, "Friend", null, address(2))).next("room");
      const attacker = address(3);
      for (let i = 0; i < 4; i++) expect(await joinError(a.code, attacker)).toMatchObject({ code: "full" });
      for (let i = 0; i < JOIN_FAILURES - 4; i++) expect(await joinError("222222", attacker)).toMatchObject({ code: "not-found" });
      // The same shape as every other error.
      expect(await joinError(a.code, attacker)).toEqual({ type: "error", code: "slow-down", message: "Too many room codes tried. Wait a few minutes." });
      expect(await joinError("K7Q2M0", attacker)).toMatchObject({ code: "slow-down" });
      // Someone else is unaffected.
      expect(await joinError("222222", address(4))).toMatchObject({ code: "not-found" });
    });

    it("joins that get in and rejoins don't count", async () => {
      const a = await open(address(1));
      const guest = address(2);
      const b = await join(a.code, "Bea", null, guest);
      const rejoin = (await b.next("room")).rejoin as string;
      for (let i = 0; i < JOIN_FAILURES + 2; i++) {
        const again = await connect(guest);
        again.send({ type: "hello", name: "Bea", token: null, build: "0.9.0", room: a.code, rejoin });
        expect(await again.next("room")).toMatchObject({ you: 2 });
      }
      expect(await joinError("222222", guest)).toMatchObject({ code: "not-found" });
    });

    it("slow-down doesn't keep a PC out of its own room: over the limit, a rejoin with its secret still gets in", async () => {
      const a = await open(address(1));
      const shared = address(2); // a guest and someone mistyping codes behind the same address
      const b = await join(a.code, "Bea", null, shared);
      const rejoin = (await b.next("room")).rejoin as string;
      for (let i = 0; i < JOIN_FAILURES; i++) expect(await joinError("222222", shared)).toMatchObject({ code: "not-found" });
      expect(await joinError(a.code, shared)).toMatchObject({ code: "slow-down" });

      const back = await connect(shared);
      back.send({ type: "hello", name: "Bea", token: null, build: "0.9.0", room: a.code, rejoin });
      expect(await back.next("room")).toMatchObject({ you: 2 });

      // A wrong secret, or a room that isn't there, gets the same slow-down: trying tells nothing.
      for (const room of [a.code, "222222"]) {
        const guess = await connect(shared);
        guess.send({ type: "hello", name: "x", token: null, build: "0.9.0", room, rejoin: "0".repeat(32) });
        expect(await guess.next("error")).toMatchObject({ code: "slow-down" });
      }
    });

    it("slow-down: an address opens at most 20 rooms in ten minutes", async () => {
      for (let i = 0; i < ROOM_OPENS; i++) {
        const { client } = await open(address(1));
        client.send({ type: "bye" });
        await client.closed;
      }
      const refused = await connect(address(1));
      refused.send({ type: "hello", name: "x", token: "good", build: "0.9.0", room: null });
      expect(await refused.next("error")).toMatchObject({ code: "slow-down" });
      await open(address(2));
    });

    it("slow-down: an IPv6 address's /64s share their /48's budget", async () => {
      const v6 = (net: number, sub: number) => `2001:db8:${(0x100 * net + test).toString(16)}:${sub.toString(16)}::1`;
      for (let sub = 1; sub <= WIDE_LIMIT_FACTOR; sub++) {
        for (let i = 0; i < JOIN_FAILURES; i++) expect(await joinError("222222", v6(1, sub))).toMatchObject({ code: "not-found" });
      }
      // A fresh /64 in that /48 is refused; another /48 isn't.
      expect(await joinError("222222", v6(1, 0xffff))).toMatchObject({ code: "slow-down" });
      expect(await joinError("222222", v6(2, 1))).toMatchObject({ code: "not-found" });
    });

    it("ping/pong: echoes t with the relay's clock", async () => {
      const a = await open();
      const before = Date.now();
      a.client.send({ type: "ping", t: 123.25 });
      const pong = await a.client.next("pong");
      expect(pong.t).toBe(123.25);
      expect(pong.relay).toBeGreaterThanOrEqual(before - 1000);
      expect(pong.relay).toBeLessThanOrEqual(Date.now() + 1000);
    });
  });
}

describe("Node, not behind a trusted proxy", () => {
  it("ignores Fly-Client-IP and X-Forwarded-For: the socket's address is what's limited", async () => {
    const server = await startServer({ port: 0, host: "127.0.0.1", ...authFromApi(undefined) });
    try {
      for (let i = 0; i <= JOIN_FAILURES; i++) {
        const headers = { "Fly-Client-IP": `10.9.9.${i}`, "X-Forwarded-For": `10.8.8.${i}` };
        const c = await TestClient.connect(`ws://127.0.0.1:${server.port}/rooms`, headers);
        c.send({ type: "hello", name: "", token: null, build: "0.9.0", room: "222222" });
        expect(await c.next("error")).toMatchObject({ code: i < JOIN_FAILURES ? "not-found" : "slow-down" });
        await c.closed;
      }
    } finally {
      await server.close();
    }
  });
});

describe("Node, no RIFFOVER_API (local development)", () => {
  it("lets a guest open a room", async () => {
    const server = await startServer({ port: 0, host: "127.0.0.1", ...authFromApi(undefined) });
    try {
      const c = await TestClient.connect(`ws://127.0.0.1:${server.port}/rooms`);
      c.send({ type: "hello", name: "", token: "anything", build: "0.9.0", room: null });
      expect(await c.next("room")).toMatchObject({ you: 1, pcs: [{ id: 1, name: "Player 1", signedIn: false }] });
      c.close();
    } finally {
      await server.close();
    }
  });
});
