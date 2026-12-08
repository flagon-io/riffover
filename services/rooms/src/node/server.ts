/** The Node host: one process holds every room in memory, serving WebSockets on /rooms. */
import { createServer } from "node:http";
import type { AddressInfo } from "node:net";
import { WebSocketServer, type RawData, type WebSocket } from "ws";
import { type Connection, MAX_MESSAGE_BYTES, Relay, type RelayOptions } from "../core/index.ts";

export interface RoomServer {
  /** The port it listens on. */
  port: number;
  relay: Relay;
  /** Closes every socket and stops listening. */
  close(): Promise<void>;
}

export async function startServer(options: { port?: number; host?: string } & RelayOptions = {}): Promise<RoomServer> {
  const relay = new Relay(options);
  const http = createServer((request, response) => {
    if (request.url === "/health") {
      response.writeHead(200, { "content-type": "text/plain" }).end("ok");
      return;
    }
    response.writeHead(request.url?.split("?")[0] === "/rooms" ? 426 : 404).end();
  });
  // ws enforces a hard cap well above the relay's, so a too-big message gets the relay's bad-message.
  const wss = new WebSocketServer({ noServer: true, maxPayload: 4 * MAX_MESSAGE_BYTES });

  http.on("upgrade", (request, socket, head) => {
    if (request.url?.split("?")[0] !== "/rooms") {
      socket.end("HTTP/1.1 404 Not Found\r\n\r\n");
      return;
    }
    wss.handleUpgrade(request, socket, head, (ws) => wss.emit("connection", ws));
  });

  wss.on("connection", (ws: WebSocket) => {
    const conn: Connection = {
      send: (text) => ws.send(text),
      close: (code, reason) => ws.close(code, reason),
    };
    relay.open(conn);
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
    close: () =>
      new Promise<void>((resolve) => {
        for (const ws of wss.clients) ws.terminate();
        wss.close();
        http.close(() => resolve());
      }),
  };
}

function rawText(data: RawData): string {
  if (Array.isArray(data)) return Buffer.concat(data).toString("utf8");
  if (data instanceof ArrayBuffer) return Buffer.from(data).toString("utf8");
  return data.toString("utf8");
}
