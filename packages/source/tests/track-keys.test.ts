import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";
import { fold, normalizeTitle, trackKey } from "@riffover/source/track-keys";

/** The same file the game's tests read (TrackKeysFixtureTests): both sides must agree on every key. */
const fixture = JSON.parse(readFileSync(path.join(import.meta.dirname, "..", "..", "..", "tools", "fixtures", "track-keys.json"), "utf8")) as {
  keys: { artist: string; title: string; durationSec: number; key: string }[];
};

describe("track keys (shared with the game)", () => {
  it.each(fixture.keys)("$artist / $title / $durationSec", ({ artist, title, durationSec, key }) => {
    expect(trackKey(artist, title, durationSec)).toBe(key);
  });

  it("is idempotent", () => {
    const once = normalizeTitle("Song - 2011 Remaster [ft. X]");
    expect(normalizeTitle(once)).toBe(once);
  });

  it("folds text for search", () => {
    expect(fold("Mötley Crüe – Kickstart!")).toBe("motley crue kickstart");
    expect(fold(null)).toBe("");
  });
});
