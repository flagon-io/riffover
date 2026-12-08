import { mkdtemp, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { eq } from "drizzle-orm";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { GET as entry } from "@/app/explore/[id]/entry/route";
import { POST as finalize } from "@/app/uploads/[id]/finalize/route";
import { GET as localGet, PUT as localPut } from "@/app/uploads/local/route";
import { POST as start } from "@/app/uploads/route";
import { sha256Hex } from "@/lib/explore/validate";
import type { SourceSong } from "@/lib/explore/source-song";
import { getDb } from "@/lib/server/db";
import { submission } from "@/lib/server/db/schema";
import { makeMidi, makeOgg, text } from "@riffover/source/tests/fixtures";
import { type Jar, request, signUp } from "./helpers";

let dir: string;
beforeAll(async () => {
  dir = await mkdtemp(path.join(os.tmpdir(), "riffover-entry-"));
  process.env.STORAGE_LOCAL_DIR = dir;
});
afterAll(async () => {
  await rm(dir, { recursive: true, force: true });
});

const params = <T>(p: T) => ({ params: Promise.resolve(p) });
const chart = makeMidi();
const song = makeOgg({ seconds: 4 });
const license = text("Creative Commons Attribution-ShareAlike 4.0\n");

async function upload(jar: Jar, files: { role: string; name: string; bytes: Uint8Array }[]) {
  const body = {
    title: "Open Song",
    artist: "Free Band",
    chartAuthor: "charter",
    license: files.some((f) => f.role === "song") ? "cc-by-sa-4.0" : "chart-only",
    credit: "\"Open Song\" by Free Band, CC BY-SA 4.0.",
    rightsConfirmed: true,
    licenseConfirmed: true,
    infringementAcknowledged: true,
    chartOrigin: "authored",
    audioRightsConfirmed: true,
    files: files.map((f) => ({ role: f.role, name: f.name, size: f.bytes.length })),
  };
  const res = await start(request("/uploads", { body, jar }));
  expect(res.status).toBe(201);
  const started = (await res.json()) as { id: string; uploads: { role: string; url: string; headers: Record<string, string> }[] };
  for (const u of started.uploads) {
    const f = files.find((x) => x.role === u.role)!;
    const put = await localPut(new Request(new URL(u.url, "http://localhost:3100"), { method: "PUT", headers: u.headers, body: f.bytes as BodyInit }));
    expect(put.status).toBe(200);
  }
  const fin = await finalize(request(`/uploads/${started.id}/finalize`, { method: "POST", jar }), params({ id: started.id }));
  expect(fin.status).toBe(200);
  return started.id;
}

const setStatus = async (id: string, status: "approved" | "rejected" | "pending") => {
  const db = await getDb();
  await db.update(submission).set({ status }).where(eq(submission.id, id));
};

const get = (id: string) => entry(new Request(`http://localhost:3100/explore/${id}/entry`), params({ id }));

describe("community entry route", () => {
  it("answers an approved upload as a source-protocol Song with working signed URLs", async () => {
    const { jar } = await signUp("entry-1");
    const id = await upload(jar, [
      { role: "chart", name: "notes.mid", bytes: chart },
      { role: "song", name: "song.ogg", bytes: song },
      { role: "license", name: "license.txt", bytes: license },
    ]);

    expect((await get(id)).status).toBe(404); // pending: never exposed
    await setStatus(id, "approved");

    const res = await get(id);
    expect(res.status).toBe(200);
    expect(res.headers.get("cache-control")).toContain("no-store");
    const body = (await res.json()) as SourceSong;
    expect(body).toMatchObject({ id, title: "Open Song", artist: "Free Band", charter: "charter", durationSec: 4 });
    expect(body.license).toMatchObject({ id: "CC-BY-SA-4.0", url: "https://creativecommons.org/licenses/by-sa/4.0/", credit: "\"Open Song\" by Free Band, CC BY-SA 4.0." });
    expect(body.recording).toBe(`http://localhost:3100/explore/${id}`);
    const chartFile = body.files.find((f) => f.role === "chart")!;
    expect(chartFile).toMatchObject({ format: "mid", size: chart.length, sha256: sha256Hex(chart) });
    expect(body.files.find((f) => f.role === "song")).toMatchObject({ format: "ogg", size: song.length, sha256: sha256Hex(song) });

    // The URL is absolute and downloads the exact bytes.
    expect(chartFile.url).toMatch(/^http:\/\/localhost:3100\/uploads\/local\?token=/);
    const dl = await localGet(new Request(chartFile.url));
    expect(dl.status).toBe(200);
    expect(sha256Hex(new Uint8Array(await dl.arrayBuffer()))).toBe(sha256Hex(chart));

    await setStatus(id, "rejected");
    expect((await get(id)).status).toBe(404);
  });

  it("is a 404 for chart-only uploads, unknown ids and junk", async () => {
    const { jar } = await signUp("entry-2");
    const id = await upload(jar, [{ role: "chart", name: "notes.mid", bytes: chart }]);
    await setStatus(id, "approved");
    expect((await get(id)).status).toBe(404);
    expect((await get("00000000-0000-4000-8000-000000000000")).status).toBe(404);
    expect((await get("not-a-uuid")).status).toBe(404);
    expect((await get("../../etc")).status).toBe(404);
  });
});
