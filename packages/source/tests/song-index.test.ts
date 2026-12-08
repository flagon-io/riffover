import { describe, expect, it } from "vitest";
import { browseAnswer, matchAnswer, songsAnswer, suggestAnswer } from "../src/endpoints";
import { type ProtocolSong, searchDoc } from "../src/protocol";
import { SongIndex } from "../src/song-index";
import { trackKey } from "../src/track-keys";
import { similarity, wordSimilarity } from "../src/trigram";

/*
 * The search every Riffover source answers with: Riffover's own Explore and the song server players run
 * both build a SongIndex, so these are the rules for both. (web/tests/search-api.test.ts runs the same
 * kind of checks through the official source's routes.)
 */

describe("trigrams, as pg_trgm computes them", () => {
  it("matches Postgres's documented examples", () => {
    expect(wordSimilarity("word", "two words")).toBeCloseTo(0.8, 5);
    expect(similarity("word", "two words")).toBeCloseTo(4 / 11, 5);
    expect(similarity("abc", "abc")).toBe(1);
    expect(similarity("", "abc")).toBe(0);
  });
});

const sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

function song(id: string, title: string, artist: string, durationSec: number, extra: Partial<ProtocolSong> = {}): ProtocolSong {
  return {
    id,
    title,
    artist,
    durationSec,
    parts: { guitar: { easy: 100, medium: 200, hard: 300, expert: 400 } },
    license: { id: "CC-BY-SA-3.0", name: "CC BY-SA 3.0", url: "", credit: "" },
    files: [
      { role: "chart", format: "mid", url: `https://cdn.example/${id}/notes.mid`, size: 50_000, sha256: sha },
      { role: "song", format: "ogg", url: `https://cdn.example/${id}/song.ogg`, size: 3_000_000, sha256: sha },
    ],
    ...extra,
  };
}

const catalogDate = "2026-12-05T06:50:10Z";
const docs = [
  searchDoc("official", song("muldjord-armygeddon", "Armygeddon", "Muldjord", 197.647, { chartOrigin: "authored", charter: "Frets on Fire pack" }), { listedAt: catalogDate, licenseId: "cc-by-sa-3.0" }),
  searchDoc("official", song("sectoid-feelings", "Feelings", "Sectoid", 288.003, { chartOrigin: "authored" }), { listedAt: catalogDate, licenseId: "cc-by-sa-3.0" }),
  searchDoc("official", song("kevin-macleod-cool-rock", "Cool Rock", "Kevin MacLeod", 209.371, { chartOrigin: "authored" }), { listedAt: catalogDate, licenseId: "cc-by-sa-3.0" }),
  searchDoc("official", song("teknoaxe-machine-gun-larry", "Machine Gun Larry", "TeknoAXE", 373.368, { chartOrigin: "generated" }), { listedAt: catalogDate, licenseId: "cc-by-sa-3.0" }),
  searchDoc("community", song("open", "Open Song", "Free Band", 120.4, { parts: { drums: { expert: 321 } }, charter: "Charter", chartOrigin: "authored" }), {
    listedAt: "2026-12-06T00:00:00Z",
    licenseId: "cc-by-4.0",
  }),
  searchDoc(
    "community",
    song("queen", "Bohemian Rhapsody", "Queen", 354.3, {
      parts: { drums: { expert: 321 } },
      charter: "Charter",
      chartOrigin: "authored",
      files: [{ role: "chart", format: "mid", url: "/explore/queen/files/chart", size: 9000, sha256: sha }],
    }),
    { listedAt: "2026-12-06T00:00:00Z", licenseId: "chart-only" },
  ),
];
const index = new SongIndex(docs);

type Page = { items: ProtocolSong[]; next: string | null };
const page = async (qs: string) => {
  const a = await songsAnswer(new URLSearchParams(qs), index);
  if (a.status !== 200) throw new Error(JSON.stringify(a.errors));
  return a.body as Page;
};
const ids = async (qs: string) => (await page(qs)).items.map((s) => s.id);

