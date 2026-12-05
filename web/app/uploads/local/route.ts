import { error } from "@/lib/server/http";
import { env } from "@/lib/server/env";
import { contentDisposition, verifyLocalToken, writeLocalFile } from "@/lib/server/storage";
import { readFile } from "node:fs/promises";
import path from "node:path";

/**
 * The local storage driver's stand-in for presigned bucket URLs (development only): PUT stores a file,
 * GET downloads one, each with a token signed by the server for that key, size and type.
 */
function enabled() {
  return env.storage.driver() === "local" && !env.isProd();
}

export async function PUT(request: Request) {
  if (!enabled()) return error(404, "Not Found");
  const token = verifyLocalToken(env.authSecret(), new URL(request.url).searchParams.get("token") ?? "");
  if (!token || token.m !== "PUT") return error(403, "This upload link is invalid or has expired.");
  if ((request.headers.get("content-type") ?? "") !== token.t) return error(403, "The content type doesn't match the upload link.");
  const bytes = new Uint8Array(await request.arrayBuffer());
  if (bytes.length !== token.s) return error(403, "The file size doesn't match the upload link.");
  await writeLocalFile(env.storage.localDir(), token.k, bytes);
  return new Response(null, { status: 200 });
}

export async function GET(request: Request) {
  if (!enabled()) return error(404, "Not Found");
  const token = verifyLocalToken(env.authSecret(), new URL(request.url).searchParams.get("token") ?? "");
  if (!token || token.m !== "GET") return error(403, "This download link is invalid or has expired.");
  try {
    const bytes = await readFile(path.join(path.resolve(env.storage.localDir()), ...token.k.split("/")));
    return new Response(bytes, {
      headers: { "content-type": "application/octet-stream", "content-disposition": contentDisposition(token.f ?? path.basename(token.k)), "cache-control": "no-store" },
    });
  } catch {
    return error(404, "Not Found");
  }
}
