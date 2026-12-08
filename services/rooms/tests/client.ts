import { createServer, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import WebSocket from "ws";

type Message = Record<string, unknown>;

/** A real WebSocket client that queues what it receives. */
export class TestClient {
  readonly ws: WebSocket;
  private readonly inbox: Message[] = [];
  private waiters: (() => void)[] = [];
  readonly closed: Promise<{ code: number; reason: string }>;
  isClosed = false;

  private constructor(ws: WebSocket) {
    this.ws = ws;
    ws.on("message", (data) => {
      this.inbox.push(JSON.parse(data.toString()) as Message);
      this.wake();
    });
    this.closed = new Promise((resolve) =>
      ws.on("close", (code, reason) => {
        this.isClosed = true;
        this.wake();
        resolve({ code, reason: reason.toString() });
      }),
    );
  }

  static async connect(url: string, headers?: Record<string, string>): Promise<TestClient> {
    const ws = new WebSocket(url, { headers });
    const client = new TestClient(ws);
    await new Promise<void>((resolve, reject) => {
      ws.once("open", () => resolve());
      ws.once("error", reject);
    });
    return client;
  }

  private wake() {
    const waiters = this.waiters;
    this.waiters = [];
    for (const w of waiters) w();
  }

  send(message: Message | string): void {
    this.ws.send(typeof message === "string" ? message : JSON.stringify(message));
  }

  /** The next message (of `type`, skipping others), waiting up to `timeoutMs`. */
  async next(type?: string, timeoutMs = 5000): Promise<Message> {
    const deadline = Date.now() + timeoutMs;
    for (;;) {
      const index = this.inbox.findIndex((m) => !type || m.type === type);
      if (index >= 0) return this.inbox.splice(index, 1)[0];
      if (this.isClosed) throw new Error(`closed while waiting for ${type ?? "a message"}`);
      const left = deadline - Date.now();
      if (left <= 0) throw new Error(`timed out waiting for ${type ?? "a message"}`);
      await new Promise<void>((resolve) => {
        const timer = setTimeout(resolve, left);
        this.waiters.push(() => {
          clearTimeout(timer);
          resolve();
        });
      });
    }
  }

  /** Waits `ms` and returns everything received meanwhile. */
  async drain(ms = 200): Promise<Message[]> {
    await new Promise((r) => setTimeout(r, ms));
    return this.inbox.splice(0);
  }

  close(): void {
    this.ws.close();
  }
}

/** A stand-in for the Riffover API's GET /me: token "good" is Chase's account; anything else is refused. */
export async function startFakeApi(): Promise<{ url: string; close(): Promise<void> }> {
  const server: Server = createServer((request, response) => {
    const auth = request.headers.authorization;
    if (request.url === "/me" && auth === "Bearer good") {
      response.writeHead(200, { "content-type": "application/json" });
      response.end(JSON.stringify({ username: "chase", display_name: "Chase Account" }));
      return;
    }
    if (request.url === "/me/share" && auth === "Bearer good") {
      response.writeHead(200, { "content-type": "application/json" });
      response.end(JSON.stringify({ code: "K7Q2MXW4", display_code: "K7Q2-MXW4", name: "Chase's songs", followers: true }));
      return;
    }
    if (request.url === "/me" && auth === "Bearer nameless") {
      response.writeHead(200, { "content-type": "application/json" });
      response.end(JSON.stringify({ username: "nameless", display_name: null }));
      return;
    }
    response.writeHead(401).end();
  });
  await new Promise<void>((resolve) => server.listen(0, "127.0.0.1", resolve));
  const { port } = server.address() as AddressInfo;
  return {
    url: `http://127.0.0.1:${port}`,
    close: () =>
      new Promise((resolve) => {
        server.closeAllConnections();
        server.close(() => resolve());
      }),
  };
}
