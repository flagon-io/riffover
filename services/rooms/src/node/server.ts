/** The Node host: one process holds every room and share in memory, serving WebSockets on /rooms and /shares, and shares over HTTP. */
import { createServer, type IncomingMessage, type ServerResponse } from "node:http";
import { Readable } from "node:stream";
import type { AddressInfo } from "node:net";
import { WebSocketServer, type RawData, type WebSocket } from "ws";
import {
  ClientLimits,
  type Connection,
  MAX_MESSAGE_BYTES,
  Relay,
  type RelayOptions,
  SHARE_CHUNK_BYTES,
  ShareHub,
  type ShareSocket,
  type ShareVerify,
  apiShareVerify,
  bearer,
  clientKey,
  normalizeShareCode,
  shareError,
  shareJson,
} from "../core/index.ts";

export interface RoomServer {
  /** The port it listens on. */
  port: number;
  relay: Relay;
  shares: Map<string, ShareHub>;
  /** Closes every socket and stops listening. */
  close(): Promise<void>;
}

export type ServerOptions = {
  port?: number;
  host?: string;
  shareVerify?: ShareVerify;
  sharesUrl?: string;
  /**
   * Whether the proxy in front (Fly.io's) says who the client is: then the client's address is `Fly-Client-IP`,
   * else the last `X-Forwarded-For` entry (the one the proxy added). Off, both are ignored and the socket's
   * address is used, since anyone can send them. RIFFOVER_TRUST_PROXY=1.
   */
  trustProxy?: boolean;
} & RelayOptions;

export async function startServer(options: ServerOptions = {}): Promise<RoomServer> {
  // Room-code limits per client address (src/core/limit.ts), on unless the caller brings its own.
  const relay = new Relay({ ...options, limits: options.limits ?? new ClientLimits(options.now ?? Date.now) });
  const shares = new Map<string, ShareHub>();
  const shareVerify = options.shareVerify ?? apiShareVerify(undefined);
  const hub = (code: string) => {
    let h = shares.get(code);
    if (!h) shares.set(code, (h = new ShareHub(code, { name: "", songs: 0, lastSeenAt: null })));
    return h;
  };
  const http = createServer((request, response) => {
    const path = request.url?.split("?")[0] ?? "/";
    if (path === "/shares" || path.startsWith("/shares/")) {
      void serveShare(request, response, shares).catch(() => response.destroy());
      return;
    }
    if (request.url === "/health") {
      response.writeHead(200, { "content-type": "text/plain" }).end("ok");
      return;
    }
    response.writeHead(request.url?.split("?")[0] === "/rooms" ? 426 : 404).end();
  });
  // ws enforces a hard cap well above the relay's, so a too-big message gets the relay's bad-message.
  const wss = new WebSocketServer({ noServer: true, maxPayload: 4 * MAX_MESSAGE_BYTES });
  const shareWss = new WebSocketServer({ noServer: true, maxPayload: SHARE_CHUNK_BYTES + 1024 });

  http.on("upgrade", (request, socket, head) => {
    if (request.url?.split("?")[0] === "/shares") {
      // A song server sharing its owner's songs: the token says whose share it is.
      const token = bearer(request.headers.authorization ?? null);
      void (token ? shareVerify(token) : Promise.resolve(null)).then((who) => {
        shareWss.handleUpgrade(request, socket, head, (ws) => {
          if (!who) {
            ws.send(shareError("sign-in"));
            ws.close(4000, "sign-in");
            return;
          }
          const h = hub(who.code);
          const s: ShareSocket = { sendText: (t) => ws.send(t), sendBinary: (d) => ws.send(d), close: (c, r) => ws.close(c, r) };
          const base = options.sharesUrl ?? `http://${request.headers.host ?? "localhost"}/shares`;
          ws.on("message", (data: RawData, isBinary: boolean) => void h.message(s, isBinary ? toBytes(data) : rawText(data)));
          ws.on("close", () => h.detach(s));
          ws.on("error", () => ws.terminate());
          h.attach(s, { url: who.url ?? `${base}/${who.code}`, name: who.name });
        });
      });
      return;
    }
    if (request.url?.split("?")[0] !== "/rooms") {
      socket.end("HTTP/1.1 404 Not Found\r\n\r\n");
      return;
    }
    wss.handleUpgrade(request, socket, head, (ws) => wss.emit("connection", ws, request));
  });

  wss.on("connection", (ws: WebSocket, request: IncomingMessage) => {
    const conn: Connection = {
      send: (text) => ws.send(text),
      close: (code, reason) => ws.close(code, reason),
    };
    relay.open(conn, clientKey(clientAddress(request, options.trustProxy ?? false)));
    ws.on("message", (data: RawData, isBinary: boolean) => {
      void relay.message(conn, isBinary ? new ArrayBuffer(0) : rawText(data));
    });
    ws.on("close", () => relay.close(conn));
    ws.on("error", () => ws.terminate());
  });

  await new Promise<void>((resolve, reject) => {
    http.once("error", reject);
    http.listen(options.port ?? 8787, options.host, () => resolve());
  });

  return {
    port: (http.address() as AddressInfo).port,
    relay,
    shares,
    close: () =>
      new Promise<void>((resolve) => {
        for (const ws of wss.clients) ws.terminate();
        for (const ws of shareWss.clients) ws.terminate();
        wss.close();
        shareWss.close();
        http.close(() => resolve());
      }),
  };
}

