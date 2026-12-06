import { describe, expect, it } from "vitest";
import * as look from "@/components/stage/surge";

/* Surge's look keeps the game's promises (game/tests: SurgeLook): it falters, but never strobes or goes dark. */
describe("Surge timing", () => {
  it("never dips more than 2.5 times a second, nor below the floor", () => {
    for (const meter of [0.01, 0.05, 0.1, 0.14]) {
      let dips = 0;
      let inDip = false;
      let lowest = 1;
      for (let t = 0; t < 20; t += 1 / 240) {
        const k = look.stutter(t, meter, 2);
        lowest = Math.min(lowest, k);
        if (k < 0.999 && !inDip) dips++;
        inDip = k < 0.999;
      }
      expect(dips / 20).toBeLessThanOrEqual(look.MAX_DIPS_PER_SECOND);
      expect(lowest).toBeGreaterThanOrEqual(look.DIP_FLOOR - 1e-6);
    }
  });

  it("is steady with half the meter left and weakens to 55% as it empties", () => {
    expect(look.strength(1, 0.5, 3.3, 2)).toBe(1);
    expect(look.strength(1, 0.2, 3.3, 2)).toBeLessThan(1);
    expect(look.strength(1, 0.2, 3.3, 2)).toBeGreaterThan(0.55);
  });

  it("runs the activation front off the far end in 0.7 s", () => {
    expect(look.wave(0)).toEqual([0, 1]);
    expect(look.wave(0.7)).toEqual([-1, 0]);
    expect(look.flash(0)).toBe(1);
  });
});
