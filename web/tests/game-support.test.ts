import { describe, expect, it } from "vitest";
import { gameBuild, gameSupportConfig, gameSupportHeaders } from "@/lib/game-support";

const config = gameSupportConfig(
  { RIFFOVER_GAME_MIN_BUILD: "14", RIFFOVER_GAME_DEPRECATED_AT: "2026-12-10T00:00:00Z", RIFFOVER_GAME_SUNSET: "2027-01-10T00:00:00Z" },
  "https://www.riffover.com",
  "https://docs.example/api#old-game-builds",
);

describe("old game builds", () => {
  it("reads the dev build from the game's User-Agent", () => {
    expect(gameBuild("Riffover/0.1.0-dev.11")).toBe(11);
    expect(gameBuild("Riffover/0.1.0 (local)")).toBeNull();
    expect(gameBuild("curl/8.0")).toBeNull();
    expect(gameBuild(null)).toBeNull();
  });

  it("tells an older build to update, and to which build", () => {
    const h = gameSupportHeaders("Riffover/0.1.0-dev.11", config);
    expect(h.deprecation).toBe(`@${Date.UTC(2026, 11, 10) / 1000}`);
    expect(h.sunset).toBe("Sun, 10 Jan 2027 00:00:00 GMT");
    expect(h["riffover-minimum-build"]).toBe("14");
    expect(h.link).toContain('<https://www.riffover.com/download>; rel="successor-version"');
    expect(h.link).toContain('rel="deprecation"');
  });

  it("says nothing to supported, local or other clients, or when it isn't configured", () => {
    expect(gameSupportHeaders("Riffover/0.1.0-dev.14", config)).toEqual({});
    expect(gameSupportHeaders("Riffover/0.1.0 (local)", config)).toEqual({});
    expect(gameSupportHeaders("curl/8.0", config)).toEqual({});
    expect(gameSupportConfig({})).toBeNull();
    expect(gameSupportConfig({ RIFFOVER_GAME_MIN_BUILD: "soon" })).toBeNull();
  });

  it("dates the deprecation now when no date is set, and leaves Sunset out without one", () => {
    const now = new Date("2026-12-08T12:00:00Z");
    const h = gameSupportHeaders("Riffover/0.1.0-dev.3", gameSupportConfig({ RIFFOVER_GAME_MIN_BUILD: "5" }), now);
    expect(h.deprecation).toBe(`@${now.getTime() / 1000}`);
    expect(h.sunset).toBeUndefined();
  });
});