/** The client's address: from the trusted proxy's headers when there is one, else the socket's. */
export function clientAddress(request: IncomingMessage, trustProxy: boolean): string {
  if (trustProxy) {
    const fly = request.headers["fly-client-ip"];
    if (typeof fly === "string" && fly.trim()) return fly.trim();
    const forwarded = request.headers["x-forwarded-for"];
    const last = (Array.isArray(forwarded) ? forwarded.join(",") : (forwarded ?? "")).split(",").at(-1)?.trim();
    if (last) return last;
  }
  return request.socket.remoteAddress ?? "";
}

function rawText(data: RawData): string {
  if (Array.isArray(data)) return Buffer.concat(data).toString("utf8");
  if (data instanceof ArrayBuffer) return Buffer.from(data).toString("utf8");
  return data.toString("utf8");
}

function toBytes(data: RawData): Uint8Array {
  if (Array.isArray(data)) return new Uint8Array(Buffer.concat(data));
  if (data instanceof ArrayBuffer) return new Uint8Array(data);
  return new Uint8Array(data.buffer, data.byteOffset, data.byteLength);
}

/** HTTP for /shares/<code>/…: a friend's request, answered by that share's hub. */
async function serveShare(request: IncomingMessage, response: ServerResponse, shares: Map<string, ShareHub>) {
  const url = new URL(request.url ?? "/", "http://relay");
  const m = /^\/shares\/([^/]+)(\/.*)?$/.exec(url.pathname);
  const code = m ? normalizeShareCode(decodeURIComponent(m[1])) : null;
  let answer: Response;
  if (!code) answer = shareJson({ message: "There's no share with that code." }, 404);
  else {
    // An unknown code is a share that was never here: offline, with nothing known about it.
    const h = shares.get(code) ?? new ShareHub(code, { name: "", songs: 0, lastSeenAt: null });
    const abort = new AbortController();
    response.on("close", () => abort.abort());
    const headers = new Headers();
    for (const [k, v] of Object.entries(request.headers)) if (typeof v === "string") headers.set(k, v);
    answer = await h.fetch(new Request(url, { method: request.method, headers, signal: abort.signal }), m![2] || "/", url.search);
  }
  response.writeHead(answer.status, Object.fromEntries(answer.headers));
  if (!answer.body || request.method === "HEAD") return void response.end();
  const body = Readable.fromWeb(answer.body as import("node:stream/web").ReadableStream);
  body.on("error", () => response.destroy());
  body.pipe(response);
}
