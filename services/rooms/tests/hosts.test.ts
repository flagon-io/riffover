/**
 * The same tests against both hosts, with real WebSocket clients: the Node server, and the Worker with its
 * Durable Objects run locally by wrangler (workerd, no Cloudflare account).
 */
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { unstable_dev } from "wrangler";
import { authFromApi } from "../src/core/index.ts";
import { startServer } from "../src/node/server.ts";
import { TestClient, startFakeApi } from "./client.ts";

interface Host {
  url: string;
  stop(): Promise<void>;
}

const hosts: [string, (api: string) => Promise<Host>][] = [
  [
    "Node",
    async (api) => {
      const server = await startServer({ port: 0, host: "127.0.0.1", ...authFromApi(api) });
      return { url: `ws://127.0.0.1:${server.port}/rooms`, stop: () => server.close() };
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
      return { url: `ws://127.0.0.1:${worker.port}/rooms`, stop: () => worker.stop() };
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

    const connect = async () => {
      const client = await TestClient.connect(host.url);
      clients.push(client);
      return client;
    };

    /** Opens a room as Chase (signed in). */
    const open = async () => {
      const client = await connect();
      client.send({ type: "hello", name: "ignored", token: "good", build: "0.9.0", room: null });
      const room = await client.next("room");
      return { client, room, code: room.code as string };
    };

    const join = async (code: string, name = "Guest", token: string | null = null) => {
      const client = await connect();
      client.send({ type: "hello", name, token, build: "0.9.0", room: code });
      return client;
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

    it("full: a fifth PC is turned away", async () => {
      const a = await open();
      for (let i = 0; i < 3; i++) await (await join(a.code)).next("room");
      const fifth = await join(a.code);
      expect(await fifth.next("error")).toMatchObject({ code: "full" });
      await fifth.closed;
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
