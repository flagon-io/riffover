/**
 * Shares: a player's song server, reachable by friends through the relay with no port forwarding
 * (docs/song-server.md). The song server connects out to `/shares` with its owner's sign-in token; the relay
 * learns the owner's share code from the Riffover API and from then on answers HTTP requests for
 * `/shares/<code>/…` by passing them down that socket and streaming the answer back. To the game, a share is
 * an ordinary https source at `https://rooms.riffover.com/shares/<code>`.
 *
 * Wire format on the sharer's socket (text frames are JSON):
 *   relay → server  {"type":"sharing","code","url","name"}               once accepted
 *   relay → server  {"type":"request","id","method","path","headers"}    a friend's request (path includes the query)
 *   server → relay  {"type":"response","id","status","headers"}          the answer's head
 *   server → relay  binary: 4-byte id (big-endian), then up to CHUNK_BYTES of the body
 *   relay → server  {"type":"ack","id"}                                   one per chunk passed on (at most WINDOW unacknowledged)
 *   server → relay  {"type":"end","id"} | {"type":"abort","id"}
 *   relay → server  {"type":"cancel","id"}                               the friend went away
 *   server → relay  {"type":"status","songs"}                            how many songs it shares (after each scan)
 *   server → relay  {"type":"ping"}  →  {"type":"pong"}                  keepalive
 *   relay → server  {"type":"error","code","message"} and close           e.g. "replaced": the same account shares from elsewhere now
 *
 * Only the protocol's own paths are passed on, only GET and HEAD, only a few request headers, and only the
 * response headers a source needs. One share serves MAX_CONCURRENT requests at once.
 */

export const SHARE_CHUNK_BYTES = 256 * 1024;
export const SHARE_WINDOW = 8;
export const MAX_CONCURRENT = 12;
/** How long the server has to start answering. */
export const HEAD_TIMEOUT_MS = 20_000;
/** Largest answer passed on: a package (200 MB) and change. */
export const MAX_BODY_BYTES = 210 * 1024 * 1024;

const PASS_REQUEST = ["accept", "range", "if-none-match"];
const PASS_RESPONSE = ["content-type", "content-length", "content-range", "accept-ranges", "etag", "cache-control"];
const PATH = /^\/(|songs|match|suggest|browse|files\/[A-Za-z0-9_-]{1,64}\/[a-z]{1,16})$/;

export type ShareErrorCode = "sign-in" | "replaced" | "bad-message";
const SHARE_ERROR_TEXT: Record<ShareErrorCode, string> = {
  "sign-in": "Sharing songs needs a signed-in Riffover account.",
  replaced: "Your songs are being shared from another computer now.",
  "bad-message": "The relay couldn't read a message.",
};
export const shareError = (code: ShareErrorCode) => JSON.stringify({ type: "error", code, message: SHARE_ERROR_TEXT[code] });

/** A sharer's socket, as a host gives it to the hub. */
export interface ShareSocket {
  sendText(text: string): void;
  sendBinary(data: Uint8Array): void;
  close(code: number, reason: string): void;
}

/** What the relay keeps about a share between connections (a host may store it). */
export interface ShareState {
  name: string;
  songs: number;
  lastSeenAt: number | null;
}

type Pending = {
  writer: WritableStreamDefaultWriter<Uint8Array> | null;
  head: (r: Response) => void;
  fail: (r: Response) => void;
  sent: number;
  timer: ReturnType<typeof setTimeout> | null;
  writes: Promise<void>;
};

const cors = { "access-control-allow-origin": "*", "access-control-expose-headers": "content-length, etag" };

