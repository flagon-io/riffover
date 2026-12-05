import { createHash, randomUUID } from "node:crypto";
import path from "node:path";
import { eq } from "drizzle-orm";
import sharp from "sharp";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { fileStorage, setStorage } from "@/lib/server/storage";
import { request, signUp } from "./helpers";

/*
 * Avatars: the image pipeline (re-encoded, metadata gone, only real PNG/JPEG/WebP, size limits), uploads, the
 * public file route, reports, and the Gravatar proxy (asked from the server only, cached, 404 → letter tile,
 * and never the email's hash in anything we serve).
 */

setStorage(fileStorage(path.join(import.meta.dirname, "..", ".data", `test-storage-${randomUUID()}`), "test-secret"));

const avatars = await import("@/lib/server/avatars");
const { processAvatar, AVATAR_MAX_BYTES, AvatarError, refreshGravatar, setGravatarFetch, setUseGravatar, reportAvatar, avatarReportQueue, resolveAvatarReports } = avatars;
const { POST: uploadRoute, DELETE: removeRoute } = await import("@/app/settings/profile/avatar/route");
const { GET: fileRoute } = await import("@/app/avatars/[id]/[size]/route");
const { findProfile } = await import("@/lib/server/profiles");
const { getDb } = await import("@/lib/server/db");
const { user } = await import("@/lib/server/db/schema");

/** A photo-like JPEG carrying EXIF (camera, GPS) and an ICC profile, upright via the orientation tag. */
async function jpegWithMetadata(width = 400, height = 300) {
  return new Uint8Array(
    await sharp({ create: { width, height, channels: 3, background: "#3366cc" } })
      .jpeg()
      .withExif({ IFD0: { Make: "SecretCam", Model: "Leaky 9000", Copyright: "private-person" }, IFD3: { GPSLatitudeRef: "N", GPSLatitude: "51/1 30/1 0/1" } })
      .withIccProfile("p3")
      .toBuffer(),
  );
}

/** Left half red, right half blue. */
async function twoTone() {
  const red = await sharp({ create: { width: 100, height: 100, channels: 3, background: "#ff0000" } }).png().toBuffer();
  return new Uint8Array(
    await sharp({ create: { width: 200, height: 100, channels: 3, background: "#0000ff" } })
      .composite([{ input: red, left: 0, top: 0 }])
      .png()
      .toBuffer(),
  );
}

async function userRow(username: string) {
  const db = await getDb();
  const [u] = await db.select().from(user).where(eq(user.username, username));
  return u;
}

const sha256 = (s: string) => createHash("sha256").update(s).digest("hex");
const md5 = (s: string) => createHash("md5").update(s).digest("hex");

describe("image pipeline", () => {
  it("re-encodes to WebP at 512, 128 and 48 with every bit of metadata gone", async () => {
    const input = await jpegWithMetadata();
    const before = await sharp(input).metadata();
    expect(before.exif).toBeDefined();
    expect(before.icc).toBeDefined();
    const p = await processAvatar(input);
    expect(p.id).toMatch(/^[0-9a-f]{32}$/);
    for (const size of [512, 128, 48] as const) {
      const bytes = p.files.get(size)!;
      const m = await sharp(bytes).metadata();
      expect(m.format).toBe("webp");
      expect([m.width, m.height]).toEqual([size, size]);
      expect(m.exif).toBeUndefined();
      expect(m.icc).toBeUndefined();
      expect(m.xmp).toBeUndefined();
      const text = Buffer.from(bytes).toString("latin1");
      for (const leak of ["SecretCam", "Leaky", "private-person", "Exif", "GPS"]) expect(text).not.toContain(leak);
    }
  });

  it("crops where the player put the square", async () => {
    const left = await processAvatar(await twoTone(), { x: 0, y: 0, size: 1 });
    const right = await processAvatar(await twoTone(), { x: 0.5, y: 0, size: 1 });
    const pixel = async (b: Uint8Array) => [...(await sharp(b).raw().toBuffer()).subarray(0, 3)];
    const [r1, , b1] = await pixel(left.files.get(48)!);
    const [r2, , b2] = await pixel(right.files.get(48)!);
    expect(r1).toBeGreaterThan(200);
    expect(b1).toBeLessThan(60);
    expect(b2).toBeGreaterThan(200);
    expect(r2).toBeLessThan(60);
  });

  it("refuses what isn't a PNG, JPEG or WebP image", async () => {
    const notImages = [
      new TextEncoder().encode("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>"),
      new TextEncoder().encode("GIF89a but not really"),
      new Uint8Array(await sharp({ create: { width: 8, height: 8, channels: 3, background: "#000" } }).gif().toBuffer()),
      new Uint8Array([0xff, 0xd8, 0xff, 0xe0, 1, 2, 3, 4, 5]), // a JPEG header and nothing else
      new Uint8Array(0),
    ];
    for (const bytes of notImages) await expect(processAvatar(bytes)).rejects.toBeInstanceOf(AvatarError);
  });

  it("refuses files over 5 MB", async () => {
    const big = new Uint8Array(AVATAR_MAX_BYTES + 1);
    big.set(await jpegWithMetadata(16, 16));
    await expect(processAvatar(big)).rejects.toThrow(/5 MB/);
  });
});

