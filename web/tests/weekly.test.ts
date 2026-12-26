import { describe, expect, it } from "vitest";
import { weekEnd, weeklySong, weekStart } from "@/lib/weekly";

/** The same answers as game/tests/Riffover.Tests/WeeklySongTests.cs: change one and the game and the site disagree. */
const ids = ["a", "b", "c", "d", "e"];
const week = (n: number) => new Date(Date.UTC(2026, 11, 28) + n * 7 * 86_400_000);

describe("this week's song", () => {
  it("starts on Monday, UTC", () => {
    expect(weekStart(new Date("2026-12-27T23:59:59Z")).toISOString()).toBe("2026-12-21T00:00:00.000Z");
    expect(weekStart(new Date("2026-12-28T00:00:00Z")).toISOString()).toBe("2026-12-28T00:00:00.000Z");
    expect(weekEnd(new Date("2026-12-28T00:00:00Z")).toISOString()).toBe("2027-01-04T00:00:00.000Z");
  });

  it("is the one the game picks, in any order", () => {
    expect([0, 1, 2, 3].map((n) => weeklySong(week(n), ids))).toEqual(["b", "e", "d", "b"]);
    expect(weeklySong(week(0), [...ids].reverse())).toBe("b");
    expect(weeklySong(new Date("2026-12-26T00:00:00Z"), ["muldjord-chaos-god", "sectoid-feelings", "muldjord-armygeddon"])).toBeTruthy();
  });

  it("copes with a tiny catalog", () => {
    expect(weeklySong(week(0), [])).toBeNull();
    expect(weeklySong(week(0), ["only"])).toBe("only");
  });
});
