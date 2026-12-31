import { mkdtemp, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { eq } from "drizzle-orm";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { POST as review } from "@/app/admin/submissions/[id]/review/route";
import { GET as download } from "@/app/explore/[id]/files/[role]/route";
import { POST as finalize } from "@/app/uploads/[id]/finalize/route";
import { GET as localGet, PUT as localPut } from "@/app/uploads/local/route";
import { POST as start } from "@/app/uploads/route";
import { sha256Hex } from "@/lib/explore/validate";
import { getDb } from "@/lib/server/db";
import { submission, submissionFile, user } from "@/lib/server/db/schema";
import { getStorage } from "@/lib/server/storage";
import { listApproved, listPending } from "@/lib/server/submissions";
import { makeDotChart, makeMidi, makeOgg, makeSng, makeSongIni, makeZip, songFolder, text } from "@riffover/source/tests/fixtures";
import { authCall, Jar, request, sentEmails, signUp, totp } from "./helpers";

let dir: string;
beforeAll(async () => {
  dir = await mkdtemp(path.join(os.tmpdir(), "riffover-storage-"));
  process.env.STORAGE_LOCAL_DIR = dir;
});
afterAll(async () => {
  await rm(dir, { recursive: true, force: true });
});

const params = <T>(p: T) => ({ params: Promise.resolve(p) });

const chart = makeMidi();
const song = makeOgg({ seconds: 4 });
const license = text("MIT License\n\nPermission is hereby granted…\n");

function uploadBody(files: { role: string; name: string; bytes: Uint8Array }[], extra: Record<string, unknown> = {}) {
  return {
    title: "Feelings",
    artist: "Sectoid",
    chartAuthor: "tester",
    license: "mit",
    credit: "\"Feelings\" by Sectoid. MIT License.",
    sourceUrl: "https://example.com/music/feelings",
    rightsConfirmed: true,
    licenseConfirmed: true,
    infringementAcknowledged: true,
    chartOrigin: "authored",
    audioRightsConfirmed: true,
    files: files.map((f) => ({ role: f.role, name: f.name, size: f.bytes.length })),
    ...extra,
  };
}

/** Starts an upload, PUTs each file to its presigned URL like the browser does, and finalizes it. */
async function uploadPackage(jar: Jar, files: { role: string; name: string; bytes: Uint8Array }[], extra: Record<string, unknown> = {}) {
  const res = await start(request("/uploads", { body: uploadBody(files, extra), jar }));
  expect(res.status).toBe(201);
  const started = (await res.json()) as { id: string; uploads: { role: string; url: string; headers: Record<string, string> }[] };
  for (const u of started.uploads) {
    const file = files.find((f) => f.role === u.role)!;
    const put = await localPut(new Request(new URL(u.url, "http://localhost:3100"), { method: "PUT", headers: u.headers, body: file.bytes as BodyInit }));
    expect(put.status).toBe(200);
  }
  const fin = await finalize(request(`/uploads/${started.id}/finalize`, { method: "POST", jar }), params({ id: started.id }));
  return { id: started.id, res: fin };
}

describe("accounts", () => {
  it("signs up with a username, verifies the email and gets a session", async () => {
    const { jar } = await signUp("alice-1");
    const res = await authCall("/get-session", undefined, jar);
    const body = (await res.json()) as { user: { username: string; emailVerified: boolean; role: string } };
    expect(body.user.username).toBe("alice-1");
    expect(body.user.emailVerified).toBe(true);
    expect(body.user.role).toBe("user");
    expect(sentEmails.some((m) => m.to === "alice-1@example.com" && /verify-email/.test(m.text))).toBe(true);
  });

  it("refuses reserved usernames", async () => {
    const res = await authCall("/sign-up/email", { email: "x@example.com", password: "correct horse battery", name: "admin", username: "admin", country: "US" });
    expect(res.ok).toBe(false);
  });

  it("can't set its own role at sign-up", async () => {
    const res = await authCall("/sign-up/email", { email: "sneaky@example.com", password: "correct horse battery", name: "sneaky", username: "sneaky", country: "US", role: "admin" });
    // Either refused outright, or the field is ignored.
    if (res.ok) {
      const db = await getDb();
      const [row] = await db.select().from(user).where(eq(user.email, "sneaky@example.com"));
      expect(row.role).toBe("user");
    } else {
      expect(res.status).toBe(400);
    }
  });

  it("enforces the password rule", async () => {
    const tryPassword = (password: string, n: number) =>
      authCall("/sign-up/email", { email: `pw${n}@example.com`, password, name: `pw${n}`, username: `pw${n}`, country: "US" });
    expect((await tryPassword("abcdefg1", 1)).status).toBe(200); // 8 with a number and a lowercase letter
    expect((await tryPassword("ABCDEFGHIJKLMNO", 2)).status).toBe(200); // 15 of anything
    expect((await tryPassword("abcdefgh", 3)).status).toBe(400); // no number
    expect((await tryPassword("ABCDEFG1", 4)).status).toBe(400); // no lowercase
    expect((await tryPassword("abc1", 5)).status).toBe(400); // too short
  });

  it("enforces the username rule, case-insensitively unique", async () => {
    const tryName = (username: string, n: number) =>
      authCall("/sign-up/email", { email: `u${n}@example.com`, password: "correct horse battery", name: username, username, country: "US" });
    expect((await tryName("Mixed-Case-1", 1)).status).toBe(200);
    expect((await tryName("mixed-case-1", 2)).status).toBe(400); // taken, ignoring case
    expect((await tryName("double--hyphen", 3)).status).toBe(400);
    expect((await tryName("-leading", 4)).status).toBe(400);
    expect((await tryName("trailing-", 5)).status).toBe(400);
    expect((await tryName("under_score", 6)).status).toBe(400);
    expect((await tryName("a".repeat(40), 7)).status).toBe(400);
    const free = await authCall("/is-username-available", { username: "MIXED-CASE-1" });
    expect(((await free.json()) as { available: boolean }).available).toBe(false);
    const other = await authCall("/is-username-available", { username: "nobody-has-this" });
    expect(((await other.json()) as { available: boolean }).available).toBe(true);
  });

  it("requires a country and stores the email preference with a timestamp", async () => {
    const none = await authCall("/sign-up/email", { email: "c1@example.com", password: "correct horse battery", name: "c1", username: "c1" });
    expect(none.status).toBe(400);
    const bad = await authCall("/sign-up/email", { email: "c2@example.com", password: "correct horse battery", name: "c2", username: "c2", country: "XX" });
    expect(bad.status).toBe(400);
    const ok = await authCall("/sign-up/email", { email: "c3@example.com", password: "correct horse battery", name: "c3", username: "c3", country: "DE", marketingOptIn: true });
    expect(ok.status).toBe(200);
    const quiet = await authCall("/sign-up/email", { email: "c4@example.com", password: "correct horse battery", name: "c4", username: "c4", country: "FR" });
    expect(quiet.status).toBe(200);
    const db = await getDb();
    const [c3] = await db.select().from(user).where(eq(user.email, "c3@example.com"));
    expect(c3).toMatchObject({ country: "DE", marketingOptIn: true });
    expect(c3.marketingOptInAt).toBeInstanceOf(Date);
    const [c4] = await db.select().from(user).where(eq(user.email, "c4@example.com"));
    expect(c4).toMatchObject({ country: "FR", marketingOptIn: false, marketingOptInAt: null });
  });

  it("turns on two-factor auth and then requires a code to sign in", async () => {
    const { jar, password } = await signUp("totp-user");
    const enable = await authCall("/two-factor/enable", { password }, jar);
    expect(enable.status).toBe(200);
    const { totpURI, backupCodes } = (await enable.json()) as { totpURI: string; backupCodes: string[] };
    expect(backupCodes.length).toBeGreaterThan(0);
    const verify = await authCall("/two-factor/verify-totp", { code: totp(totpURI) }, jar);
    expect(verify.status).toBe(200);

    const fresh = new Jar();
    const signIn = await authCall("/sign-in/username", { username: "totp-user", password }, fresh);
    expect(((await signIn.json()) as { twoFactorRedirect?: boolean }).twoFactorRedirect).toBe(true);
    const noSession = (await (await authCall("/get-session", undefined, fresh)).json()) as unknown;
    expect(noSession).toBeNull();

    const wrong = await authCall("/two-factor/verify-totp", { code: "000000" }, fresh);
    expect(wrong.ok).toBe(false);
    const backup = await authCall("/two-factor/verify-backup-code", { code: backupCodes[0] }, fresh);
    expect(backup.status).toBe(200);
    const session = (await (await authCall("/get-session", undefined, fresh)).json()) as { user: { username: string } };
    expect(session.user.username).toBe("totp-user");
  });
});

describe("uploads", () => {
  it("needs a signed-in user", async () => {
    const res = await start(request("/uploads", { body: uploadBody([{ role: "chart", name: "notes.mid", bytes: chart }]) }));
    expect(res.status).toBe(401);
    const fin = await finalize(request("/uploads/x/finalize", { method: "POST" }), params({ id: "x" }));
    expect(fin.status).toBe(401);
  });

  it("refuses cross-site requests", async () => {
    const { jar } = await signUp("bob-cs");
    const res = await start(request("/uploads", { body: uploadBody([{ role: "chart", name: "notes.mid", bytes: chart }]), jar, origin: "https://evil.example" }));
    expect(res.status).toBe(403);
  });

  it("answers 422 with field errors for a bad package", async () => {
    const { jar } = await signUp("carol-bad");
    const res = await start(request("/uploads", { body: uploadBody([{ role: "song", name: "song.ogg", bytes: song }], { license: "chart-only", audioRightsConfirmed: false }), jar }));
    expect(res.status).toBe(422);
    const body = (await res.json()) as { message: string; errors: Record<string, string[]> };
    expect(Object.keys(body.errors)).toEqual(expect.arrayContaining(["files", "license", "audioRightsConfirmed"]));
  });

  it("checks every file and holds the package for review", async () => {
    const { jar } = await signUp("dave-ok");
    const { id, res } = await uploadPackage(jar, [
      { role: "chart", name: "notes.mid", bytes: chart },
      { role: "song", name: "song.ogg", bytes: song },
      { role: "license", name: "LICENSE.txt", bytes: license },
    ]);
    expect(res.status).toBe(200);
    const body = (await res.json()) as { status: string; files: { role: string; sha256: string }[] };
    expect(body.status).toBe("pending");
    expect(body.files.find((f) => f.role === "song")?.sha256).toBe(sha256Hex(song));
    expect((await listPending()).some((l) => l.id === id && l.durationSec === 4)).toBe(true);
    expect((await listApproved()).some((l) => l.id === id)).toBe(false);

    // Pending files are private: not for visitors, fine for the uploader.
    expect((await download(request(`/explore/${id}/files/song`, { origin: null }), params({ id, role: "song" }))).status).toBe(404);
    const own = await download(request(`/explore/${id}/files/song`, { jar, origin: null }), params({ id, role: "song" }));
    expect(own.status).toBe(302);
    const fetched = await localGet(new Request(new URL(own.headers.get("location")!, "http://localhost:3100")));
    expect(new Uint8Array(await fetched.arrayBuffer())).toEqual(song);

    // It can't be finalized twice, or by someone else.
    expect((await finalize(request(`/uploads/${id}/finalize`, { method: "POST", jar }), params({ id }))).status).toBe(409);
    const other = await signUp("eve-other");
    expect((await finalize(request(`/uploads/${id}/finalize`, { method: "POST", jar: other.jar }), params({ id }))).status).toBe(404);
  });

  it("deletes an account's uploads, files included, with the account", async () => {
    const { jar, password } = await signUp("gone-soon");
    const { id, res } = await uploadPackage(jar, [
      { role: "chart", name: "notes.mid", bytes: chart },
      { role: "song", name: "song.ogg", bytes: song },
      { role: "license", name: "LICENSE.txt", bytes: license },
    ]);
    expect(res.status).toBe(200);
    const db = await getDb();
    const keys = (await db.select({ key: submissionFile.storageKey }).from(submissionFile).where(eq(submissionFile.submissionId, id))).map((f) => f.key);
    expect(keys).toHaveLength(3);
    for (const k of keys) expect(await getStorage().get(k)).not.toBeNull();
    expect((await authCall("/delete-user", { password }, jar)).status).toBe(200);
    for (const k of keys) expect(await getStorage().get(k)).toBeNull();
    expect(await db.select().from(submission).where(eq(submission.id, id))).toHaveLength(0);
  });

  it("rejects audio that isn't Ogg Vorbis and deletes the upload", async () => {
    const { jar } = await signUp("frank-opus");
    const { id, res } = await uploadPackage(jar, [
      { role: "chart", name: "notes.mid", bytes: chart },
      { role: "song", name: "song.ogg", bytes: makeOgg({ codec: "opus" }) },
      { role: "license", name: "license.txt", bytes: license },
    ]);
    expect(res.status).toBe(422);
    const body = (await res.json()) as { errors: Record<string, string[]> };
    expect(body.errors["files.song"][0]).toMatch(/Vorbis/);
    const db = await getDb();
    expect(await db.select().from(submission).where(eq(submission.id, id))).toHaveLength(0);
  });

  it("takes a notes.chart with its song.ini, stored under the community names", async () => {
    const { jar } = await signUp("kim-chart");
    const { id, res } = await uploadPackage(jar, [{ role: "chart", name: "My Chart.chart", bytes: makeDotChart() }, { role: "ini", name: "song.ini", bytes: makeSongIni() }], { license: "chart-only", audioRightsConfirmed: false });
    expect(res.status).toBe(200);
    const l = (await listPending()).find((x) => x.id === id)!;
    expect(l.files.map((f) => [f.role, f.format])).toEqual([["chart", "chart"], ["ini", "ini"]]);
    // Chart only: the length comes from song.ini.
    expect(l.durationSec).toBe(184);
    const own = await download(request(`/explore/${id}/files/chart`, { jar, origin: null }), params({ id, role: "chart" }));
    // The download keeps the community name.
    const token = new URL(own.headers.get("location")!, "http://localhost").searchParams.get("token")!;
    expect(Buffer.from(token.split(".")[0], "base64url").toString()).toContain('"f":"notes.chart"');
  });

  it("takes a chart-only .sng, and a zipped song folder with audio under the audio rules", async () => {
    const { jar } = await signUp("lee-pkg");
    const sng = makeSng([["name", "Feelings"], ["artist", "Sectoid"]], [{ name: "notes.mid", data: makeMidi() }]);
    const chartOnly = await uploadPackage(jar, [{ role: "package", name: "Feelings.sng", bytes: sng }], { license: "chart-only", audioRightsConfirmed: false });
    expect(chartOnly.res.status).toBe(200);

    const zip = makeZip(songFolder({ audio: true }).map((f) => ({ path: `Feelings/${f.name}`, data: f.data, deflate: true })));
    const withAudio = await uploadPackage(jar, [{ role: "package", name: "Feelings.zip", bytes: zip }], { packageHasAudio: true });
    expect(withAudio.res.status).toBe(200);
    expect((await listPending()).find((x) => x.id === withAudio.id)?.durationSec).toBe(184);
  });

  it("finds audio in a package even when the form said there was none, and holds it to the audio rules", async () => {
    const { jar } = await signUp("max-sneaky");
    const zip = makeZip(songFolder({ audio: true }).map((f) => ({ path: f.name, data: f.data })));
    const { id, res } = await uploadPackage(jar, [{ role: "package", name: "song.zip", bytes: zip }], { license: "chart-only", audioRightsConfirmed: false, packageHasAudio: false });
    expect(res.status).toBe(422);
    const body = (await res.json()) as { errors: Record<string, string[]> };
    expect(Object.keys(body.errors)).toEqual(expect.arrayContaining(["license", "audioRightsConfirmed"]));
    const db = await getDb();
    expect(await db.select().from(submission).where(eq(submission.id, id))).toHaveLength(0);
  });

  it("needs a license file with a package's audio, inside the package or next to it", async () => {
    const { jar } = await signUp("ola-nolicense");
    const zip = makeZip(songFolder({ audio: true }).filter((f) => f.name !== "license.txt").map((f) => ({ path: f.name, data: f.data })));
    const missing = await uploadPackage(jar, [{ role: "package", name: "song.zip", bytes: zip }], { packageHasAudio: true });
    expect(missing.res.status).toBe(422);
    expect(((await missing.res.json()) as { errors: Record<string, string[]> }).errors.files[0]).toMatch(/license file/);
    const beside = await uploadPackage(jar, [{ role: "package", name: "song.zip", bytes: zip }, { role: "license", name: "license.txt", bytes: license }], { packageHasAudio: true });
    expect(beside.res.status).toBe(200);
  });

  it("rejects a zip with a program in it", async () => {
    const { jar } = await signUp("ned-exe");
    const zip = makeZip([{ path: "notes.mid", data: makeMidi() }, { path: "setup.exe", data: text("MZ") }]);
    const { res } = await uploadPackage(jar, [{ role: "package", name: "song.zip", bytes: zip }], { license: "chart-only", audioRightsConfirmed: false });
    expect(res.status).toBe(422);
    expect(((await res.json()) as { errors: Record<string, string[]> }).errors["files.package"][0]).toMatch(/program/);
  });

  it("refuses a file whose size doesn't match its upload link", async () => {
    const { jar } = await signUp("gina-size");
    const res = await start(request("/uploads", { body: uploadBody([{ role: "chart", name: "notes.mid", bytes: chart }], { license: "chart-only" }), jar }));
    const { uploads } = (await res.json()) as { uploads: { url: string; headers: Record<string, string> }[] };
    const put = await localPut(new Request(new URL(uploads[0].url, "http://localhost:3100"), { method: "PUT", headers: uploads[0].headers, body: new Uint8Array(chart.length + 10) as BodyInit }));
    expect(put.status).toBe(403);
  });
});

describe("review", () => {
  it("is for admins with two-factor auth only, and approval makes a package public", async () => {
    const uploader = await signUp("henry-up");
    const { id } = await uploadPackage(uploader.jar, [{ role: "chart", name: "notes.mid", bytes: chart }]);

    const anon = await review(request(`/admin/submissions/${id}/review`, { body: { action: "approve" } }), params({ id }));
    expect(anon.status).toBe(401);
    const asUser = await review(request(`/admin/submissions/${id}/review`, { body: { action: "approve" }, jar: uploader.jar }), params({ id }));
    expect(asUser.status).toBe(403);

    const admin = await signUp("ivy-admin");
    const db = await getDb();
    await db.update(user).set({ role: "admin" }).where(eq(user.username, "ivy-admin"));
    const no2fa = await review(request(`/admin/submissions/${id}/review`, { body: { action: "approve" }, jar: admin.jar }), params({ id }));
    expect(no2fa.status).toBe(403);
    expect(((await no2fa.json()) as { message: string }).message).toMatch(/two-factor/);

    const enable = await authCall("/two-factor/enable", { password: admin.password }, admin.jar);
    const { totpURI } = (await enable.json()) as { totpURI: string };
    expect((await authCall("/two-factor/verify-totp", { code: totp(totpURI) }, admin.jar)).status).toBe(200);

    const noReason = await review(request(`/admin/submissions/${id}/review`, { body: { action: "reject" }, jar: admin.jar }), params({ id }));
    expect(noReason.status).toBe(422);

    const ok = await review(request(`/admin/submissions/${id}/review`, { body: { action: "approve" }, jar: admin.jar }), params({ id }));
    expect(ok.status).toBe(200);
    expect((await listApproved()).find((l) => l.id === id)?.uploader).toBe("henry-up");
    expect((await download(request(`/explore/${id}/files/chart`, { origin: null }), params({ id, role: "chart" }))).status).toBe(302);

    const rejected = await review(request(`/admin/submissions/${id}/review`, { body: { action: "reject", reason: "Credit line is missing the year." }, jar: admin.jar }), params({ id }));
    expect(rejected.status).toBe(200);
    expect((await listApproved()).some((l) => l.id === id)).toBe(false);
  });
});
