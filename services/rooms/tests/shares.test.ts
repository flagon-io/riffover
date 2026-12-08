/**
 * Shares against both hosts (the Node server, and the Worker with its Durable Objects in local workerd): a
 * sharer connects with a token, and friends' HTTP requests for /shares/<code>/… come back through it.
 */
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { unstable_dev } from "wrangler";
import { apiShareVerify, SHARE_WINDOW } from "../src/core/index.ts";
import { startServer } from "../src/node/server.ts";
import { startFakeApi } from "./client.ts";

interface Host {
  http: string;
  ws: string;
  stop(): Promise<void>;
}

const hosts: [string, (api: string) => Promise<Host>][] = [
  [
    "Node",
    async (api) => {
      const server = await startServer({ port: 0, host: "127.0.0.1", shareVerify: apiShareVerify(api) });
      return { http: `http://127.0.0.1:${server.port}`, ws: `ws://127.0.0.1:${server.port}/shares`, stop: () => server.close() };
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
      return { http: `http://127.0.0.1:${worker.port}`, ws: `ws://127.0.0.1:${worker.port}/shares`, stop: () => worker.stop() };
    },
  ],
];

const BIG = 3 * 1024 * 1024 + 7;
const byteAt = (i: number) => (i * 7 + 3) & 0xff;

/** A minimal song server: answers /songs with JSON and /files/x/song with BIG bytes, in acknowledged chunks. */
async function sharer(url: string, token: string) {
  const ws = new (WebSocket as unknown as new (u: string, i: { headers: Record<string, string> }) => WebSocket)(url, { headers: { Authorization: `Bearer ${token}` } });
  ws.binaryType = "arraybuffer";
  const messages: Record<string, unknown>[] = [];
  const credit = new Map<number, number>();
  const send = (m: unknown) => ws.send(JSON.stringify(m));
  ws.addEventListener("message", async (e) => {
    if (typeof e.data !== "string") return;
    const m = JSON.parse(e.data) as Record<string, unknown>;
    messages.push(m);
    if (m.type === "ack") credit.set(m.id as number, (credit.get(m.id as number) ?? 0) + 1);
    if (m.type !== "request") return;
    const id = m.id as number;
    if (String(m.path).startsWith("/songs")) {
      const body = new TextEncoder().encode(JSON.stringify({ items: [], next: null, path: m.path }));
      send({ type: "response", id, status: 200, headers: { "content-type": "application/json", "content-length": String(body.length), "x-secret": "no" } });
      const frame = new Uint8Array(4 + body.length);
      new DataView(frame.buffer).setUint32(0, id);
      frame.set(body, 4);
      ws.send(frame);
      send({ type: "end", id });
      return;
    }
    send({ type: "response", id, status: 200, headers: { "content-type": "audio/ogg", "content-length": String(BIG) } });
    credit.set(id, SHARE_WINDOW);
    const chunk = 64 * 1024;
    for (let at = 0; at < BIG; at += chunk) {
      while ((credit.get(id) ?? 0) <= 0) await new Promise((r) => setTimeout(r, 2));
      credit.set(id, credit.get(id)! - 1);
      const n = Math.min(chunk, BIG - at);
      const frame = new Uint8Array(4 + n);
      new DataView(frame.buffer).setUint32(0, id);
      for (let i = 0; i < n; i++) frame[4 + i] = byteAt(at + i);
      ws.send(frame);
    }
    send({ type: "end", id });
  });
  const first = async () => {
    for (let i = 0; i < 500 && !messages.length; i++) await new Promise((r) => setTimeout(r, 10));
    return messages[0];
  };
  return { ws, messages, first, closed: new Promise<void>((ok) => ws.addEventListener("close", () => ok())) };
}

for (const [label, start] of hosts) {
  describe(label, () => {
    let api: Awaited<ReturnType<typeof startFakeApi>>;
    let host: Host;

    beforeAll(async () => {
      api = await startFakeApi();
      host = await start(api.url);
    });

    afterAll(async () => {
      await host?.stop();
      await api?.close();
    });

    it("refuses a token the API doesn't know, saying why", async () => {
      const s = await sharer(host.ws, "bad");
      expect(await s.first()).toMatchObject({ type: "error", code: "sign-in" });
    });

    it("an unknown share is offline, never seen; a bad code is not found", async () => {
      const res = await fetch(`${host.http}/shares/ABCDEFGH/songs`);
      expect(res.status).toBe(503);
      expect(await res.json()).toMatchObject({ code: "share_offline", last_seen_at: null });
      expect((await fetch(`${host.http}/shares/nope/songs`)).status).toBe(404);
    });

    it("shares under the code the API gives, and passes requests through with only safe headers", async () => {
      const s = await sharer(host.ws, "good");
      try {
        expect(await s.first()).toMatchObject({ type: "sharing", code: "K7Q2MXW4", name: "Chase's songs" });
        expect(String(s.messages[0].url)).toMatch(/\/shares\/K7Q2MXW4$/);
        const res = await fetch(`${host.http}/shares/k7q2-mxw4/songs?q=feel`);
        expect(res.status).toBe(200);
        expect(res.headers.get("access-control-allow-origin")).toBe("*");
        expect(res.headers.get("x-secret")).toBeNull();
        expect(await res.json()).toMatchObject({ path: "/songs?q=feel" });

        const file = new Uint8Array(await (await fetch(`${host.http}/shares/K7Q2MXW4/files/abc/song`)).arrayBuffer());
        expect(file.length).toBe(BIG);
        let ok = true;
        for (let i = 0; i < BIG; i += 4093) if (file[i] !== byteAt(i)) ok = false;
        expect(ok).toBe(true);

        expect((await fetch(`${host.http}/shares/K7Q2MXW4/admin`)).status).toBe(404);
        expect((await fetch(`${host.http}/shares/K7Q2MXW4/songs`, { method: "POST" })).status).toBe(405);

        s.ws.send(JSON.stringify({ type: "status", songs: 42 }));
        await new Promise((r) => setTimeout(r, 200));
        expect(await (await fetch(`${host.http}/shares/K7Q2MXW4/status`)).json()).toMatchObject({ online: true, songs: 42, name: "Chase's songs" });
      } finally {
        s.ws.close();
        await s.closed;
      }
    });

    it("says when the share went offline and when it was last seen", async () => {
      await new Promise((r) => setTimeout(r, 300));
      const res = await fetch(`${host.http}/shares/K7Q2MXW4/songs`);
      expect(res.status).toBe(503);
      const body = (await res.json()) as { message: string; last_seen_at: string };
      expect(body.message).toBe("Chase's songs are offline right now.");
      expect(Date.now() - Date.parse(body.last_seen_at)).toBeLessThan(30_000);
    });

    it("a second connection for the same account replaces the first", async () => {
      const a = await sharer(host.ws, "good");
      await a.first();
      const b = await sharer(host.ws, "good");
      await b.first();
      await a.closed;
      expect(a.messages.some((m) => m.type === "error" && m.code === "replaced")).toBe(true);
      expect((await fetch(`${host.http}/shares/K7Q2MXW4/songs`)).status).toBe(200);
      b.ws.close();
      await b.closed;
    });
  });
}