export function shareJson(body: unknown, status: number, headers: Record<string, string> = {}) {
  return new Response(`${JSON.stringify(body, null, 2)}\n`, { status, headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store", ...cors, ...headers } });
}

/** The share code in a path segment, canonical (8 characters, no 0/O/1/I/L), or null. */
export function normalizeShareCode(input: string): string | null {
  const code = input.replace(/[\s-]/g, "").toUpperCase();
  return /^[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{8}$/.test(code) ? code : null;
}

/** One share: at most one sharer socket, and the friends' requests in flight on it. */
export class ShareHub {
  private socket: ShareSocket | null = null;
  private readonly pending = new Map<number, Pending>();
  private nextId = 1;
  state: ShareState;
  readonly code: string;
  private readonly hooks: { saved?: (state: ShareState) => void; now?: () => number };

  constructor(code: string, state: ShareState, hooks: { saved?: (state: ShareState) => void; now?: () => number } = {}) {
    this.code = code;
    this.state = state;
    this.hooks = hooks;
  }

  private now() {
    return this.hooks.now?.() ?? Date.now();
  }

  get online() {
    return this.socket !== null;
  }

  /** A sharer connected (its token already checked): it replaces any other. */
  attach(socket: ShareSocket, info: { url: string; name: string }) {
    if (this.socket && this.socket !== socket) {
      const old = this.socket;
      this.detach(old);
      try {
        old.sendText(shareError("replaced"));
        old.close(4001, "replaced");
      } catch {
        // Already gone.
      }
    }
    this.socket = socket;
    this.state = { ...this.state, name: info.name, lastSeenAt: this.now() };
    this.hooks.saved?.(this.state);
    socket.sendText(JSON.stringify({ type: "sharing", code: this.code, url: info.url, name: info.name }));
  }

  /** A sharer socket that's still open after the host slept (Cloudflare hibernation): carry on with it, quietly. */
  resume(socket: ShareSocket) {
    this.socket = socket;
  }

  /** The sharer's socket closed: every request in flight fails. */
  detach(socket: ShareSocket) {
    if (this.socket !== socket) return;
    this.socket = null;
    this.state = { ...this.state, lastSeenAt: this.now() };
    this.hooks.saved?.(this.state);
    for (const [id, p] of this.pending) this.finish(id, p, "abort");
  }

  /** A frame from the sharer. */
  async message(socket: ShareSocket, data: string | ArrayBuffer | Uint8Array) {
    if (this.socket !== socket) return;
    if (typeof data !== "string") return this.chunk(data instanceof Uint8Array ? data : new Uint8Array(data));
    let m: { type?: unknown; id?: unknown; status?: unknown; headers?: unknown; songs?: unknown };
    try {
      m = JSON.parse(data);
    } catch {
      return;
    }
    const id = typeof m.id === "number" ? m.id : -1;
    const p = this.pending.get(id);
    switch (m.type) {
      case "ping":
        socket.sendText('{"type":"pong"}');
        return;
      case "status":
        if (typeof m.songs === "number" && Number.isInteger(m.songs) && m.songs >= 0) {
          this.state = { ...this.state, songs: m.songs, lastSeenAt: this.now() };
          this.hooks.saved?.(this.state);
        }
        return;
      case "response":
        if (p && !p.writer && typeof m.status === "number") this.respond(id, p, m.status, m.headers);
        return;
      case "end":
      case "abort":
        if (p) this.finish(id, p, m.type);
        return;
    }
  }

  private respond(id: number, p: Pending, status: number, raw: unknown) {
    if (p.timer) clearTimeout(p.timer);
    const headers: Record<string, string> = { ...cors };
    if (raw && typeof raw === "object") {
      for (const [k, v] of Object.entries(raw as Record<string, unknown>)) if (PASS_RESPONSE.includes(k.toLowerCase()) && typeof v === "string") headers[k.toLowerCase()] = v;
    }
    const length = Number(headers["content-length"] ?? 0);
    if (length > MAX_BODY_BYTES) {
      this.cancel(id);
      this.pending.delete(id);
      return p.fail(shareJson({ message: "That file is larger than the relay passes on." }, 502));
    }
    const noBody = status === 204 || status === 304;
    const { readable, writable } = new TransformStream<Uint8Array, Uint8Array>();
    p.writer = writable.getWriter();
    p.head(new Response(noBody ? null : readable, { status: status >= 200 && status <= 599 ? status : 502, headers }));
    if (noBody) this.finish(id, p, "end");
  }

  private chunk(data: Uint8Array) {
    if (data.length < 4) return;
    const id = new DataView(data.buffer, data.byteOffset, 4).getUint32(0);
    const p = this.pending.get(id);
    if (!p?.writer) return;
    const body = data.subarray(4);
    p.sent += body.length;
    if (p.sent > MAX_BODY_BYTES) return this.finish(id, p, "abort");
    const writer = p.writer;
    p.writes = p.writes
      .then(() => writer.write(body.slice()))
      .then(
        () => this.socket?.sendText(JSON.stringify({ type: "ack", id })),
        () => {
          // The friend went away.
          this.cancel(id);
          this.pending.delete(id);
        },
      );
  }

  private finish(id: number, p: Pending, how: "end" | "abort") {
    this.pending.delete(id);
    if (p.timer) clearTimeout(p.timer);
    if (!p.writer) {
      p.fail(this.offline(how === "abort" ? "The shared songs stopped answering." : undefined));
      return;
    }
    const writer = p.writer;
    void p.writes.then(() => (how === "end" ? writer.close() : writer.abort(new Error("the sharer went away")))).catch(() => {});
  }

  private cancel(id: number) {
    try {
      this.socket?.sendText(JSON.stringify({ type: "cancel", id }));
    } catch {
      // The sharer's gone.
    }
  }

  /** The answer for a share that isn't connected: who it is and when it was last here. */
  offline(message?: string) {
    const name = this.state.name || "These songs";
    return shareJson(
      {
        message: message ?? `${name} ${name.endsWith("s") ? "are" : "is"} offline right now.`,
        code: "share_offline",
        name: this.state.name || null,
        last_seen_at: this.state.lastSeenAt ? new Date(this.state.lastSeenAt).toISOString() : null,
      },
      503,
      { "retry-after": "60" },
    );
  }

  /** Online or not, when last seen, and how many songs, without asking the sharer. */
  status() {
    return shareJson(
      {
        code: this.code,
        online: this.online,
        name: this.state.name || null,
        songs: this.state.songs,
        last_seen_at: this.state.lastSeenAt ? new Date(this.state.lastSeenAt).toISOString() : null,
      },
      200,
      { "cache-control": "no-store" },
    );
  }

  /** A friend's request for `/shares/<code><path>`. */
  fetch(request: Request, path: string, query: string): Promise<Response> {
    if (request.method === "OPTIONS") {
      return Promise.resolve(
        new Response(null, { status: 204, headers: { ...cors, "access-control-allow-methods": "GET, HEAD, OPTIONS", "access-control-allow-headers": "Accept, Range", "access-control-max-age": "86400" } }),
      );
    }
    if (request.method !== "GET" && request.method !== "HEAD") return Promise.resolve(shareJson({ message: "Method Not Allowed" }, 405, { allow: "GET, HEAD, OPTIONS" }));
    if (path === "/status") return Promise.resolve(this.status());
    if (!PATH.test(path)) return Promise.resolve(shareJson({ message: "Not Found" }, 404));
    const socket = this.socket;
    if (!socket) return Promise.resolve(this.offline());
    if (this.pending.size >= MAX_CONCURRENT) return Promise.resolve(shareJson({ message: "These songs are busy. Try again in a moment." }, 503, { "retry-after": "5" }));
    const id = this.nextId++;
    const headers: Record<string, string> = {};
    for (const k of PASS_REQUEST) {
      const v = request.headers.get(k);
      if (v && v.length <= 200) headers[k] = v;
    }
    return new Promise<Response>((resolve) => {
      const p: Pending = { writer: null, head: resolve, fail: resolve, sent: 0, timer: null, writes: Promise.resolve() };
      p.timer = setTimeout(() => {
        if (this.pending.get(id) !== p) return;
        this.pending.delete(id);
        this.cancel(id);
        resolve(shareJson({ message: "The shared songs took too long to answer." }, 504));
      }, HEAD_TIMEOUT_MS);
      this.pending.set(id, p);
      request.signal?.addEventListener("abort", () => {
        if (this.pending.get(id) !== p) return;
        this.cancel(id);
        this.finish(id, p, "abort");
      });
      socket.sendText(JSON.stringify({ type: "request", id, method: request.method, path: `${path === "/" ? "" : path}${query}`, headers }));
    });
  }
}

/**
 * Whose share a sign-in token is: asks the Riffover API (`GET <api>/me/share`). Null for a token it refuses.
 * With no API configured (local development) a token that is itself a share code shares under that code.
 */
export type ShareVerify = (token: string) => Promise<{ code: string; name: string; url?: string } | null>;

export function apiShareVerify(api: string | undefined, fetchImpl: typeof fetch = fetch, timeoutMs = 5000): ShareVerify {
  const base = api?.trim().replace(/\/+$/, "");
  if (!base) {
    return async (token) => {
      const code = normalizeShareCode(token);
      return code ? { code, name: `${code}'s songs` } : null;
    };
  }
  return async (token) => {
    try {
      const res = await fetchImpl(`${base}/me/share`, { headers: { Authorization: `Bearer ${token}`, Accept: "application/json" }, signal: AbortSignal.timeout(timeoutMs) });
      if (!res.ok) return null;
      const body = (await res.json()) as { code?: unknown; name?: unknown; url?: unknown };
      const code = typeof body.code === "string" ? normalizeShareCode(body.code) : null;
      if (!code) return null;
      return { code, name: typeof body.name === "string" ? body.name.slice(0, 40) : "", url: typeof body.url === "string" ? body.url : undefined };
    } catch {
      return null;
    }
  };
}

/** The bearer token on a request, or null. */
export const bearer = (header: string | null) => /^Bearer\s+(\S{1,512})$/i.exec(header ?? "")?.[1] ?? null;
