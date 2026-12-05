import { describe, expect, it } from "vitest";
import { HALF_WIDTH, buildFigure, buildMember, buildProps, layout, pack, scaleOf } from "@/components/stage/crowd";

/*
 * The stage's crowd must be the game's crowd: same people, same places, same looks. These numbers
 * are the game's CrowdFixture (game/tests/Riffover.Tests/CrowdFixture.cs): keep both in step.
 */
const FIXTURE = {
  highCount: 204,
  lowCount: 63,
  firstX: -2.7911939613104493,
  sumX: -55.16075099333746,
  sumZ: -1581.3656042945386,
  packSum: 985825089,
};

describe("crowd", () => {
  it("lays out the same people as the game", () => {
    const high = layout("high");
    expect(high.length).toBe(FIXTURE.highCount);
    expect(layout("low").length).toBe(FIXTURE.lowCount);
    expect(high[0].x).toBeCloseTo(FIXTURE.firstX, 9);
    expect(high.reduce((s, p) => s + p.x, 0)).toBeCloseTo(FIXTURE.sumX, 6);
    expect(high.reduce((s, p) => s + p.z, 0)).toBeCloseTo(FIXTURE.sumZ, 6);
    expect(high.reduce((s, p) => s + pack(p).reduce((a, b) => a + b, 0), 0)).toBe(FIXTURE.packSum);
  });

  it("keeps every tier a subset of the one above", () => {
    const ids = (t: "low" | "medium" | "high") => new Set(layout(t).map((p) => p.id));
    const [low, medium, high] = [ids("low"), ids("medium"), ids("high")];
    expect([...low].every((id) => medium.has(id))).toBe(true);
    expect([...medium].every((id) => high.has(id))).toBe(true);
  });

  it("never lets row neighbours overlap", () => {
    const high = layout("high");
    for (let i = 1; i < high.length; i++) {
      const a = high[i - 1];
      const b = high[i];
      if (Math.abs(a.z - b.z) > 0.2 || Math.sign(a.x) !== Math.sign(b.x)) continue;
      const reach = HALF_WIDTH * (scaleOf(a)[0] + scaleOf(b)[0]);
      expect(Math.abs(a.x - b.x)).toBeGreaterThanOrEqual(reach);
    }
  });

  it("packs per-person data as exact integers", () => {
    for (const p of layout("high")) for (const v of pack(p)) expect(Number.isInteger(v) && v >= 0 && v < 2 ** 24).toBe(true);
  });

  it("builds low-poly figures, a band and their gear", () => {
    expect(buildFigure().triangles).toBeGreaterThan(800);
    expect(buildFigure().triangles).toBeLessThan(1600);
    expect(buildMember().triangles).toBeGreaterThan(buildFigure().triangles);
    expect(buildProps(0.9).triangles).toBeGreaterThan(100);
  });
});

describe("crowd shaders", () => {
  it("are the game's (run node scripts/crowd-glsl.mjs after changing the game's)", async () => {
    const { crowdGlslSource } = await import("../scripts/crowd-glsl-source.mjs");
    const { readFileSync } = await import("node:fs");
    const current = readFileSync(new URL("../components/stage/crowd-glsl.ts", import.meta.url), "utf8").replace(/\r\n/g, "\n");
    expect(current).toBe(crowdGlslSource());
  });
});

describe("the crowd's forearms", () => {
  it("are flagged so the shader bends them (read normalized, like the game's COLOR.a)", async () => {
    const { buildFigure } = await import("@/components/stage/crowd");
    const fig = buildFigure();
    const flags = new Set<number>();
    for (let i = 3; i < fig.attrs.length; i += 4) flags.add(fig.attrs[i]);
    expect([...flags].sort((a, b) => a - b)).toEqual([0, 255]);
  });
});
