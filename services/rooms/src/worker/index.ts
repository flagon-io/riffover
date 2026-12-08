/**
 * The Cloudflare host. A room is one Durable Object named by its code (`idFromName(code)`), holding its
 * sockets with WebSocket hibernation, so an idle room costs nothing.
 *
 * The room's code is only known from the PC's first message (`hello`), so the Worker accepts the PC's socket
 * itself, reads `hello`, picks the room (a fresh code for a new one), opens a socket to that room's object and
 * passes frames both ways from then on, `hello` first. The relay core in the object does everything else.
 *
 * Trying room codes is limited per client address (src/core/limit.ts). A room's object only sees its own
 * room, so the counts live in one more Durable Object per address (`LimitObject`, `idFromName(address)`):
 * the Worker takes a slot there before it routes a `hello`, and gives a join's slot back once the room's first
 * answer shows it didn't fail with `not-found` or `full`.
 */
import { DurableObject as RpcDurableObject } from "cloudflare:workers";
import {
  type Attempt,
  ClientLimits,
  type ClientLimitsSnapshot,
  type Connection,
  type ErrorCode,
  type RoomMeta,
  type SavedPc,
  MAX_MESSAGE_BYTES,
  Relay,
  authFromApi,
  errorMessage,
  newCode,
  normalizeCode,
  normalizeShareCode,
  parseMessage,
  readHello,
  type ShareSocket,
  type ShareState,
  ShareHub,
  apiShareVerify,
  bearer,
  clientKey,
  countsAsFailedJoin,
  shareError,
  shareJson,
} from "../core/index.ts";

export interface Env {
  ROOMS: DurableObjectNamespace;
  SHARES: DurableObjectNamespace;
  LIMITS: DurableObjectNamespace<LimitObject>;
  RIFFOVER_API?: string;
}

const SHARE_HEADER = "X-Riffover-Share";

const ROOM_HEADER = "X-Riffover-Room";
const CREATE_HEADER = "X-Riffover-Create";
/** Set by the Worker when the PC's address is over the limits: the room lets it in only to rejoin. */
const REJOIN_ONLY_HEADER = "X-Riffover-Rejoin-Only";

/** The relay's clock, also used for away PCs' times on waking. */
const now = () => Date.now();

export default {
  async fetch(request: Request, env: Env, ctx: ExecutionContext): Promise<Response> {
    const url = new URL(request.url);
    if (url.pathname === "/health") return new Response("ok");
    if (url.pathname === "/shares" || url.pathname.startsWith("/shares/")) return shares(request, url, env);
    if (url.pathname !== "/rooms") return new Response(null, { status: 404 });
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") return new Response(null, { status: 426 });

    const pair = new WebSocketPair();
    const client = pair[0];
    const pc = pair[1];
    pc.accept();
    // Cloudflare sets CF-Connecting-IP to the client's address; a client can't set it itself.
    bridge(pc, env, ctx, clientKey(request.headers.get("CF-Connecting-IP")));
    return new Response(null, { status: 101, webSocket: client });
  },
} satisfies ExportedHandler<Env>;

/**
 * Shares (src/core/share.ts). A song server connects to /shares with its owner's token; the API says which
 * share is theirs, and the socket goes to that share's object. A friend's GET /shares/<code>/… goes to the
 * same object, which passes it down the socket.
 */
async function shares(request: Request, url: URL, env: Env): Promise<Response> {
  if (url.pathname === "/shares") {
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") return new Response(null, { status: 426 });
    const token = bearer(request.headers.get("Authorization"));
    const who = token ? await apiShareVerify(env.RIFFOVER_API)(token) : null;
    if (!who) {
      // Accept only to say why, so the song server can tell its player to sign in.
      const pair = new WebSocketPair();
      pair[1].accept();
      pair[1].send(shareError("sign-in"));
      pair[1].close(4000, "sign-in");
      return new Response(null, { status: 101, webSocket: pair[0] });
    }
    const stub = env.SHARES.get(env.SHARES.idFromName(who.code));
    const info = { code: who.code, name: who.name, url: who.url ?? `${url.origin}/shares/${who.code}` };
    return stub.fetch("https://share/connect", { headers: { Upgrade: "websocket", [SHARE_HEADER]: JSON.stringify(info) } });
  }
  const m = /^\/shares\/([^/]+)(\/.*)?$/.exec(url.pathname);
  const code = m ? normalizeShareCode(decodeURIComponent(m[1])) : null;
  if (!code) return shareJson({ message: "There's no share with that code." }, 404);
  const stub = env.SHARES.get(env.SHARES.idFromName(code));
  const inner = new Request(`https://share${m![2] || "/"}${url.search}`, request);
  inner.headers.set(SHARE_HEADER, JSON.stringify({ code }));
  return stub.fetch(inner);
}

