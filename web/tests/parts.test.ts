import { describe, expect, it } from "vitest";
import { partOptions } from "@/components/scores/parts";

/* The song board's part filter: players never see a fingerprint, in the label, the tooltip or the URL. */

const fp = (c: string) => c.repeat(64);
/** True when any 4 characters in a row of the fingerprint show up in the text. */
const leaks = (text: string, fingerprint: string) => [...Array(fingerprint.length - 3).keys()].some((i) => text.toLowerCase().includes(fingerprint.slice(i, i + 4)));

describe("part filter", () => {
  it("names one chart per part plainly", () => {
    const o = partOptions([
      { fingerprint: fp("a"), instrument: "guitar", difficulty: "hard", source: "Catalog chart" },
      { fingerprint: fp("b"), instrument: "guitar", difficulty: "expert", source: "Catalog chart" },
    ]);
    expect(o.map((x) => [x.key, x.label, x.title])).toEqual([
      ["guitar.hard", "Hard", null],
      ["guitar.expert", "Expert", null],
    ]);
  });

  it("numbers two ranked charts of one part, with where each came from, and never shows a hash", () => {
    const boards = [
      { fingerprint: "c8c4" + fp("1").slice(4), instrument: "guitar", difficulty: "expert", source: "Catalog chart" },
      { fingerprint: "3a23" + fp("2").slice(4), instrument: "guitar", difficulty: "expert", source: "Ranked by a reviewer on Dec 5, 2026" },
      { fingerprint: fp("d"), instrument: "drums", difficulty: "expert_plus", source: "Catalog chart" },
    ];
    const o = partOptions(boards);
    expect(o.map((x) => x.label)).toEqual(["Guitar Expert · Chart 1", "Guitar Expert · Chart 2", "Drums Expert+"]);
    expect(o.map((x) => x.key)).toEqual(["guitar.expert", "guitar.expert.2", "drums.expert_plus"]);
    expect(o[1].title).toBe("Ranked by a reviewer on Dec 5, 2026");
    for (const x of o) for (const b of boards) for (const text of [x.key, x.label, x.title ?? ""]) expect(leaks(text, b.fingerprint), `${text} shows ${b.fingerprint}`).toBe(false);
  });
});

describe("top plays", async () => {
  const { bestPerPart } = await import("@/lib/server/scores");
  const run = (id: string, fingerprint: string, songRef: string | null, difficulty: string, score: number, day: number) =>
    ({ id, fingerprint, songRef, instrument: "guitar", difficulty, score, playedAt: new Date(Date.UTC(2026, 11, day)) }) as Parameters<typeof bestPerPart>[0][number];

  it("lists each song's part once, with its best run", () => {
    const top = bestPerPart([
      run("a", fp("1"), "official:war", "expert", 57367, 1),
      run("b", fp("2"), "official:war", "expert", 91730, 2), // a second ranked chart of the same part
      run("c", fp("3"), "official:war", "hard", 40000, 3),
      run("d", fp("4"), "official:metal", "expert", 56272, 4),
    ]);
    expect(top.map((v) => v.id)).toEqual(["b", "d", "c"]);
  });
});
