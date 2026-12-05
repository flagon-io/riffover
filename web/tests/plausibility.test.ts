import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";
import { checkPlausibility, peakPerSecond } from "@/lib/scores/plausibility";
import { parseReplay, type Replay, runReplay } from "@/lib/scores/replay";

const fixture = JSON.parse(readFileSync(path.join(import.meta.dirname, "..", "..", "tools", "fixtures", "judge-replays.json"), "utf8")) as { cases: { name: string; replay: unknown }[] };
const replay = (name: string) => {
  const r = parseReplay(fixture.cases.find((c) => c.name === name)!.replay);
  if (!r.ok) throw new Error("bad fixture");
  return r.replay;
};
const check = (r: Replay) => checkPlausibility(r, runReplay(r));

describe("plausibility", () => {
  it("leaves human-ish runs alone", () => {
    for (const name of ["guitar-expert-human", "guitar-expert-sloppy-strict", "drums-expert", "guitar-keyboard-tap"]) expect(check(replay(name)).flags).toEqual([]);
  });

  it("flags inputs exactly on the notes", () => {
    const { flags, stats } = check(replay("guitar-expert-perfect"));
    expect(flags).toEqual(expect.arrayContaining(["tight-timing", "exact-timing"]));
    expect(stats.hitStdDevMs).toBe(0);
  });

  it("flags impossible input rates", () => {
    const r = replay("guitar-expert-human");
    const at = r.events[100][0];
    const burst = Array.from({ length: 60 }, (_, i) => [at + i * 1000, "S", 0] as Replay["events"][number]);
    const events = [...r.events, ...burst].sort((a, b) => a[0] - b[0]);
    expect(check({ ...r, events }).flags).toContain("input-rate");
  });

  it("flags a 'completed' run that stopped before the end of the chart", () => {
    const r = replay("guitar-hard-quit");
    expect(check(r).flags).toEqual([]);
    expect(check({ ...r, outcome: "completed" }).flags).toContain("duration");
  });

  it("counts the busiest second", () => {
    expect(peakPerSecond([0, 100, 999_999, 1_000_000, 1_500_000])).toBe(3);
    expect(peakPerSecond([])).toBe(0);
  });
});
