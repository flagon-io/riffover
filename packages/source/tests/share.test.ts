import { createHash } from "node:crypto";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { startServer as startRelay } from "../../../services/rooms/src/node/server.ts";
import type { ProtocolSong } from "../src/protocol";
import type { ShareEvent } from "../src/share-client";
import { startServer } from "../src/server";
import { makeMidi, makeOgg, makeSongIni, songFolder } from "./fixtures";

/*
 * Sharing through the relay, end to end: a song server connects out to the relay (its Node host here) with a
 * token, and a friend reaches it as a plain https-style source at /shares/<code>, files and all.
 */

const CODE = "K7Q2MXW4";
const dir = mkdtempSync(join(tmpdir(), "riffover-share-"));
const songs = join(dir, "Songs");
let relay: Awaited<ReturnType<typeof startRelay>>;
let server: Awaited<ReturnType<typeof startServer>>;
let base = "";
const events: ShareEvent[] = [];

function write(folder: string, files: { name: string; data: Uint8Array }[]) {
  mkdirSync(folder, { recursive: true });
  for (const f of files) writeFileSync(join(folder, f.name), f.data);
}

const waitFor = async (ok: () => boolean, ms = 5000) => {
  const until = Date.now() + ms;
  while (!ok()) {
    if (Date.now() > until) throw new Error("timed out");
    await new Promise((r) => setTimeout(r, 20));
  }
};

beforeAll(async () => {
  write(join(songs, "Armygeddon"), [
    { name: "song.ini", data: makeSongIni({ name: "Armygeddon", artist: "Muldjord", song_length: 197000 }) },
    { name: "notes.mid", data: makeMidi() },
    // Big enough to need many chunks and acknowledgements (the window is 8 × 256 KB).
    { name: "song.ogg", data: new Uint8Array(5 * 1024 * 1024 + 123).map((_, i) => (i * 31) & 0xff) },
    { name: "guitar.ogg", data: makeOgg() },
  ]);
  write(join(songs, "Feelings"), songFolder({ audio: true }));
  relay = await startRelay({
    port: 0,
    host: "127.0.0.1",
    shareVerify: async (token) => (token === "good-token" ? { code: CODE, name: "Sam's songs" } : null),
  });
  base = `http://127.0.0.1:${relay.port}/shares`;
  server = await startServer(
    { folders: [songs], port: 0, host: "127.0.0.1", name: "", rescanSec: 0, data: join(dir, "data"), share: true, unlink: false, api: "", relay: `ws://127.0.0.1:${relay.port}/shares` },
    { log: () => {}, token: () => "good-token", onShare: (e) => events.push(e) },
  );
  await waitFor(() => events.some((e) => e.state === "sharing"));
});

afterAll(async () => {
  await server?.close();
  await relay?.close();
  rmSync(dir, { recursive: true, force: true });
});

const share = (path = "") => `${base}/${CODE}${path}`;

