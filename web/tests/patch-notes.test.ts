import { describe, expect, it } from "vitest";
import { numbered, patchNotes } from "@/lib/patch-notes";

const next = { title: "New", summary: "s", groups: [] };
const old = { build: 28, date: "2026-12-25", title: "Old", summary: "s", groups: [] };

describe("patch notes", () => {
  it("reads the game's file", () => {
    expect(patchNotes.length).toBeGreaterThan(0);
    expect(patchNotes.slice(1).every((n) => n.build && n.date)).toBe(true);
  });

  it("numbers the top entry once a build with those notes is out", () => {
    const out = { build: 30, date: "2026-12-30T10:00:00Z", whatsNew: [{ build: 30, title: "New" }] };
    expect(numbered([next, old], out)[0]).toMatchObject({ build: 30, date: out.date });
  });

  it("leaves it unnumbered while the newest build is an older one", () => {
    expect(numbered([next, old], { build: 28, date: "2026-12-25", whatsNew: [{ build: 28, title: "Old" }] })[0].build).toBeUndefined();
    expect(numbered([next, old], { build: 28, date: "2026-12-25" })[0].build).toBeUndefined();
    expect(numbered([next, old], null)).toEqual([next, old]);
  });
});