describe("uploads and the file route", () => {
  let jar: Awaited<ReturnType<typeof signUp>>["jar"];
  beforeAll(async () => {
    ({ jar } = await signUp("picasso"));
    setGravatarFetch(async () => new Response(null, { status: 404 }));
  });
  afterAll(() => setGravatarFetch(null));

  function upload(bytes: Uint8Array, fields: Record<string, string> = {}, origin?: string | null) {
    const form = new FormData();
    form.set("file", new File([bytes as BlobPart], "me.jpg", { type: "image/jpeg" }));
    for (const [k, v] of Object.entries(fields)) form.set(k, v);
    const headers: Record<string, string> = { cookie: jar.header() };
    if (origin !== null) headers.origin = origin ?? "http://localhost:3100";
    return uploadRoute(new Request("http://localhost:3100/settings/profile/avatar", { method: "POST", headers, body: form }));
  }

  it("saves an upload, shows it everywhere as /avatars/<id>, and serves it with a year-long cache", async () => {
    const res = await upload(await jpegWithMetadata(), { x: "0.1", y: "0", size: "0.8" });
    expect(res.status).toBe(200);
    const { image } = (await res.json()) as { image: string };
    expect(image).toMatch(/^\/avatars\/[0-9a-f]{32}$/);
    const found = await findProfile("picasso");
    expect(found.kind === "found" && found.profile.avatarUrl).toBe(image);
    const id = image.split("/")[2];
    const file = await fileRoute(new Request(`http://localhost:3100${image}/128`), { params: Promise.resolve({ id, size: "128" }) });
    expect(file.status).toBe(200);
    expect(file.headers.get("content-type")).toBe("image/webp");
    expect(file.headers.get("cache-control")).toContain("immutable");
    expect((await sharp(new Uint8Array(await file.arrayBuffer())).metadata()).width).toBe(128);
    const odd = await fileRoute(new Request("http://localhost:3100/x"), { params: Promise.resolve({ id: "../secrets", size: "128" }) });
    expect(odd.status).toBe(404);
    const badSize = await fileRoute(new Request("http://localhost:3100/x"), { params: Promise.resolve({ id, size: "1024" }) });
    expect(badSize.status).toBe(404);
  });

  it("refuses non-images, cross-site posts and signed-out callers", async () => {
    const bad = await upload(new TextEncoder().encode("not an image at all"));
    expect(bad.status).toBe(422);
    const cross = await upload(await jpegWithMetadata(), {}, "https://evil.example.com");
    expect(cross.status).toBe(403);
    const form = new FormData();
    form.set("file", new File([await jpegWithMetadata()], "me.jpg"));
    const anon = await uploadRoute(new Request("http://localhost:3100/settings/profile/avatar", { method: "POST", headers: { origin: "http://localhost:3100" }, body: form }));
    expect(anon.status).toBe(401);
  });

  it("removes an upload back to the letter tile", async () => {
    const res = await removeRoute(request("/settings/profile/avatar", { method: "DELETE", jar }));
    expect(res.status).toBe(200);
    expect(((await res.json()) as { image: string | null }).image).toBeNull();
    expect((await userRow("picasso")).avatarId).toBeNull();
  });

  it("won't take an image address from Better Auth's update-user", async () => {
    const { authCall } = await import("./helpers");
    const res = await authCall("/update-user", { image: "https://tracker.example.com/pixel.png" }, jar);
    expect(res.status).toBe(400);
    expect((await userRow("picasso")).image).toBeNull();
  });
});

