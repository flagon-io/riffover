import { describe, expect, it } from "vitest";
import { parseCatalog } from "@/lib/explore/catalog";
import { chartStats, difficultiesOf } from "@riffover/source/chart-stats";
import { contentsLine, deepLink, formatLabel, freeToKeep, fromCatalog, fromCommunity, mergeListings, sortListings } from "@/lib/explore/listings";
import { makeDotChart, makeMidi } from "@riffover/source/tests/fixtures";
import { activeChips, applyState, clearAll, optionCount, parseState, toggle, toParams, emptyState } from "@/lib/explore/filters";
import { catalogSourceSong, spdxId } from "@/lib/explore/source-song";
import type { Listing } from "@/lib/server/submissions";

const sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
const file = (path: string, size = 1000) => ({ path, size, sha256: sha });

function song(id: string, extra: Record<string, unknown> = {}) {
  return {
    id,
    title: `Song ${id}`,
    artist: "Muldjord",
    durationSec: 197.6,
    license: { id: "cc-by-sa-3.0", name: "CC BY-SA 3.0", url: "https://creativecommons.org/licenses/by-sa/3.0/" },
    credit: `"Song ${id}" by Muldjord. CC BY-SA 3.0. Hand-made chart from the same pack.`,
    source: "Frets on Fire song pack by Muldjord",
    files: {
      song: file(`songs/${id}/song.ogg`, 3_716_839),
      guitar: file(`songs/${id}/guitar.ogg`, 3_641_062),
      chart: file(`songs/${id}/chart.mid`, 53_346),
      cover: file(`songs/${id}/cover.png`, 78_124),
    },
    ...extra,
  };
}

const catalogJson = (songs: unknown[]) => ({ version: 1, updated: "2026-12-05T06:50:10Z", base: "https://cdn.riffover.com/", songs });

function listing(id: string, extra: Partial<Listing> = {}): Listing {
  return {
    id,
    status: "approved",
    title: "Feelings",
    artist: "Sectoid",
    chartAuthor: "tester",
    license: { id: "mit", name: "MIT", url: "https://opensource.org/license/mit" },
    credit: "\"Feelings\" by Sectoid. MIT License.",
    sourceUrl: null,
    durationSec: 120,
    uploader: "tester",
    submittedAt: new Date("2026-12-01T00:00:00Z"),
    reviewedAt: new Date("2026-12-02T00:00:00Z"),
    rejectReason: null,
    audioRightsConfirmed: true,
    chartOrigin: "authored",
    trackKey: null,
    chartVersion: null,
    chartHow: null,
    revision: 1,
    updatedAt: new Date("2026-12-02T00:00:00Z"),
    files: [
      { role: "chart", filename: "notes.mid", size: 9000, sha256: sha, contentType: "audio/midi", format: "mid" },
      { role: "song", filename: "song.ogg", size: 4_000_000, sha256: sha, contentType: "audio/ogg", format: "ogg" },
    ],
    ...extra,
  };
}

/** Filters the way Explore does, from filter key -> picked options. */
const filterListings = (items: Parameters<typeof applyState>[0], values: Record<string, string[]>, q = "") => applyState(items, { q, values });

describe("catalog.json", () => {
  it("reads songs, drops unsafe or incomplete ones, and dedupes ids", () => {
    const c = parseCatalog(
      catalogJson([
        song("muldjord-armygeddon"),
        song("muldjord-armygeddon"),
        song("Bad Id"),
        song("community-x"),
        song("no-chart", { files: { song: file("songs/x/song.ogg") } }),
        song("evil-path", { files: { song: file("../song.ogg"), chart: file("songs/x/chart.mid") } }),
        song("bad-hash", { files: { song: { path: "a/song.ogg", size: 1, sha256: "zz" }, chart: file("a/chart.mid") } }),
        "not an object",
      ]),
    )!;
    expect(c.base).toBe("https://cdn.riffover.com");
    expect(c.songs.map((s) => s.id)).toEqual(["muldjord-armygeddon"]);
    expect(c.songs[0].chartOrigin).toBe("authored"); // from the credit line
  });

  it("refuses files it can't read", () => {
    expect(parseCatalog(null)).toBeNull();
    expect(parseCatalog({ ...catalogJson([]), version: 2 })).toBeNull();
    expect(parseCatalog({ ...catalogJson([]), base: "http://cdn.riffover.com" })).toBeNull();
  });

  it("reads chart provenance and difficulties wherever they're kept", () => {
    const c = parseCatalog(
      catalogJson([
        song("a", { credit: "x", chartOrigin: "generated" }),
        song("b", { credit: "x", provenance: { origin: "authored", author: "Jo" } }),
        song("c", { credit: "x", chart: { origin: "generated-by-riffover", difficulties: ["expert", "easy"] } }),
        song("d", { credit: "x", parts: { guitar: { hard: 10, medium: 5 } } }),
        song("e", { credit: "x" }),
      ]),
    )!;
    const by = Object.fromEntries(c.songs.map((s) => [s.id, s]));
    expect(by.a.chartOrigin).toBe("generated");
    expect(by.b.chartOrigin).toBe("authored");
    expect(by.b.charter).toBe("Jo");
    expect(by.c.chartOrigin).toBe("generated");
    expect(by.c.difficulties).toEqual(["easy", "expert"]);
    expect(by.d.difficulties).toEqual(["medium", "hard"]);
    expect(by.e.chartOrigin).toBeNull();
  });
});

