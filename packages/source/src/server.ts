import { createServer, type IncomingMessage, type ServerResponse } from "node:http";
import { homedir } from "node:os";
import { join, resolve } from "node:path";
import { Readable } from "node:stream";
import { sourceHandler } from "./endpoints";
import { Library } from "./folders";

/**
 * The Riffover song server: shares song folders with friends as a Riffover source (docs/song-server.md).
 * The same program runs three ways: on its own (this file, or the downloadable executable built from it),
 * in a container, and started by the game when a player turns on "Share my songs".
 *
 *   riffover-source [options] <songs folder>...
 *     --port <n>         port to listen on (default 8642; 0 picks a free one)
 *     --host <address>   address to listen on (default 0.0.0.0, every network)
 *     --name <text>      what friends see the source as (default "<computer>'s songs")
 *     --public-url <url> the address friends use, when a tunnel or proxy sits in front
 *     --rescan <sec>     read the folders again this often (default 300; 0 never)
 *     --data <folder>    where to keep its cache (default ~/.riffover-source)
 *
 * The same settings as environment variables, for containers: RIFFOVER_SONGS (folders separated by the
 * platform's path separator), PORT, HOST, RIFFOVER_SOURCE_NAME, RIFFOVER_PUBLIC_URL, RIFFOVER_RESCAN_SEC,
 * RIFFOVER_DATA. Once listening it prints one JSON line, {"listening":{"port":…,"songs":…}}, which the
 * game reads; everything else goes to stderr.
 */

export type ServerConfig = {
  folders: string[];
  port: number;
  host: string;
  name: string;
  publicUrl?: string;
  rescanSec: number;
  data: string;
};

const HELP = `Riffover song server: shares song folders with friends as a Riffover source.

Usage: riffover-source [options] <songs folder>...

  --port <n>          port to listen on (default 8642; 0 picks a free one)
  --host <address>    address to listen on (default 0.0.0.0)
  --name <text>       what friends see this source as
  --public-url <url>  the address friends use, when a tunnel or proxy sits in front
  --rescan <seconds>  read the folders again this often (default 300; 0 never)
  --data <folder>     where to keep the cache (default ~/.riffover-source)

Only share songs you have the rights to share.
Setup guides: https://www.riffover.com/docs/song-server`;