/** One share: its song server's socket (hibernating while idle), and friends' requests passed down it. */
export class ShareObject implements DurableObject {
  private readonly state: DurableObjectState;
  private hub: ShareHub | null = null;
  private readonly sockets = new Map<WebSocket, ShareSocket>();

  constructor(state: DurableObjectState) {
    this.state = state;
    // Keepalive pings are answered without waking the object.
    state.setWebSocketAutoResponse(new WebSocketRequestResponsePair('{"type":"ping"}', '{"type":"pong"}'));
  }

  private async load(code: string): Promise<ShareHub> {
    if (this.hub) return this.hub;
    const saved = (await this.state.storage.get<ShareState>("share")) ?? { name: "", songs: 0, lastSeenAt: null };
    const hub = new ShareHub(code, saved, { saved: (s) => void this.state.storage.put("share", s), now });
    // Woken from hibernation with the song server still connected: carry on with its socket.
    for (const ws of this.state.getWebSockets()) hub.resume(this.socketFor(ws));
    this.hub = hub;
    return hub;
  }

  private socketFor(ws: WebSocket): ShareSocket {
    let s = this.sockets.get(ws);
    if (!s) {
      s = { sendText: (t) => ws.send(t), sendBinary: (d) => ws.send(d), close: (c, r) => closeQuietly(ws, c, r) };
      this.sockets.set(ws, s);
    }
    return s;
  }

  async fetch(request: Request): Promise<Response> {
    const info = JSON.parse(request.headers.get(SHARE_HEADER) ?? "{}") as { code?: string; name?: string; url?: string };
    if (!info.code) return new Response(null, { status: 400 });
    const hub = await this.load(info.code);
    if (request.headers.get("Upgrade")?.toLowerCase() === "websocket") {
      const pair = new WebSocketPair();
      this.state.acceptWebSocket(pair[1]);
      pair[1].serializeAttachment({ code: info.code });
      hub.attach(this.socketFor(pair[1]), { url: info.url ?? "", name: info.name ?? "" });
      return new Response(null, { status: 101, webSocket: pair[0] });
    }
    const url = new URL(request.url);
    return hub.fetch(request, url.pathname, url.search);
  }

  private async hubFor(ws: WebSocket): Promise<ShareHub> {
    const { code } = (ws.deserializeAttachment() as { code: string } | null) ?? { code: "" };
    return this.load(code);
  }

  async webSocketMessage(ws: WebSocket, message: string | ArrayBuffer): Promise<void> {
    await (await this.hubFor(ws)).message(this.socketFor(ws), message);
  }

  async webSocketClose(ws: WebSocket, code: number): Promise<void> {
    (await this.hubFor(ws)).detach(this.socketFor(ws));
    this.sockets.delete(ws);
    closeQuietly(ws, code, "bye");
  }

  async webSocketError(ws: WebSocket): Promise<void> {
    (await this.hubFor(ws)).detach(this.socketFor(ws));
    this.sockets.delete(ws);
  }
}

/**
 * Waits for the PC's `hello`, takes a slot with its client's limiter, connects it to its room's object, then
 * passes frames both ways.
 */
