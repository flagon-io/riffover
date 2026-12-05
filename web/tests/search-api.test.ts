import { randomUUID } from "node:crypto";
import { beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import type { Catalog } from "@/lib/discover/catalog";
import { parseCatalog } from "@/lib/discover/catalog";
import type { ProtocolSong } from "@/lib/discover/protocol";
import { trackKey } from "@/lib/discover/track-keys";

/*
 * Riffover's official source (app/api/discover/*) against PGlite, with pg_trgm. The catalog and chart
 * summaries are stubbed (no network); community uploads are real rows.
 */

const catalogState = vi.hoisted(() => ({ catalog: null as Catalog | null }));
vi.mock("@/lib/server/catalog", () => ({ getCatalog: async () => catalogState.catalog }));
vi.mock("@/lib/server/chart-stats", () => ({
  catalogChartParts: async () => ({ parts: { guitar: { easy: 100, medium: 200, hard: 300, expert: 400 } }, bpm: 120 }),
  communityChartParts: async () => ({ parts: { drums: { expert: 321 } }, bpm: 90 }),
}));

const { GET: manifest, OPTIONS: manifestOptions, POST: manifestPost } = await import("@/app/api/discover/route");
const { GET: songs } = await import("@/app/api/discover/songs/route");
const { GET: match } = await import("@/app/api/discover/match/route");
const { GET: suggest } = await import("@/app/api/discover/suggest/route");
const { GET: browse } = await import("@/app/api/discover/browse/route");
const { GET: root } = await import("@/app/api/route");
const { ensureIndex, resetIndexClock, searchKeys } = await import("@/lib/server/discover-search");
const { getDb } = await import("@/lib/server/db");
const { discoverSong, submission, submissionFile, user } = await import("@/lib/server/db/schema");

const sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
const file = (path: string, size = 1000) => ({ path, size, sha256: sha });

function catalogSong(id: string, title: string, artist: string, durationSec: number, extra: Record<string, unknown> = {}) {
  return {
    id,
    title,
    artist,
    durationSec,
    license: { id: "cc-by-sa-3.0", name: "CC BY-SA 3.0", url: "https://creativecommons.org/licenses/by-sa/3.0/" },
    credit: `"${title}" by ${artist}. CC BY-SA 3.0. Hand-made chart from the same pack.`,
    source: "Frets on Fire song pack",
    files: { song: file(`songs/${id}/song.ogg`, 3_000_000), chart: file(`songs/${id}/chart.mid`, 50_000), cover: file(`songs/${id}/cover.png`) },
    ...extra,
  };
}

const CATALOG = parseCatalog({
  version: 1,
  updated: "2026-12-05T06:50:10Z",
  base: "https://content.riffover.com/",
  songs: [
    catalogSong("muldjord-armygeddon", "Armygeddon", "Muldjord", 197.647),
    catalogSong("sectoid-feelings", "Feelings", "Sectoid", 288.003),
    catalogSong("kevin-macleod-cool-rock", "Cool Rock", "Kevin MacLeod", 209.371),
    catalogSong("teknoaxe-machine-gun-larry", "Machine Gun Larry", "TeknoAXE", 373.368, { chartOrigin: "generated" }),
  ],
})!;

const ORIGIN = "http://localhost:3100";
const get = (handler: (r: Request) => Promise<Response>, path: string, headers: Record<string, string> = {}) =>
  handler(new Request(new URL(path, ORIGIN), { headers }));
const body = async <T>(res: Response) => (await res.json()) as T;

type Page = { items: ProtocolSong[]; next: string | null };

let uploadId = "";
let chartOnlyId = "";

async function approvedUpload(title: string, artist: string, durationSec: number, withAudio: boolean, licenseId: string) {
  const db = await getDb();
  const id = randomUUID();
  const userId = `u-${id}`;
  await db.insert(user).values({ id: userId, name: "charter", email: `${id}@example.com`, username: `c${id.slice(0, 8)}`, displayUsername: "Charter" });
  await db.insert(submission).values({
    id,
    userId,
    status: "approved",
    title,
    artist,
    chartAuthor: "Charter",
    licenseId,
    credit: `"${title}" by ${artist}.`,
    chartOrigin: "authored",
    durationSec,
    submittedAt: new Date("2026-12-04T00:00:00Z"),
    reviewedAt: new Date("2026-12-06T00:00:00Z"),
  });
  const files = [{ role: "chart", filename: "notes.mid", contentType: "audio/midi", size: 9000 }];
  if (withAudio) files.push({ role: "song", filename: "song.ogg", contentType: "audio/ogg", size: 4_000_000 });
  await db.insert(submissionFile).values(files.map((f) => ({ id: randomUUID(), submissionId: id, storageKey: `submissions/${id}/${f.filename}`, sha256: sha, ...f })));
  return id;
}

beforeAll(async () => {
  catalogState.catalog = CATALOG;
  uploadId = await approvedUpload("Open Song", "Free Band", 120.4, true, "cc-by-4.0");
  chartOnlyId = await approvedUpload("Bohemian Rhapsody", "Queen", 354.3, false, "chart-only");
  resetIndexClock();
  await ensureIndex(true);
});

beforeEach(() => resetIndexClock());

describe("manifest", () => {
  it("describes the source per the protocol, with open CORS and caching", async () => {
    const res = await get(manifest, "/api/discover");
    expect(res.status).toBe(200);
    expect(res.headers.get("access-control-allow-origin")).toBe("*");
    expect(res.headers.get("cache-control")).toContain("public");
    const m = await body<Record<string, unknown>>(res);
    expect(m.protocol).toBe("riffover-source/1");
    expect(m.name).toBe("Riffover");
    expect(m.capabilities).toEqual(["search", "match", "suggest", "browse"]);
    expect((m.policies as Record<string, string>).content).toBe(`${ORIGIN}/content-policy`);
  });

  it("answers preflights and refuses writes", async () => {
    const pre = await manifestOptions(new Request(`${ORIGIN}/api/discover`, { method: "OPTIONS" }));
    expect(pre.status).toBe(204);
    expect(pre.headers.get("access-control-allow-methods")).toContain("GET");
    const post = await manifestPost(new Request(`${ORIGIN}/api/discover`, { method: "POST" }));
    expect(post.status).toBe(405);
  });

  it("links the site from the API host", async () => {
    const m = await body<{ homepage: string }>(await get(manifest, "/api/discover", { host: "api.riffover.com" }));
    expect(m.homepage).toBe("https://www.riffover.com/discover");
  });

  it("is listed in the API root", async () => {
    const r = await body<Record<string, string>>(await get(root, "/api"));
    expect(r.discover_url).toBe(`${ORIGIN}/api/discover`);
  });
});

describe("/songs", () => {
  it("lists everything, newest first, as protocol Songs", async () => {
    const page = await body<Page>(await get(songs, "/api/discover/songs"));
    expect(page.items.length).toBe(6);
    expect(page.next).toBeNull();
    expect(page.items[0].id).toMatch(/^[0-9a-f-]{36}$/); // uploads were reviewed after the catalog's date
    const armygeddon = page.items.find((s) => s.id === "muldjord-armygeddon")!;
    expect(armygeddon).toMatchObject({
      title: "Armygeddon",
      artist: "Muldjord",
      durationSec: 197.647,
      chartOrigin: "authored",
      charter: "Frets on Fire pack",
      parts: { guitar: { easy: 100, medium: 200, hard: 300, expert: 400 } },
      license: { id: "CC-BY-SA-3.0", name: "CC BY-SA 3.0", url: "https://creativecommons.org/licenses/by-sa/3.0/" },
      cover: "https://content.riffover.com/songs/muldjord-armygeddon/cover.png",
    });
    expect(armygeddon.files.find((f) => f.role === "chart")).toEqual({
      role: "chart",
      format: "mid",
      url: "https://content.riffover.com/songs/muldjord-armygeddon/chart.mid",
      size: 50_000,
      sha256: sha,
    });
  });

  it("links upload files through the site, absolute", async () => {
    const page = await body<Page>(await get(songs, "/api/discover/songs?q=open+song", { host: "api.localhost:3100" }));
    const s = page.items[0];
    expect(s.id).toBe(uploadId);
    expect(s.files.map((f) => f.url)).toEqual([`http://localhost:3100/discover/${uploadId}/files/chart`, `http://localhost:3100/discover/${uploadId}/files/song`]);
    expect(s.recording).toBe(`http://localhost:3100/discover/${uploadId}`);
  });

  it("finds by prefix and tolerates typos", async () => {
    const ids = async (q: string) => (await body<Page>(await get(songs, `/api/discover/songs?q=${encodeURIComponent(q)}`))).items.map((s) => s.id);
    expect(await ids("armyg")).toEqual(["muldjord-armygeddon"]);
    expect(await ids("armygedon")).toContain("muldjord-armygeddon");
    expect(await ids("muldjrod")).toContain("muldjord-armygeddon");
    expect((await ids("bohemain rapsody"))[0]).toBe(chartOnlyId);
    expect(await ids("kevin cool")).toEqual(["kevin-macleod-cool-rock"]);
    expect(await ids("zzzzqqqq")).toEqual([]);
  });

  it("filters by part, difficulty, length, delivers and fields", async () => {
    const ids = async (qs: string) => (await body<Page>(await get(songs, `/api/discover/songs?${qs}`))).items.map((s) => s.id).sort();
    expect(await ids("part=drums")).toEqual([chartOnlyId, uploadId].sort());
    expect((await ids("part=guitar&difficulty=expert")).length).toBe(4);
    expect(await ids("min_sec=300")).toEqual(["teknoaxe-machine-gun-larry", chartOnlyId].sort());
    expect(await ids("max_sec=150")).toEqual([uploadId]);
    expect(await ids("delivers=chart")).toEqual([chartOnlyId]);
    expect((await ids("delivers=package")).length).toBe(5);
    expect(await ids("artist=queen&title=bohemian%20rhapsody")).toEqual([chartOnlyId]);
  });

  it("sorts and pages with an opaque cursor", async () => {
    const first = await body<Page>(await get(songs, "/api/discover/songs?sort=title&limit=4"));
    expect(first.items.map((s) => s.title)).toEqual(["Armygeddon", "Bohemian Rhapsody", "Cool Rock", "Feelings"]);
    expect(first.next).toBeTruthy();
    const second = await body<Page>(await get(songs, `/api/discover/songs?sort=title&limit=4&cursor=${first.next}`));
    expect(second.items.map((s) => s.title)).toEqual(["Machine Gun Larry", "Open Song"]);
    expect(second.next).toBeNull();
  });

  it("rejects bad parameters with field errors", async () => {
    const res = await get(songs, "/api/discover/songs?part=kazoo&difficulty=insane&min_sec=-1&limit=0&cursor=nope");
    expect(res.status).toBe(422);
    const e = await body<{ errors: Record<string, string[]> }>(res);
    expect(Object.keys(e.errors).sort()).toEqual(["cursor", "difficulty", "limit", "min_sec", "part"]);
  });

  it("caps limit at 100 and ignores unknown sorts", async () => {
    const res = await get(songs, "/api/discover/songs?limit=500&sort=popular");
    expect(res.status).toBe(200);
    expect((await body<Page>(res)).items.length).toBe(6);
  });
});

describe("/match", () => {
  it("matches what's playing with the game's track-key normalization and ±2 s", async () => {
    const ids = async (qs: string) => (await body<Page>(await get(match, `/api/discover/match?${qs}`))).items.map((s) => s.id);
    expect(await ids("artist=MULDJORD&title=Armygeddon%20(2011%20Remaster)&duration_sec=199.5")).toEqual(["muldjord-armygeddon"]);
    expect(await ids("artist=Muldjord&title=Armygeddon&duration_sec=201")).toEqual([]);
    expect(await ids("artist=Queen&title=Bohemian%20Rhapsody%20-%20Remastered%202011&duration_sec=355")).toEqual([chartOnlyId]);
    // The looser pass: a spelling difference between apps, same length.
    expect(await ids("artist=Muldjord&title=Armygedon&duration_sec=197")).toEqual(["muldjord-armygeddon"]);
    expect(await ids("artist=Somebody&title=Something%20Else&duration_sec=197")).toEqual([]);
  });

  it("agrees with the game's key for the matched song", async () => {
    const [s] = (await body<Page>(await get(match, "/api/discover/match?artist=Queen&title=Bohemian%20Rhapsody&duration_sec=354.4"))).items;
    expect(trackKey(s.artist, s.title, s.durationSec)).toBe("queen|bohemian rhapsody|354");
  });

  it("needs a title", async () => {
    expect((await get(match, "/api/discover/match?artist=x")).status).toBe(422);
  });
});

describe("/suggest", () => {
  it("completes from two letters, typos included", async () => {
    const s = async (q: string) => (await body<{ suggestions: string[] }>(await get(suggest, `/api/discover/suggest?q=${encodeURIComponent(q)}`))).suggestions;
    expect(await s("a")).toEqual([]);
    expect(await s("ar")).toContain("Muldjord — Armygeddon");
    expect(await s("feel")).toEqual(["Sectoid — Feelings"]);
    expect(await s("machne gun")).toContain("TeknoAXE — Machine Gun Larry");
  });
});

describe("/browse", () => {
  it("has rows for new, free, hand-made, generated and instruments, without empty ones", async () => {
    const { rows } = await body<{ rows: { id: string; title: string; items: ProtocolSong[] }[] }>(await get(browse, "/api/discover/browse"));
    const byId = Object.fromEntries(rows.map((r) => [r.id, r.items.map((i) => i.id)]));
    expect(rows.map((r) => r.id)).toEqual(["new", "free", "authored", "generated", "part-guitar", "part-drums"]);
    expect(byId.new.length).toBe(6);
    expect(byId.free).not.toContain(chartOnlyId);
    expect(byId.free).toContain(uploadId);
    expect(byId.generated).toEqual(["teknoaxe-machine-gun-larry"]);
    expect(byId["part-drums"].sort()).toEqual([chartOnlyId, uploadId].sort());
  });
});

describe("the index", () => {
  it("keeps the catalog's rows when the catalog can't be read, and follows it when it changes", async () => {
    catalogState.catalog = null;
    await ensureIndex(true);
    expect((await searchKeys("armygeddon"))[0]).toBe("official:muldjord-armygeddon");

    catalogState.catalog = { ...CATALOG, songs: CATALOG.songs.filter((s) => s.id !== "sectoid-feelings") };
    await ensureIndex(true);
    expect(await searchKeys("feelings")).toEqual([]);
    const db = await getDb();
    expect((await db.select().from(discoverSong)).length).toBe(5);

    catalogState.catalog = CATALOG;
    await ensureIndex(true);
    expect(await searchKeys("feelings")).toEqual(["official:sectoid-feelings"]);
  });
});
