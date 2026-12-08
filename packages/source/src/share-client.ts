/**
 * Sharing through the relay: the song server connects out to the relay's `/shares` with its owner's sign-in
 * token, and answers the requests friends send to `https://rooms.riffover.com/shares/<code>` with the same
 * handler it serves on the network, so no port forwarding is needed. The wire format is the relay's
 * (services/rooms/src/core/share.ts).
 */

const CHUNK = 256 * 1024;
const WINDOW = 8;
const PING_MS = 25_000;

export type ShareEvent =
  | { state: "connecting" }
  | { state: "sharing"; code: string; url: string; name: string }
  | { state: "offline"; message: string; retryInSec: number }
  | { state: "sign-in"; message: string }
  | { state: "replaced"; message: string };

export type ShareClientOptions = {
  /** The relay's share endpoint, e.g. wss://rooms.riffover.com/shares. */
  relay: string;
  /** A current sign-in token (asked again before each connection, so it can be refreshed). */
  token: () => Promise<string | null> | string | null;
  /** The source's fetch handler for a public address (links in answers are made from it). */
  handler: (publicUrl: string) => (request: Request) => Promise<Response>;
  /** How many songs are shared (sent to the relay for friends' "online · 86 songs"). */
  songs: () => number;
  onEvent?: (e: ShareEvent) => void;
};

type Outgoing = { reader: ReadableStreamDefaultReader<Uint8Array> | null; credit: number; wake: (() => void) | null; cancelled: boolean };

export class ShareClient {
  private ws: WebSocket | null = null;
  private stopped = false;
  private attempt = 0;
  private timer: ReturnType<typeof setTimeout> | null = null;
  private ping: ReturnType<typeof setInterval> | null = null;
  private handle: ((r: Request) => Promise<Response>) | null = null;
  private readonly out = new Map<number, Outgoing>();
  last: ShareEvent = { state: "connecting" };

  constructor(private readonly opts: ShareClientOptions) {}

  start() {
    this.stopped = false;
    void this.connect();
  }

  stop() {
    this.stopped = true;
    if (this.timer) clearTimeout(this.timer);
    if (this.ping) clearInterval(this.ping);
    for (const o of this.out.values()) this.drop(o);
    this.out.clear();
    try {
      this.ws?.close(1000, "bye");
    } catch {
      // Already closed.
    }
    this.ws = null;
  }

  /** Tells the relay how many songs are shared now (after a rescan). */
  reportSongs() {
    this.send({ type: "status", songs: this.opts.songs() });
  }

  private emit(e: ShareEvent) {
    this.last = e;
    this.opts.onEvent?.(e);
  }

  private send(m: unknown) {
    if (this.ws?.readyState === WebSocket.OPEN) this.ws.send(JSON.stringify(m));
  }

  private retry(message: string, longer = false) {
    if (this.stopped) return;
    const sec = longer ? 60 : Math.min(60, 2 ** Math.min(this.attempt, 6));
    this.attempt++;
    this.emit({ state: "offline", message, retryInSec: sec });
    this.timer = setTimeout(() => void this.connect(), sec * 1000);
  }