describe("/songs", () => {
  it("lists everything, newest first", async () => {
    const all = await ids("");
    expect(all.length).toBe(6);
    expect(all.slice(0, 2).sort()).toEqual(["open", "queen"]);
  });

  it("finds by prefix and tolerates typos", async () => {
    expect(await ids("q=armyg")).toEqual(["muldjord-armygeddon"]);
    expect(await ids("q=armygedon")).toContain("muldjord-armygeddon");
    expect(await ids("q=muldjrod")).toContain("muldjord-armygeddon");
    expect((await ids("q=bohemain%20rapsody"))[0]).toBe("queen");
    expect(await ids("q=kevin%20cool")).toEqual(["kevin-macleod-cool-rock"]);
    expect(await ids("q=zzzzqqqq")).toEqual([]);
  });

  it("filters by part, difficulty, length, delivers and fields", async () => {
    const sorted = async (qs: string) => (await ids(qs)).sort();
    expect(await sorted("part=drums")).toEqual(["open", "queen"]);
    expect((await ids("part=guitar&difficulty=expert")).length).toBe(4);
    expect(await sorted("min_sec=300")).toEqual(["queen", "teknoaxe-machine-gun-larry"]);
    expect(await ids("max_sec=150")).toEqual(["open"]);
    expect(await ids("delivers=chart")).toEqual(["queen"]);
    expect((await ids("delivers=package")).length).toBe(5);
    expect(await ids("artist=queen&title=bohemian%20rhapsody")).toEqual(["queen"]);
    expect(await sorted("ids=queen,open,nope")).toEqual(["open", "queen"]);
  });

  it("sorts and pages with an opaque cursor", async () => {
    const first = await page("sort=title&limit=4");
    expect(first.items.map((s) => s.title)).toEqual(["Armygeddon", "Bohemian Rhapsody", "Cool Rock", "Feelings"]);
    const second = await page(`sort=title&limit=4&cursor=${first.next}`);
    expect(second.items.map((s) => s.title)).toEqual(["Machine Gun Larry", "Open Song"]);
    expect(second.next).toBeNull();
  });

  it("ranks sort=popular by votes when the source counts them", async () => {
    const a = await songsAnswer(new URLSearchParams("sort=popular&limit=2"), index, {
      ratings: async (keys) => new Map(keys.map((k) => [k, k === "official:sectoid-feelings" ? { up: 40, down: 1 } : { up: 0, down: 0 }])),
    });
    expect(a.status === 200 && (a.body as Page).items[0].id).toBe("sectoid-feelings");
  });

  it("rejects bad parameters with field errors", async () => {
    const a = await songsAnswer(new URLSearchParams("part=kazoo&difficulty=insane&min_sec=-1&limit=0&cursor=nope"), index);
    expect(a.status).toBe(422);
    expect(a.status === 422 && Object.keys(a.errors).sort()).toEqual(["cursor", "difficulty", "limit", "min_sec", "part"]);
  });
});

describe("/match", () => {
  const match = async (qs: string) => {
    const a = await matchAnswer(new URLSearchParams(qs), index);
    return a.status === 200 ? (a.body as Page).items : [];
  };

  it("matches with the game's track keys and ±2 s, then spelling differences", async () => {
    expect((await match("artist=MULDJORD&title=Armygeddon%20(2011%20Remaster)&duration_sec=199.5")).map((s) => s.id)).toEqual(["muldjord-armygeddon"]);
    expect(await match("artist=Muldjord&title=Armygeddon&duration_sec=201")).toEqual([]);
    expect((await match("artist=Queen&title=Bohemian%20Rhapsody%20-%20Remastered%202011&duration_sec=355")).map((s) => s.id)).toEqual(["queen"]);
    expect((await match("artist=Muldjord&title=Armygedon&duration_sec=197")).map((s) => s.id)).toEqual(["muldjord-armygeddon"]);
    expect(await match("artist=Somebody&title=Something%20Else&duration_sec=197")).toEqual([]);
  });

  it("agrees with the game's key for the matched song", async () => {
    const [s] = await match("artist=Queen&title=Bohemian%20Rhapsody&duration_sec=354.4");
    expect(trackKey(s.artist, s.title, s.durationSec)).toBe("queen|bohemian rhapsody|354");
  });

  it("needs a title", async () => {
    expect((await matchAnswer(new URLSearchParams("artist=x"), index)).status).toBe(422);
  });
});

describe("/suggest", () => {
  it("completes from two letters, typos included", () => {
    const s = (q: string) => (suggestAnswer(new URLSearchParams({ q }), index) as unknown as { body: { suggestions: string[] } }).body.suggestions;
    expect(s("a")).toEqual([]);
    expect(s("ar")).toContain("Muldjord — Armygeddon");
    expect(s("feel")).toEqual(["Sectoid — Feelings"]);
    expect(s("machne gun")).toContain("TeknoAXE — Machine Gun Larry");
  });
});

describe("/browse", () => {
  it("has rows for new, free, hand-made, generated and instruments, without empty ones", async () => {
    const a = await browseAnswer(index);
    const rows = (a as unknown as { body: { rows: { id: string; items: ProtocolSong[] }[] } }).body.rows;
    const byId = Object.fromEntries(rows.map((r) => [r.id, r.items.map((i) => i.id)]));
    expect(rows.map((r) => r.id)).toEqual(["new", "free", "authored", "generated", "part-guitar", "part-drums"]);
    expect(byId.free).not.toContain("queen");
    expect(byId.free).toContain("open");
    expect(byId.generated).toEqual(["teknoaxe-machine-gun-larry"]);
  });

  it("presents each row's songs through the host (links, ratings)", async () => {
    const a = await browseAnswer(index, { present: (hits) => hits.map((h) => ({ ...h.song, title: h.song.title.toUpperCase() })) });
    const rows = (a as unknown as { body: { rows: { items: ProtocolSong[] }[] } }).body.rows;
    expect(rows[0].items.every((s) => s.title === s.title.toUpperCase())).toBe(true);
  });
});
