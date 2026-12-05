import { createHmac, timingSafeEqual } from "node:crypto";
import { mkdir, readFile, rm, stat, writeFile } from "node:fs/promises";
import path from "node:path";
import { AwsClient, AwsV4Signer } from "aws4fetch";
import { env } from "./env";

/**
 * Where uploaded files live. Browsers never get storage credentials: they get one short-lived presigned
 * URL per file, signed for that exact key, method, size and content type.
 *
 * - "s3": any S3-compatible bucket (Cloudflare R2 in production), configured from S3_* env vars. The
 *   account lives only in S3_ENDPOINT, so moving the bucket to another account is an env change.
 * - "local": files on disk, for development without a bucket. The presigned URLs point at this app's
 *   /uploads/local route, signed with BETTER_AUTH_SECRET.
 */
export interface Storage {
  readonly driver: "s3" | "local";
  /** A URL the browser can PUT the file to, and the headers it must send with it. */
  presignPut(key: string, file: { size: number; contentType: string }, expiresInSec?: number): Promise<{ url: string; headers: Record<string, string> }>;
  /** A short-lived URL that downloads the file under `filename`. */
  presignGet(key: string, filename: string, expiresInSec?: number): Promise<string>;
  head(key: string): Promise<{ size: number } | null>;
  get(key: string): Promise<Uint8Array | null>;
  /** Stores bytes the server made itself (replays). Uploads from browsers go through presignPut instead. */
  put(key: string, bytes: Uint8Array, contentType: string): Promise<void>;
  delete(key: string): Promise<void>;
}

export const PUT_URL_TTL = 10 * 60;
export const GET_URL_TTL = 5 * 60;

