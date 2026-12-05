import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";
import { canonicalJson, fingerprint, parseJudgeChart } from "@/lib/scores/chart";
import { parseReplay, runReplay } from "@/lib/scores/replay";

/**
 * The same file the game's tests write and check (ReplayFixtureTests): the server's TypeScript judge must
 * give exactly the game's fingerprint and result for every case, or verified scores would disagree with the
 * game. A failure here after a change to game/src/Game/Judge.cs means web/lib/scores/judge.ts needs the same change.
 */
type Case = { name: string; canonical: string; fingerprint: string; replay: unknown; expected: Record<string, unknown> };
const fixture = JSON.parse(readFileSync(path.join(import.meta.dirname, "..", "..", "tools", "fixtures", "judge-replays.json"), "utf8")) as { cases: Case[] };

describe("judge replays (shared with the game)", () => {
  it("has cases", () => expect(fixture.cases.length).toBeGreaterThanOrEqual(8));

  it.each(fixture.cases)("$name: canonical form and fingerprint", (c) => {
    const parsed = parseJudgeChart(JSON.parse(c.canonical));
    expect(parsed.ok).toBe(true);
    if (!parsed.ok) return;
    expect(canonicalJson(parsed.chart)).toBe(c.canonical);
    expect(fingerprint(parsed.chart)).toBe(c.fingerprint);
  });

  it.each(fixture.cases)("$name: re-judged result", (c) => {
    const parsed = parseReplay(c.replay);
    if (!parsed.ok) throw new Error(JSON.stringify(parsed.errors));
    expect(runReplay(parsed.replay)).toEqual(c.expected);
  });

  it("refuses a replay whose fingerprint doesn't match its chart", () => {
    const replay = structuredClone(fixture.cases[0].replay) as { chart: { notes: number[][] } };
    replay.chart.notes[0][1] = (replay.chart.notes[0][1] + 1) % 5;
    const parsed = parseReplay(replay);
    expect(parsed.ok).toBe(false);
  });

  it("refuses inputs out of order", () => {
    const replay = structuredClone(fixture.cases[1].replay) as { events: unknown[][] };
    [replay.events[3], replay.events[4]] = [replay.events[4], replay.events[3]];
    const first = replay.events[3][0] as number;
    replay.events[4][0] = first - 1000;
    expect(parseReplay(replay).ok).toBe(false);
  });
});