describe("Gravatar", () => {
  const calls: string[] = [];
  let respond: () => Promise<Response> = async () => new Response(null, { status: 404 });
  beforeAll(() => setGravatarFetch(async (url) => (calls.push(url), respond())));
  afterAll(() => setGravatarFetch(null));

  it("asks from the server with d=404, keeps its own copy, and never shows the email's hash", async () => {
    const { email } = await signUp("gravatarfan");
    const png = await sharp({ create: { width: 80, height: 80, channels: 3, background: "#22aa55" } }).png().toBuffer();
    respond = async () => new Response(new Uint8Array(png), { status: 200, headers: { "content-type": "image/png" } });
    const id = (await userRow("gravatarfan")).id;
    await refreshGravatar(id, { force: true });
    expect(calls.at(-1)).toBe(`https://gravatar.com/avatar/${sha256(email)}?s=512&d=404`);
    const u = await userRow("gravatarfan");
    expect(u.image).toMatch(/^\/avatars\/[0-9a-f]{32}$/);
    // Nothing public carries a hash of the email: not the avatar path, not the profile, not the API.
    const found = await findProfile("gravatarfan");
    const { profileJson, avatarJson } = await import("@/lib/server/players-api");
    const url = (p = "") => `http://localhost:3100/api${p}`;
    const publicText = JSON.stringify(found) + JSON.stringify(found.kind === "found" ? profileJson(found.profile, null, url, "http://localhost:3100") : null);
    for (const h of [sha256(email), md5(email), sha256(email).slice(0, 16), md5(email).slice(0, 16)]) expect(publicText).not.toContain(h);
    expect(avatarJson(u.image, url)).toBe(`http://localhost:3100${u.image}/512`);
  });

  it("asks again only after a week", async () => {
    const id = (await userRow("gravatarfan")).id;
    const before = calls.length;
    await refreshGravatar(id);
    await refreshGravatar(id);
    expect(calls.length).toBe(before);
  });

  it("falls back to the letter tile when Gravatar has nothing (404)", async () => {
    respond = async () => new Response(null, { status: 404 });
    const id = (await userRow("gravatarfan")).id;
    await refreshGravatar(id, { force: true });
    const u = await userRow("gravatarfan");
    expect(u.gravatarId).toBeNull();
    expect(u.image).toBeNull();
  });

  it("keeps what it had when Gravatar can't be reached", async () => {
    const png = await sharp({ create: { width: 64, height: 64, channels: 3, background: "#aa2255" } }).png().toBuffer();
    respond = async () => new Response(new Uint8Array(png), { status: 200 });
    const id = (await userRow("gravatarfan")).id;
    await refreshGravatar(id, { force: true });
    const had = (await userRow("gravatarfan")).image;
    expect(had).not.toBeNull();
    respond = async () => {
      throw new TypeError("network down");
    };
    await refreshGravatar(id, { force: true });
    expect((await userRow("gravatarfan")).image).toBe(had);
  });

  it("turning it off hides it, and stops asking", async () => {
    const id = (await userRow("gravatarfan")).id;
    await setUseGravatar(id, false);
    expect((await userRow("gravatarfan")).image).toBeNull();
    const before = calls.length;
    await refreshGravatar(id, { force: true });
    expect(calls.length).toBe(before);
  });
});

describe("reports", () => {
  it("lets a player report a picture, and an admin remove it", async () => {
    await signUp("reporter1");
    const { jar } = await signUp("edgy");
    const form = new FormData();
    form.set("file", new File([await jpegWithMetadata()], "me.jpg"));
    const up = await uploadRoute(new Request("http://localhost:3100/settings/profile/avatar", { method: "POST", headers: { origin: "http://localhost:3100", cookie: jar.header() }, body: form }));
    expect(up.status).toBe(200);
    const reporter = (await userRow("reporter1")).id;
    expect((await reportAvatar(reporter, "edgy", "Not appropriate")).ok).toBe(true);
    expect((await reportAvatar(reporter, "reporter1", "mine")).ok).toBe(false);
    const queue = await avatarReportQueue();
    const item = queue.find((q) => q.username === "edgy")!;
    expect(item.reasons.map((r) => r.reason)).toEqual(["Not appropriate"]);
    await resolveAvatarReports(item.userId, true);
    const u = await userRow("edgy");
    expect([u.image, u.avatarId, u.useGravatar]).toEqual([null, null, false]);
    expect((await avatarReportQueue()).some((q) => q.username === "edgy")).toBe(false);
  });
});