  private async connect() {
    if (this.stopped) return;
    this.emit({ state: "connecting" });
    const token = await Promise.resolve(this.opts.token()).catch(() => null);
    if (!token) {
      this.emit({ state: "sign-in", message: "Sign in to Riffover to share your songs through Riffover." });
      this.timer = setTimeout(() => void this.connect(), 30_000);
      return;
    }
    let ws: WebSocket;
    try {
      // Node and Bun both take headers here; the token never goes in the URL.
      ws = new (WebSocket as unknown as new (url: string, init: { headers: Record<string, string> }) => WebSocket)(this.opts.relay, { headers: { Authorization: `Bearer ${token}` } });
    } catch (e) {
      return this.retry(`Couldn't reach Riffover's relay: ${(e as Error).message}`);
    }
    ws.binaryType = "arraybuffer";
    this.ws = ws;
    let refused: string | null = null;
    ws.addEventListener("message", (ev) => {
      if (typeof ev.data !== "string") return;
      let m: Record<string, unknown>;
      try {
        m = JSON.parse(ev.data);
      } catch {
        return;
      }
      switch (m.type) {
        case "sharing": {
          this.attempt = 0;
          const url = String(m.url);
          this.handle = this.opts.handler(url);
          this.emit({ state: "sharing", code: String(m.code), url, name: String(m.name ?? "") });
          this.reportSongs();
          return;
        }
        case "request":
          void this.answer(Number(m.id), String(m.method), String(m.path), (m.headers ?? {}) as Record<string, string>);
          return;
        case "ack": {
          const o = this.out.get(Number(m.id));
          if (o) {
            o.credit++;
            o.wake?.();
          }
          return;
        }
        case "cancel": {
          const o = this.out.get(Number(m.id));
          if (o) {
            this.out.delete(Number(m.id));
            this.drop(o);
          }
          return;
        }
        case "error":
          refused = String(m.code);
          if (refused === "replaced") this.emit({ state: "replaced", message: String(m.message) });
          else if (refused === "sign-in") this.emit({ state: "sign-in", message: String(m.message) });
          return;
      }
    });
    ws.addEventListener("open", () => {
      this.ping = setInterval(() => this.send({ type: "ping" }), PING_MS);
    });
    ws.addEventListener("close", () => {
      if (this.ping) clearInterval(this.ping);
      this.ping = null;
      for (const o of this.out.values()) this.drop(o);
      this.out.clear();
      if (this.ws === ws) this.ws = null;
      if (this.stopped) return;
      // Replaced: another computer shares this account's songs now, so don't fight it.
      if (refused === "replaced") return;
      // A refused token: ask for a fresh one, but not in a tight loop.
      if (refused === "sign-in") return void (this.timer = setTimeout(() => void this.connect(), 30_000));
      this.retry("Lost the connection to Riffover's relay. Trying again.");
    });
    ws.addEventListener("error", () => {
      // close follows.
    });
  }

  private drop(o: Outgoing) {
    o.cancelled = true;
    o.wake?.();
    void o.reader?.cancel().catch(() => {});
  }

  private async answer(id: number, method: string, path: string, headers: Record<string, string>) {
    const ws = this.ws;
    if (!ws || !this.handle || !Number.isInteger(id)) return;
    const o: Outgoing = { reader: null, credit: WINDOW, wake: null, cancelled: false };
    this.out.set(id, o);
    let res: Response;
    try {
      res = await this.handle(new Request(`http://share${path.startsWith("/") ? path : `/${path}`}`, { method: method === "HEAD" ? "HEAD" : "GET", headers }));
    } catch {
      res = new Response(JSON.stringify({ message: "Something went wrong on this source." }), { status: 500, headers: { "content-type": "application/json" } });
    }
    if (o.cancelled) return void res.body?.cancel().catch(() => {});
    this.send({ type: "response", id, status: res.status, headers: Object.fromEntries(res.headers) });
    if (!res.body || method === "HEAD") {
      this.out.delete(id);
      return this.send({ type: "end", id });
    }
    const reader = res.body.getReader();
    o.reader = reader;
    const head = new Uint8Array(4);
    new DataView(head.buffer).setUint32(0, id);
    try {
      for (;;) {
        const { done, value } = await reader.read();
        if (done) break;
        for (let at = 0; at < value.length; at += CHUNK) {
          while (o.credit <= 0 && !o.cancelled) await new Promise<void>((wake) => (o.wake = wake));
          o.wake = null;
          if (o.cancelled || this.ws !== ws) return;
          const part = value.subarray(at, at + CHUNK);
          const frame = new Uint8Array(4 + part.length);
          frame.set(head);
          frame.set(part, 4);
          o.credit--;
          ws.send(frame);
        }
      }
      this.send({ type: "end", id });
    } catch {
      this.send({ type: "abort", id });
    } finally {
      this.out.delete(id);
    }
  }
}
