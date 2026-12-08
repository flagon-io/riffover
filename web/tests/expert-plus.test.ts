import { describe, expect, it } from "vitest";
import { chartStats, difficultiesOf, difficultyLabel } from "@riffover/source/chart-stats";
import { difficultyRange } from "@/lib/explore/norms";

/** A one-track notes.mid: the named track with a note-on/off per key. */
function midi(track: string, keys: number[]) {
  const name = new TextEncoder().encode(track);
  const ev: number[] = [0, 0xff, 0x03, name.length, ...name];
  for (const k of keys) ev.push(0x60, 0x90, k, 100, 0x30, 0x80, k, 0);
  ev.push(0, 0xff, 0x2f, 0);
  const out = new Uint8Array(14 + 8 + ev.length);
  const v = new DataView(out.buffer);
  out.set(new TextEncoder().encode("MThd"), 0);
  v.setUint32(4, 6);
  v.setUint16(8, 1);
  v.setUint16(10, 1);
  v.setUint16(12, 480);
  out.set(new TextEncoder().encode("MTrk"), 14);
  v.setUint32(18, ev.length);
  out.set(ev, 22);
  return out;
}

describe("Expert+", () => {
  it("is drums with 2x kicks: Expert plus the note-95 kicks", () => {
    const parts = chartStats(midi("PART DRUMS", [96, 97, 98, 95, 95, 84]), "mid");
    expect(parts).toEqual({ drums: { hard: 1, expert: 3, expert_plus: 5 } });
    expect(difficultiesOf(parts)).toEqual(["hard", "expert", "expert_plus"]);
  });

  it("isn't a guitar difficulty (note 95 there is something else)", () => {
    expect(chartStats(midi("PART GUITAR", [96, 95]), "mid")).toEqual({ guitar: { expert: 1 } });
  });

  it("reads as Expert+ in ranges", () => {
    expect(difficultyLabel("expert_plus")).toBe("Expert+");
    expect(difficultyRange(["easy", "medium", "hard", "expert", "expert_plus"])).toBe("Easy–Expert+");
    expect(difficultyRange(["expert_plus"])).toBe("Expert+ only");
    expect(difficultyRange(["hard", "expert_plus"])).toBe("Hard, Expert+");
  });
});