describe("explore listings", () => {
  const c = parseCatalog(catalogJson([song("zeta", { artist: "Zed" }), song("alpha", { artist: "Abe" })]))!;
  const official = c.songs.map((s) => fromCatalog(s, c.base));
  const community = [
    fromCommunity(listing("11111111-1111-4111-8111-111111111111", { reviewedAt: new Date("2026-12-01T00:00:00Z") })),
    fromCommunity(listing("22222222-2222-4222-8222-222222222222", { title: "Newer", license: { id: "cc0-1.0", name: "CC0 1.0", url: "https://creativecommons.org/publicdomain/zero/1.0/" } })),
  ];

  it("builds listing pages, covers, sizes and deep links", () => {
    const a = official.find((i) => i.id === "alpha")!;
    expect(a.href).toBe("/explore/songs/alpha");
    expect(a.coverUrl).toBe("https://cdn.riffover.com/songs/alpha/cover.png");
    expect(a.totalSize).toBe(3_716_839 + 3_641_062 + 53_346 + 78_124);
    expect(a.charter).toBe("Frets on Fire pack");
    expect(a.deepLink).toBe("riffover://song/alpha");
    expect(community[0].href).toBe("/explore/11111111-1111-4111-8111-111111111111");
    expect(community[0].deepLink).toBe("riffover://community/11111111-1111-4111-8111-111111111111");
  });

  it("sorts newest first, or by title or artist", () => {
    const merged = mergeListings(official, community);
    // Community uploads (Dec 1-2) are newer than catalog songs without a date.
    expect(merged.map((i) => i.id)).toEqual(["22222222-2222-4222-8222-222222222222", "11111111-1111-4111-8111-111111111111", "alpha", "zeta"]);
    expect(sortListings(merged, "artist").map((i) => i.artist)).toEqual(["Abe", "Sectoid", "Sectoid", "Zed"]);
    expect(sortListings(merged, "title")[0].title).toBe("Feelings");
  });

  it("knows songs from charts, and difficulties from the chart", () => {
    const parts = chartStats(makeMidi([60, 61, 96, 97, 98]), "mid");
    expect(parts).toEqual({ guitar: { easy: 2, expert: 3 } });
    const withParts = fromCommunity(listing("44444444-4444-4444-8444-444444444444"), { parts: parts!, bpm: 120 });
    expect(withParts.kind).toBe("song");
    expect(withParts.difficulties).toEqual(["easy", "expert"]);
    expect(filterListings([withParts], { difficulty: ["hard"] })).toHaveLength(0);
    expect(filterListings([withParts], { difficulty: ["expert", "hard"], instrument: ["guitar"] })).toHaveLength(1);
    expect(chartStats(makeDotChart(), "chart")).toEqual({ guitar: { expert: 4 } });
    expect(chartStats(new Uint8Array([1, 2, 3]), "mid")).toBeNull();
    expect(difficultiesOf({ guitar: { hard: 3 }, drums: { easy: 1 } })).toEqual(["easy", "hard"]);
  });

  it("filters by words, license and source", () => {
    const all = mergeListings(official, community);
    expect(filterListings(all, {}, "song abe").map((i) => i.id)).toEqual(["alpha"]);
    expect(filterListings(all, {}, "tester")).toHaveLength(2); // charter
    expect(filterListings(all, { source: ["community"] })).toHaveLength(2);
    expect(filterListings(all, { source: ["official"] })).toHaveLength(2);
    expect(filterListings(all, { license: ["other"] }).map((i) => i.id)).toEqual(["11111111-1111-4111-8111-111111111111"]); // MIT
    expect(filterListings(all, { license: ["cc"] })).toHaveLength(3); // two CC BY-SA, one CC0
    expect(filterListings(all, { type: ["song"] })).toHaveLength(4);
    expect(filterListings(all, { type: ["chart"] })).toHaveLength(0);
    expect(filterListings(all, { instrument: ["guitar"] }).map((i) => i.source)).toEqual(["official", "official"]); // community parts unknown here
    expect(filterListings(all, { origin: ["authored"] })).toHaveLength(4); // catalog from the credit line, uploads from the form
    expect(filterListings(all, { origin: ["generated"] })).toHaveLength(0);
  });

  it("filters by length and tempo buckets, leaving out listings without the number", () => {
    const all = mergeListings(official, community); // catalog 3:17, community 2:00
    expect(filterListings(all, { length: ["short"] }).map((i) => i.source)).toEqual(["community", "community"]);
    expect(filterListings(all, { length: ["short", "mid"] })).toHaveLength(4);
    expect(filterListings(all, { length: ["long"] })).toHaveLength(0);
    const fast = { ...all[0], bpm: 150 };
    expect(filterListings([fast, all[1]], { tempo: ["fast"] })).toEqual([fast]);
    expect(filterListings([fast, all[1]], { tempo: ["slow", "mid"] })).toHaveLength(0);
  });

  it("counts what each option would show, given the other filters", () => {
    const all = mergeListings(official, community);
    const s = { q: "", values: { license: ["cc"], source: ["community"] } };
    expect(optionCount(all, s, "license", "cc")).toBe(1);
    expect(optionCount(all, s, "license", "other")).toBe(1);
    expect(optionCount(all, s, "source", "official")).toBe(2);
  });

  it("uses the server's ranked search when it has answered for the words, keeping the filters", () => {
    const all = mergeListings(official, community);
    const [a, b] = [all.find((i) => i.source === "official")!, all.find((i) => i.source === "community")!];
    const ranked = [`community:${b.id}`, `official:${a.id}`];
    // A typo the local word match can't find, but the server did.
    expect(applyState(all, { q: "feelnigs", values: {} })).toHaveLength(0);
    expect(applyState(all, { q: "feelnigs", values: {}, ranked }).map((i) => i.id)).toEqual([b.id, a.id]);
    expect(applyState(all, { q: "feelnigs", values: { source: ["official"] }, ranked }).map((i) => i.id)).toEqual([a.id]);
    expect(applyState(all, { q: "feelnigs", values: {}, ranked, sort: "title" })).toHaveLength(2);
    expect(optionCount(all, { q: "feelnigs", values: {}, ranked }, "source", "community")).toBe(1);
  });

  it("chart-only uploads get no deep link", () => {
    const chartOnly = fromCommunity(listing("33333333-3333-4333-8333-333333333333", { files: [listing("x").files[0]] }));
    expect(chartOnly.deepLink).toBeNull();
    expect(chartOnly.kind).toBe("chart");
    expect(chartOnly.hasAudio).toBe(false);
  });

  it("says each upload's format from its files, and what a package holds from the package", () => {
    const loose = fromCommunity(listing("55555555-5555-4555-8555-555555555555"));
    expect(loose.format).toBe("mid");
    expect(loose.contents).toEqual({ format: "mid", chart: "mid", stems: ["song"], ini: false, cover: false });
    expect(contentsLine(loose.contents!)).toBe("Chart + audio stems: song");
    const dot = fromCommunity(listing("66666666-6666-4666-8666-666666666666", { files: [{ role: "chart", filename: "notes.chart", size: 900, sha256: sha, contentType: "text/plain", format: "chart" }] }));
    expect([dot.format, dot.kind, dot.deepLink, formatLabel[dot.format!]]).toEqual(["chart", "chart", null, "notes.chart"]);
    const pkgFiles = [{ role: "package" as const, filename: "Feelings.sng", size: 90_000, sha256: sha, contentType: "application/octet-stream", format: "sng" }];
    const unread = fromCommunity(listing("77777777-7777-4777-8777-777777777777", { files: pkgFiles }));
    expect([unread.format, unread.contents]).toEqual(["sng", null]);
    const read = fromCommunity(listing("77777777-7777-4777-8777-777777777777", { files: pkgFiles }), {
      parts: { drums: { expert: 300, expert_plus: 340 } },
      bpm: 100,
      contents: { format: "sng", chart: "chart", stems: ["song", "drums"], ini: true, cover: true },
    });
    expect([read.kind, read.hasAudio, read.deepLink, read.difficulties]).toEqual(["song", true, null, ["expert", "expert_plus"]]);
    expect(formatLabel.sng).toBe(".sng package");
  });
});

