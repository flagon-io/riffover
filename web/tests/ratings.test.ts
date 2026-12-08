import { describe, expect, it } from "vitest";
import { parseVote, RATEABLE_ID, ratingSummary, upPercent, voteName, wilsonLowerBound } from "@riffover/source/ratings";
import { sortListings, type ExploreItem } from "@/lib/explore/listings";

describe("chart ratings", () => {
  it("ranks by the Wilson lower bound on the 👍 share", () => {
    expect(wilsonLowerBound({ up: 0, down: 0 })).toBe(0);
    // Known values (95%, z = 1.96).
    expect(wilsonLowerBound({ up: 1, down: 0 })).toBeCloseTo(0.2065, 4);
    expect(wilsonLowerBound({ up: 9, down: 1 })).toBeCloseTo(0.5958, 4);
    expect(wilsonLowerBound({ up: 0, down: 5 })).toBeCloseTo(0, 10);
    // Many votes, nearly all 👍, beat a handful that are all 👍.
    expect(wilsonLowerBound({ up: 190, down: 10 })).toBeGreaterThan(wilsonLowerBound({ up: 5, down: 0 }));
    // More evidence for the same share ranks higher.
    expect(wilsonLowerBound({ up: 80, down: 20 })).toBeGreaterThan(wilsonLowerBound({ up: 8, down: 2 }));
    for (const r of [{ up: 3, down: 7 }, { up: 50, down: 1 }, { up: 1000, down: 1000 }]) {
      const b = wilsonLowerBound(r);
      expect(b).toBeGreaterThanOrEqual(0);
      expect(b).toBeLessThanOrEqual(r.up / (r.up + r.down));
    }
  });

  it("says the share and count, or that there are none", () => {
    expect(upPercent({ up: 0, down: 0 })).toBeNull();
    expect(upPercent(undefined)).toBeNull();
    expect(upPercent({ up: 197, down: 13 })).toBe(94);
    expect(ratingSummary({ up: 197, down: 13 })).toBe("94% liked · 210 ratings");
    expect(ratingSummary({ up: 1, down: 0 })).toBe("100% liked · 1 rating");
    expect(ratingSummary({ up: 0, down: 0 })).toBe("No ratings yet");
  });

  it("reads votes and listing ids", () => {
    expect(parseVote("up")).toBe(1);
    expect(parseVote("down")).toBe(-1);
    for (const bad of ["UP", 1, null, undefined, "", "meh"]) expect(parseVote(bad)).toBeNull();
    expect(voteName(1)).toBe("up");
    expect(voteName(-1)).toBe("down");
    expect(voteName(null)).toBeNull();
    expect(RATEABLE_ID.test("official:sectoid-feelings")).toBe(true);
    expect(RATEABLE_ID.test("community:0b7e2f4c-1d2e-4f00-9a1b-2c3d4e5f6a7b")).toBe(true);
    for (const bad of ["imported", "learned", "sectoid-feelings", "official:", "community:nope", "other:x"]) expect(RATEABLE_ID.test(bad)).toBe(false);
  });

  it("sorts Explore's Top rated by it, newest first among equals", () => {
    const item = (id: string, listedAt: string, rating?: { up: number; down: number }) => ({ id, listedAt, title: id, artist: "a", rating }) as ExploreItem;
    const items = [item("few", "2026-01-03", { up: 3, down: 0 }), item("none", "2026-01-04"), item("many", "2026-01-01", { up: 95, down: 5 }), item("old-none", "2026-01-02")];
    expect(sortListings(items, "top").map((i) => i.id)).toEqual(["many", "few", "none", "old-none"]);
  });
});