function bridge(pc: WebSocket, env: Env, ctx: ExecutionContext, client: string): void {
  let room: WebSocket | null = null;
  let connecting = false;
  let closed = false;
  const queued: (string | ArrayBuffer)[] = [];

  const reject = (code: Parameters<typeof errorMessage>[0]) => {
    closed = true;
    try {
      pc.send(JSON.stringify(errorMessage(code)));
      pc.close(1000, code);
    } catch {
      // The PC already went.
    }
  };

  /** The PC's slot with the limits (src/core/limit.ts) for this `hello`, taken before its room's object sees it. */
  const limits = env.LIMITS.get(env.LIMITS.idFromName(client));
  let attempt: Attempt = "open";
  /** Where this hello's slot is held, to settle it: its address's LimitObject, this isolate's fallback, or none
   * (an over-the-limit PC let through only to rejoin). */
  let slot: "object" | "local" | null = null;
  /** The room's first answer to the PC settles its attempt: a join that got in, or failed otherwise, gives its slot back. */
  let answered = false;
  const settle = (data: string | ArrayBuffer) => {
    if (answered) return;
    answered = true;
    if (attempt !== "join" || slot === null) return;
    const message = parseMessage(data);
    const outcome = message?.type === "error" ? (message.code as ErrorCode) : null;
    if (countsAsFailedJoin(outcome)) return;
    if (slot === "local") localLimits.settle(client, attempt, outcome);
    else ctx.waitUntil(limits.settle(attempt, outcome).catch(() => {}));
  };

  pc.addEventListener("message", (event) => {
    const data = event.data as string | ArrayBuffer;
    if (room) {
      try {
        room.send(data);
      } catch {
        // The room closed this socket; its close reaches the PC.
      }
      return;
    }
    if (closed) return;
    if (connecting) {
      queued.push(data);
      return;
    }
    // The first frame: everything but the room code is checked again by the room's relay.
    if (typeof data !== "string" || data.length > MAX_MESSAGE_BYTES * 3) return reject("bad-message");
    const message = parseMessage(data);
    const hello = message && readHello(message);
    if (!hello) return reject("bad-message");
    const joining = hello.room !== null && hello.room !== undefined;
    attempt = joining ? "join" : "open";
    const code = joining ? normalizeCode(hello.room!) : null;
    connecting = true;
    // If the address's LimitObject can't be reached (or is overloaded, which one address can cause on purpose),
    // this isolate counts on its own: looser, as each isolate counts apart, but never no limit at all.
    const allowed = limits.take(attempt).then(
      (ok) => ({ ok, where: "object" as const }),
      () => ({ ok: localLimits.take(client, attempt), where: "local" as const }),
    );
    allowed
      .then(async ({ ok, where }) => {
        if (closed) return;
        slot = ok ? where : null;
        // Over the limits, a PC coming back to its room with its secret still gets in: the room checks the
        // secret and answers anything else with slow-down, the same answer as for a room that isn't there.
        const rejoinOnly = !ok && joining && !!code && !!hello.rejoin;
        if (!ok && !rejoinOnly) return reject("slow-down");
        if (joining && !code) return reject("not-found"); // not a code at all: still counts as a failed join
        const socket = await connectRoom(env, code, rejoinOnly);
        connecting = false;
        if (!socket) return reject(rejoinOnly ? "slow-down" : joining ? "not-found" : "full");
        if (closed) return socket.close(1000, "bye");
        room = socket;
        socket.accept();
        socket.addEventListener("message", (e) => {
          settle(e.data as string | ArrayBuffer);
          try {
            pc.send(e.data as string | ArrayBuffer);
          } catch {
            // The PC is closing.
          }
        });
        socket.addEventListener("close", (e) => closeQuietly(pc, e.code, e.reason));
        socket.addEventListener("error", () => closeQuietly(pc, 1011, "room error"));
        socket.send(data);
        for (const next of queued.splice(0)) socket.send(next);
      })
      .catch(() => {
        connecting = false;
        reject(joining ? "not-found" : "full");
      });
  });

  const end = () => {
    closed = true;
    if (room) closeQuietly(room, 1000, "bye");
  };
  pc.addEventListener("close", end);
  pc.addEventListener("error", end);
}

/** The limits this isolate keeps for addresses whose `LimitObject` can't be reached (see `take` above). */
const localLimits = new ClientLimits(now);