function contentDisposition(filename: string) {
  const ascii = filename.replace(/[^\x20-\x7e]/g, "_").replace(/["\\]/g, "_");
  return `attachment; filename="${ascii}"; filename*=UTF-8''${encodeURIComponent(filename)}`;
}

/** Keys are made by the server (submissions/<uuid>/<role>.<ext>); reject anything that could escape a folder. */
export function assertSafeKey(key: string) {
  if (!/^[a-z0-9][a-z0-9/_.-]*$/i.test(key) || key.includes("..") || key.includes("//")) throw new Error(`Unsafe storage key: ${key}`);
}

export function s3Storage(cfg: { endpoint: string; region: string; bucket: string; accessKeyId: string; secretAccessKey: string }): Storage {
  const client = new AwsClient({ accessKeyId: cfg.accessKeyId, secretAccessKey: cfg.secretAccessKey, service: "s3", region: cfg.region });
  const base = `${cfg.endpoint.replace(/\/+$/, "")}/${encodeURIComponent(cfg.bucket)}`;
  const objectUrl = (key: string) => {
    assertSafeKey(key);
    return `${base}/${key.split("/").map(encodeURIComponent).join("/")}`;
  };

  return {
    driver: "s3",
    async presignPut(key, file, expiresInSec = PUT_URL_TTL) {
      const headers = { "content-length": String(file.size), "content-type": file.contentType };
      // allHeaders signs content-length and content-type too, so the bucket refuses a body of any other size or type.
      const signer = new AwsV4Signer({
        method: "PUT",
        url: `${objectUrl(key)}?X-Amz-Expires=${expiresInSec}`,
        headers,
        accessKeyId: cfg.accessKeyId,
        secretAccessKey: cfg.secretAccessKey,
        service: "s3",
        region: cfg.region,
        signQuery: true,
        allHeaders: true,
      });
      const signed = await signer.sign();
      // The browser sets content-length itself; it only needs to send the content type.
      return { url: signed.url.toString(), headers: { "content-type": file.contentType } };
    },
    async presignGet(key, filename, expiresInSec = GET_URL_TTL) {
      const url = new URL(objectUrl(key));
      url.searchParams.set("X-Amz-Expires", String(expiresInSec));
      url.searchParams.set("response-content-disposition", contentDisposition(filename));
      const signed = await client.sign(url.toString(), { method: "GET", aws: { signQuery: true } });
      return signed.url;
    },
    async head(key) {
      const res = await client.fetch(objectUrl(key), { method: "HEAD" });
      if (res.status === 404) return null;
      if (!res.ok) throw new Error(`Storage HEAD ${key}: ${res.status}`);
      return { size: Number(res.headers.get("content-length") ?? 0) };
    },
    async get(key) {
      const res = await client.fetch(objectUrl(key), { method: "GET" });
      if (res.status === 404) return null;
      if (!res.ok) throw new Error(`Storage GET ${key}: ${res.status}`);
      return new Uint8Array(await res.arrayBuffer());
    },
    async put(key, bytes, contentType) {
      // Signed here and sent with plain fetch: AwsClient.fetch wraps the body in a Request, which streams it
      // without a Content-Length, and the bucket refuses that with 411.
      const signer = new AwsV4Signer({
        method: "PUT",
        url: objectUrl(key),
        headers: { "content-type": contentType, "content-length": String(bytes.byteLength) },
        body: bytes as BodyInit,
        accessKeyId: cfg.accessKeyId,
        secretAccessKey: cfg.secretAccessKey,
        service: "s3",
        region: cfg.region,
      });
      const signed = await signer.sign();
      const res = await fetch(signed.url, { method: "PUT", headers: signed.headers, body: bytes as BodyInit });
      if (!res.ok) throw new Error(`Storage PUT ${key}: ${res.status}`);
    },
    async delete(key) {
      const res = await client.fetch(objectUrl(key), { method: "DELETE" });
      if (!res.ok && res.status !== 404) throw new Error(`Storage DELETE ${key}: ${res.status}`);
    },
  };
}

/* ---------- Local filesystem driver (development) ---------- */

type LocalToken = { k: string; m: "PUT" | "GET"; s?: number; t?: string; f?: string; e: number };

function hmac(secret: string, data: string) {
  return createHmac("sha256", secret).update(data).digest("base64url");
}

export function signLocalToken(secret: string, token: LocalToken) {
  const body = Buffer.from(JSON.stringify(token)).toString("base64url");
  return `${body}.${hmac(secret, body)}`;
}

export function verifyLocalToken(secret: string, value: string): LocalToken | null {
  const [body, sig] = value.split(".");
  if (!body || !sig) return null;
  const expected = Buffer.from(hmac(secret, body));
  const given = Buffer.from(sig);
  if (expected.length !== given.length || !timingSafeEqual(expected, given)) return null;
  try {
    const token = JSON.parse(Buffer.from(body, "base64url").toString("utf8")) as LocalToken;
    if (typeof token.e !== "number" || token.e < Date.now()) return null;
    assertSafeKey(token.k);
    return token;
  } catch {
    return null;
  }
}

export function fileStorage(dir: string, secret: string): Storage {
  const root = path.resolve(dir);
  const file = (key: string) => {
    assertSafeKey(key);
    return path.join(root, ...key.split("/"));
  };
  return {
    driver: "local",
    async presignPut(key, f, expiresInSec = PUT_URL_TTL) {
      const token = signLocalToken(secret, { k: key, m: "PUT", s: f.size, t: f.contentType, e: Date.now() + expiresInSec * 1000 });
      return { url: `/uploads/local?token=${token}`, headers: { "content-type": f.contentType } };
    },
    async presignGet(key, filename, expiresInSec = GET_URL_TTL) {
      const token = signLocalToken(secret, { k: key, m: "GET", f: filename, e: Date.now() + expiresInSec * 1000 });
      return `/uploads/local?token=${token}`;
    },
    async head(key) {
      try {
        return { size: (await stat(file(key))).size };
      } catch {
        return null;
      }
    },
    async get(key) {
      try {
        return new Uint8Array(await readFile(file(key)));
      } catch {
        return null;
      }
    },
    async put(key, bytes) {
      await writeLocalFile(dir, key, bytes);
    },
    async delete(key) {
      await rm(file(key), { force: true });
    },
  };
}

/** Writes a file for the local driver's upload route. */
export async function writeLocalFile(dir: string, key: string, bytes: Uint8Array) {
  assertSafeKey(key);
  const target = path.join(path.resolve(dir), ...key.split("/"));
  await mkdir(path.dirname(target), { recursive: true });
  await writeFile(target, bytes);
}

export { contentDisposition };

let override: Storage | null = null;

/** Tests swap in their own storage. */
export function setStorage(storage: Storage | null) {
  override = storage;
}

export function getStorage(): Storage {
  if (override) return override;
  if (env.storage.driver() === "local") {
    if (env.isProd()) throw new Error("The local storage driver is for development only. Set the S3_* variables.");
    return fileStorage(env.storage.localDir(), env.authSecret());
  }
  return s3Storage({
    endpoint: env.storage.endpoint(),
    region: env.storage.region(),
    bucket: env.storage.bucket(),
    accessKeyId: env.storage.accessKeyId(),
    secretAccessKey: env.storage.secretAccessKey(),
  });
}