export function parseArgs(argv: string[], env: Record<string, string | undefined> = process.env): ServerConfig | { help: string } | { error: string } {
  const delim = process.platform === "win32" ? ";" : ":";
  const cfg: ServerConfig = {
    folders: (env.RIFFOVER_SONGS ?? "").split(delim).filter(Boolean),
    port: Number(env.PORT ?? 8642),
    host: env.HOST ?? "0.0.0.0",
    name: env.RIFFOVER_SOURCE_NAME ?? "",
    publicUrl: env.RIFFOVER_PUBLIC_URL || undefined,
    rescanSec: Number(env.RIFFOVER_RESCAN_SEC ?? 300),
    data: env.RIFFOVER_DATA ?? join(homedir(), ".riffover-source"),
  };
  const fromArgs: string[] = [];
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    const value = () => {
      const v = argv[++i];
      if (v === undefined) throw new Error(`${a} needs a value`);
      return v;
    };
    try {
      if (a === "--help" || a === "-h") return { help: HELP };
      else if (a === "--port") cfg.port = Number(value());
      else if (a === "--host") cfg.host = value();
      else if (a === "--name") cfg.name = value();
      else if (a === "--public-url") cfg.publicUrl = value();
      else if (a === "--rescan") cfg.rescanSec = Number(value());
      else if (a === "--data") cfg.data = value();
      else if (a.startsWith("--")) return { error: `Unknown option ${a}. Run with --help to see the options.` };
      else fromArgs.push(a);
    } catch (e) {
      return { error: (e as Error).message };
    }
  }
  if (fromArgs.length) cfg.folders = fromArgs;
  cfg.folders = cfg.folders.map((f) => resolve(f));
  if (!cfg.folders.length) return { error: `Give at least one songs folder.\n\n${HELP}` };
  if (!Number.isInteger(cfg.port) || cfg.port < 0 || cfg.port > 65535) return { error: "--port must be a whole number from 0 to 65535." };
  if (!Number.isFinite(cfg.rescanSec) || cfg.rescanSec < 0) return { error: "--rescan must be a number of seconds, 0 or more." };
  if (cfg.publicUrl && !/^https?:\/\/[^/?#]+(\/[^?#]*)?$/.test(cfg.publicUrl)) return { error: "--public-url must be a web address (https://…)." };
  cfg.name = cfg.name.trim().slice(0, 40);
  return cfg;
}

/** node:http in front of a fetch handler. */
export function nodeListener(handler: (r: Request) => Promise<Response>) {
  return async (req: IncomingMessage, res: ServerResponse) => {
    const url = `http://${req.headers.host ?? "localhost"}${req.url ?? "/"}`;
    const headers = new Headers();
    for (const [k, v] of Object.entries(req.headers)) if (typeof v === "string") headers.set(k, v);
    const out = await handler(new Request(url, { method: req.method, headers }));
    res.writeHead(out.status, Object.fromEntries(out.headers));
    if (!out.body || req.method === "HEAD") return void res.end();
    const body = Readable.fromWeb(out.body as import("node:stream/web").ReadableStream);
    body.on("error", () => res.destroy());
    res.on("close", () => body.destroy());
    body.pipe(res);
  };
}

export async function startServer(cfg: ServerConfig, log: (line: string) => void = (l) => process.stderr.write(`${l}\n`)) {
  const library = new Library({ roots: cfg.folders, cacheFile: join(cfg.data, "hashes.json"), log });
  const report = await library.scan();
  log(`Sharing ${report.songs.length} songs from ${cfg.folders.join(", ")}${report.skipped.length ? ` (${report.skipped.length} skipped)` : ""}.`);
  const name = cfg.name || "Songs";
  const handler = sourceHandler({
    manifest: () => ({
      name,
      description: `Songs shared from ${name}. Only share songs you have the rights to share.`,
      delivers: ["chart", "package"],
    }),
    index: () => library.index(),
    file: (id, role, request) => library.file(id, role, request),
    publicUrl: cfg.publicUrl,
  });
  const server = createServer(nodeListener(handler));
  await new Promise<void>((ok, fail) => {
    server.once("error", fail);
    server.listen(cfg.port, cfg.host, ok);
  });
  const address = server.address();
  const port = typeof address === "object" && address ? address.port : cfg.port;
  const timer = cfg.rescanSec > 0 ? setInterval(() => void library.scan().catch((e) => log(`rescan failed: ${(e as Error).message}`)), cfg.rescanSec * 1000) : null;
  timer?.unref();
  return {
    port,
    library,
    close: () =>
      new Promise<void>((ok) => {
        if (timer) clearInterval(timer);
        server.close(() => ok());
        server.closeAllConnections();
      }),
  };
}

export async function main() {
  const cfg = parseArgs(process.argv.slice(2));
  if ("help" in cfg) {
    process.stdout.write(`${cfg.help}\n`);
    return;
  }
  if ("error" in cfg) {
    process.stderr.write(`${cfg.error}\n`);
    process.exit(2);
  }
  const running = await startServer(cfg);
  process.stdout.write(`${JSON.stringify({ listening: { port: running.port, songs: running.library.index().size } })}\n`);
  process.stderr.write(`Friends can add this source at http://<this computer's address>:${running.port}${cfg.publicUrl ? ` or ${cfg.publicUrl}` : ""}\n`);
  const stop = () => void running.close().then(() => process.exit(0));
  process.on("SIGINT", stop);
  process.on("SIGTERM", stop);
  // The game keeps stdin open while it wants the server; when the game goes away (even if it crashed), stop.
  if (process.env.RIFFOVER_PARENT === "game") {
    process.stdin.on("end", stop);
    process.stdin.on("close", stop);
    process.stdin.resume();
  }
}