describe("deep links", () => {
  it("builds only links the game accepts", () => {
    expect(deepLink("official", "muldjord-armygeddon")).toBe("riffover://song/muldjord-armygeddon");
    expect(deepLink("official", "Bad")).toBeNull();
    expect(deepLink("official", "../x")).toBeNull();
    expect(deepLink("official", "community-abc")).toBeNull();
    expect(deepLink("community", "3F1C2A4E-9B8D-4C7E-A1F2-0D9E8C7B6A51")).toBe("riffover://community/3f1c2a4e-9b8d-4c7e-a1f2-0d9e8c7b6a51");
    expect(deepLink("community", "not-a-uuid")).toBeNull();
  });
});

describe("licenses", () => {
  it("free to keep comes from the license id only", () => {
    expect(freeToKeep("cc-by-sa-3.0")).toBe("cc");
    expect(freeToKeep("CC0-1.0")).toBe("cc");
    expect(freeToKeep("public-domain")).toBe("pd");
    expect(freeToKeep("mit")).toBeNull();
    expect(freeToKeep("chart-only")).toBeNull();
    expect(freeToKeep("")).toBeNull();
  });

  it("maps to SPDX ids for the source protocol", () => {
    expect(spdxId("cc-by-sa-4.0")).toBe("CC-BY-SA-4.0");
    expect(spdxId("cc0-1.0")).toBe("CC0-1.0");
    expect(spdxId("mit")).toBe("MIT");
  });

  it("catalog songs map to source-protocol Songs with public URLs", () => {
    const c = parseCatalog(catalogJson([song("alpha")]))!;
    const s = catalogSourceSong(c.songs[0], c.base);
    expect(s.license).toMatchObject({ id: "CC-BY-SA-3.0", url: "https://creativecommons.org/licenses/by-sa/3.0/" });
    expect(s.chartOrigin).toBe("authored");
    expect(s.files.find((f) => f.role === "chart")).toMatchObject({ format: "mid", url: "https://cdn.riffover.com/songs/alpha/chart.mid", size: 53_346, sha256: sha });
    expect(s.cover).toBe("https://cdn.riffover.com/songs/alpha/cover.png");
  });
});