/** The key a client's slots are kept under in its own `LimitObject`. */
const LIMIT_KEY = "client";

/**
 * One client address's room-code limits. Its slot times are stored (so they survive the object being put
 * away), and an alarm clears them once the last has left the window.
 */
export class LimitObject extends RpcDurableObject<Env> {
  private readonly limits = new ClientLimits(now);

  constructor(ctx: DurableObjectState, env: Env) {
    super(ctx, env);
    void ctx.blockConcurrencyWhile(async () => {
      const saved = await ctx.storage.get<ClientLimitsSnapshot>("limits");
      if (saved) this.limits.restore(saved);
    });
  }

  /** Takes a slot for an attempt; false when the client must slow down. */
  async take(attempt: Attempt): Promise<boolean> {
    if (!this.limits.take(LIMIT_KEY, attempt)) return false;
    await this.save();
    return true;
  }

  /** A join's outcome: one that got in, or failed other than `not-found`/`full`, gives its slot back. */
  async settle(attempt: Attempt, outcome: ErrorCode | null): Promise<void> {
    this.limits.settle(LIMIT_KEY, attempt, outcome);
    await this.save();
  }

  async alarm(): Promise<void> {
    await this.save();
  }

  private async save(): Promise<void> {
    const snapshot = this.limits.snapshot(); // forgets slots out of the window, so clearAt is right
    const clearAt = this.limits.clearAt;
    if (clearAt === null) {
      await this.ctx.storage.deleteAll();
      return;
    }
    await this.ctx.storage.put("limits", snapshot);
    await this.ctx.storage.setAlarm(clearAt);
  }
}

/** A socket to the room's object: a fresh code for a new room (retrying taken ones), or the given room. */
async function connectRoom(env: Env, code: string | null, rejoinOnly = false): Promise<WebSocket | null> {
  for (let attempt = 0; attempt < 8; attempt++) {
    const name = code ?? newCode();
    const stub = env.ROOMS.get(env.ROOMS.idFromName(name));
    const headers: Record<string, string> = { Upgrade: "websocket", [ROOM_HEADER]: name };
    if (!code) headers[CREATE_HEADER] = "1";
    if (rejoinOnly) headers[REJOIN_ONLY_HEADER] = "1";
    const response = await stub.fetch("https://room/rooms", { headers });
    if (response.webSocket) return response.webSocket;
    if (code || response.status !== 409) break;
  }
  return null;
}

/** What's kept with each socket across hibernation: its room, and once it's in, its PC and rejoin secret. */
type Attachment = { code: string; pc?: SavedPc; rejoinOnly?: boolean };

/** One room. */
export class RoomObject implements DurableObject {
  private readonly state: DurableObjectState;
  private readonly relay: Relay;
  private readonly conns = new Map<WebSocket, Connection>();
  private readonly sockets = new Map<Connection, WebSocket>();
  private meta: RoomMeta | null = null;

  constructor(state: DurableObjectState, env: Env) {
    this.state = state;
    this.relay = new Relay({
      ...authFromApi(env.RIFFOVER_API),
      now,
      // The object's own name is the only code a room here can have.
      newCode: () => this.code() ?? newCode(),
      hooks: {
        joined: (conn, code, pc) => this.sockets.get(conn)?.serializeAttachment({ code, pc } satisfies Attachment),
        roomSaved: (meta) => {
          this.meta = meta;
          void this.state.storage.put("room", meta);
          // Wake when the first away PC's time is up, so a room nobody comes back to doesn't stay stored.
          if (meta.away?.length) void this.state.storage.setAlarm(Math.min(...meta.away.map((a) => a.until)));
        },
        roomDropped: () => {
          this.meta = null;
          void this.state.storage.deleteAll();
        },
      },
    });

    // Woken from hibernation (or first start): rebuild the room from storage, the sockets still open and the
    // PCs that are away. The relay closes it (and storage is cleared) if its host is neither here nor away.
    void state.blockConcurrencyWhile(async () => {
      this.meta = (await state.storage.get<RoomMeta>("room")) ?? null;
      const inRoom: { conn: Connection; pc: SavedPc }[] = [];
      for (const ws of state.getWebSockets()) {
        const attachment = ws.deserializeAttachment() as Attachment | null;
        const conn = this.connFor(ws);
        if (attachment?.pc) inRoom.push({ conn, pc: attachment.pc });
        else this.relay.open(conn, undefined, attachment?.rejoinOnly === true);
      }
      const at = now();
      if (this.meta && (inRoom.length > 0 || this.meta.away?.some((a) => a.until > at))) {
        this.relay.restore(this.meta, inRoom);
      } else if (this.meta) {
        this.meta = null;
        await state.storage.deleteAll();
      }
    });
  }