describe("sharing through the relay", () => {
  it("tells the song server its share code and address, and takes the name set on the website", async () => {
    const sharing = events.find((e) => e.state === "sharing") as Extract<ShareEvent, { state: "sharing" }>;
    expect(sharing).toMatchObject({ code: CODE, url: share(), name: "Sam's songs" });
    const m = (await (await fetch(share())).json()) as Record<string, unknown>;
    expect(m).toMatchObject({ protocol: "riffover-source/1", name: "Sam's songs" });
  });

  it("answers searches with links through the share, and the code works in any case or with its dash", async () => {
    const page = (await (await fetch(`${base}/k7q2-mxw4/songs?q=armygeddon`)).json()) as { items: ProtocolSong[] };
    expect(page.items.map((s) => s.title)).toEqual(["Armygeddon"]);
    for (const f of page.items[0].files) expect(f.url.startsWith(`${share()}/files/`)).toBe(true);
  });

  it("streams files whole, with the sha256 they were listed with, and byte ranges", async () => {
    const [song] = ((await (await fetch(share("/songs?q=armygeddon"))).json()) as { items: ProtocolSong[] }).items;
    for (const f of song.files) {
      const bytes = new Uint8Array(await (await fetch(f.url)).arrayBuffer());
      expect(bytes.length).toBe(f.size);
      expect(createHash("sha256").update(bytes).digest("hex")).toBe(f.sha256);
    }
    const audio = song.files.find((f) => f.role === "song")!;
    const part = await fetch(audio.url, { headers: { range: "bytes=100-199" } });
    expect(part.status).toBe(206);
    expect(part.headers.get("content-range")).toBe(`bytes 100-199/${audio.size}`);
    expect((await part.arrayBuffer()).byteLength).toBe(100);
  });

  it("serves several downloads at once", async () => {
    const [feelings] = ((await (await fetch(share("/songs?q=feelings"))).json()) as { items: ProtocolSong[] }).items;
    const pkg = feelings.files.find((f) => f.role === "package")!;
    const all = await Promise.all([1, 2, 3, 4].map(async () => createHash("sha256").update(new Uint8Array(await (await fetch(pkg.url)).arrayBuffer())).digest("hex")));
    expect(new Set(all)).toEqual(new Set([pkg.sha256]));
  });

  it("knows how many songs are shared, without asking the PC", async () => {
    await waitFor(() => relay.shares.get(CODE)?.state.songs === 2);
    const s = (await (await fetch(share("/status"))).json()) as Record<string, unknown>;
    expect(s).toMatchObject({ code: CODE, online: true, name: "Sam's songs", songs: 2 });
  });

  it("passes on only the protocol's paths and only reads", async () => {
    expect((await fetch(share("/admin"))).status).toBe(404);
    expect((await fetch(share("/songs"), { method: "POST" })).status).toBe(405);
    expect((await fetch(`${base}/NOPE/songs`)).status).toBe(404);
  });

  it("an unknown code is simply offline, never seen", async () => {
    const res = await fetch(`${base}/ABCDEFGH/songs`);
    expect(res.status).toBe(503);
    expect(await res.json()).toMatchObject({ code: "share_offline", last_seen_at: null });
  });

  it("refuses a token the website doesn't know", async () => {
    const ws = new (WebSocket as unknown as new (u: string, i: { headers: Record<string, string> }) => WebSocket)(`ws://127.0.0.1:${relay.port}/shares`, { headers: { Authorization: "Bearer bad" } });
    const first = await new Promise<string>((ok) => ws.addEventListener("message", (e) => ok(String(e.data))));
    expect(JSON.parse(first)).toMatchObject({ type: "error", code: "sign-in" });
  });

  it("says when the PC went offline and when it was last seen, then comes back", async () => {
    server.share!.stop();
    await waitFor(() => relay.shares.get(CODE)?.online === false);
    const res = await fetch(share("/songs"));
    expect(res.status).toBe(503);
    const body = (await res.json()) as { code: string; message: string; last_seen_at: string };
    expect(body.code).toBe("share_offline");
    expect(body.message).toBe("Sam's songs are offline right now.");
    expect(Date.now() - Date.parse(body.last_seen_at)).toBeLessThan(10_000);
    server.share!.start();
    await waitFor(() => relay.shares.get(CODE)?.online === true);
    expect((await fetch(share("/songs"))).status).toBe(200);
  });

  it("a second computer sharing the same account takes over, and the first stops trying", async () => {
    const other: ShareEvent[] = [];
    const second = await startServer(
      { folders: [songs], port: 0, host: "127.0.0.1", name: "", rescanSec: 0, data: join(dir, "data2"), share: true, unlink: false, api: "", relay: `ws://127.0.0.1:${relay.port}/shares` },
      { log: () => {}, token: () => "good-token", onShare: (e) => other.push(e) },
    );
    try {
      await waitFor(() => other.some((e) => e.state === "sharing"));
      await waitFor(() => server.share!.last.state === "replaced");
      expect((await fetch(share("/songs"))).status).toBe(200);
    } finally {
      await second.close();
    }
  });
});