describe("filter state in the URL", () => {
  it("round-trips, drops unknown values and keeps defaults out", () => {
    const s = parseState(new URLSearchParams("q=army&type=song,chart&inst=drums,guitar,banjo&diff=expert&license=nope&sort=title&view=list&page=3&bpm=fast"));
    expect(s.values).toEqual({ type: ["song"], instrument: ["drums", "guitar"], difficulty: ["expert"], tempo: ["fast"] });
    expect(s).toMatchObject({ q: "army", sort: "title", view: "list", page: 3 });
    expect(toParams(s).toString()).toBe("q=army&type=song&inst=drums%2Cguitar&diff=expert&bpm=fast&sort=title&view=list&page=3");
    expect(toParams(emptyState).toString()).toBe("");
    expect(parseState(new URLSearchParams("sort=evil&page=-4")).page).toBe(1);
  });

  it("toggles options, swaps single ones, and builds chips", () => {
    let s = toggle(emptyState, "difficulty", "easy");
    s = toggle(s, "difficulty", "hard");
    s = toggle(s, "license", "cc");
    s = toggle(s, "license", "other");
    s = toggle(s, "type", "chart");
    expect(s.values).toMatchObject({ difficulty: ["easy", "hard"], license: ["other"], type: ["chart"] });
    expect(activeChips(s).map((c) => c.label)).toEqual(["Difficulty: Easy", "Difficulty: Hard", "License: Other open licenses"]);
    expect(toggle(s, "difficulty", "easy").values.difficulty).toEqual(["hard"]);
    expect(clearAll({ ...s, q: "x", page: 4 })).toMatchObject({ q: "", page: 1, values: {} });
  });
});