  /** The relay's connection for a socket, the same one each time. */
  private connFor(ws: WebSocket): Connection {
    let conn = this.conns.get(ws);
    if (!conn) {
      conn = {
        send: (text) => ws.send(text),
        close: (code, reason) => {
          // The relay is done with this socket (an error, the room closed, or a rejoin replaced it): it no
          // longer stands for its PC if the object hibernates before the close completes.
          try {
            const attachment = ws.deserializeAttachment() as Attachment | null;
            if (attachment?.pc) ws.serializeAttachment({ code: attachment.code } satisfies Attachment);
          } catch {
            // Already closed.
          }
          ws.close(code, reason);
        },
      };
      this.conns.set(ws, conn);
      this.sockets.set(conn, ws);
    }
    return conn;
  }

  /** This room's code: from storage, or from a socket that's waiting for its hello. */
  private code(): string | null {
    if (this.meta) return this.meta.code;
    for (const ws of this.state.getWebSockets()) {
      const attachment = ws.deserializeAttachment() as Attachment | null;
      if (attachment?.code) return attachment.code;
    }
    return null;
  }

  async fetch(request: Request): Promise<Response> {
    const code = request.headers.get(ROOM_HEADER);
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket" || !code) {
      return new Response(null, { status: 400 });
    }
    // A new room needs an unused code: this object must hold no room and no sockets.
    if (request.headers.get(CREATE_HEADER) && (this.meta || this.state.getWebSockets().length > 0)) {
      return new Response(null, { status: 409 });
    }
    // A PC let through only to rejoin can't open a room, and a room that isn't here has nobody to rejoin.
    const rejoinOnly = request.headers.get(REJOIN_ONLY_HEADER) === "1";
    if (rejoinOnly && !this.meta) return new Response(null, { status: 404 });
    const pair = new WebSocketPair();
    const server = pair[1];
    this.state.acceptWebSocket(server);
    server.serializeAttachment({ code, ...(rejoinOnly ? { rejoinOnly } : {}) } satisfies Attachment);
    this.relay.open(this.connFor(server), undefined, rejoinOnly);
    return new Response(null, { status: 101, webSocket: pair[0] });
  }

  /** The first away PC's time is up (set by roomSaved). */
  async alarm(): Promise<void> {
    this.relay.expire();
  }

  async webSocketMessage(ws: WebSocket, message: string | ArrayBuffer): Promise<void> {
    await this.relay.message(this.connFor(ws), message);
  }

  async webSocketClose(ws: WebSocket, code: number): Promise<void> {
    this.gone(ws);
    closeQuietly(ws, code, "bye");
  }

  async webSocketError(ws: WebSocket): Promise<void> {
    this.gone(ws);
  }

  private gone(ws: WebSocket): void {
    const conn = this.conns.get(ws);
    if (!conn) return;
    this.conns.delete(ws);
    this.sockets.delete(conn);
    this.relay.close(conn);
  }
}

/** Closes a socket, mapping codes that can't be sent (1005, 1006, …) to a normal close. */
function closeQuietly(ws: WebSocket, code: number, reason: string): void {
  const sendable = code === 1000 || (code >= 3000 && code <= 4999) || (code >= 1001 && code <= 1014 && code !== 1004 && code !== 1005 && code !== 1006);
  try {
    ws.close(sendable ? code : 1000, reason);
  } catch {
    // Already closed.
  }
}
