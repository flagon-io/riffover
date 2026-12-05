import { describe, expect, it } from "vitest";
import { uploadRequestSchema } from "@/lib/discover/package";
import { checkChartJson, checkImage, checkMidiChart, checkOggVorbis, checkText, sha256Hex } from "@/lib/discover/validate";
import { makeChartJson, makeMidi, makeOgg, makePng, text } from "./fixtures";

describe("Ogg Vorbis check", () => {
  it("accepts a Vorbis stream and reads its length", () => {
    const r = checkOggVorbis(makeOgg({ seconds: 12.5 }));
    expect(r).toMatchObject({ ok: true, durationSec: 12.5 });
  });

  it("rejects Ogg Opus", () => {
    const r = checkOggVorbis(makeOgg({ codec: "opus" }));
    expect(r.ok).toBe(false);
    if (!r.ok) expect(r.error).toMatch(/Vorbis/);
  });

  it("rejects a file that isn't Ogg at all", () => {
    expect(checkOggVorbis(text("ID3 this is an mp3, honest")).ok).toBe(false);
  });

  it("rejects a corrupted page", () => {
    const bytes = makeOgg();
    bytes[bytes.length - 10] ^= 0xff;
    const r = checkOggVorbis(bytes);
    expect(r.ok).toBe(false);
    if (!r.ok) expect(r.error).toMatch(/checksum/);
  });

  it("rejects a truncated file", () => {
    const bytes = makeOgg();
    expect(checkOggVorbis(bytes.subarray(0, bytes.length - 50)).ok).toBe(false);
  });

  it("rejects audio over the length limit", () => {
    expect(checkOggVorbis(makeOgg({ seconds: 60 * 30 })).ok).toBe(false);
  });
});

describe("MIDI chart check", () => {
  it("accepts a Frets on Fire chart and names its difficulties", () => {
    const r = checkMidiChart(makeMidi([96, 97, 60]));
    expect(r).toMatchObject({ ok: true });
    if (r.ok) expect(r.summary).toContain("expert");
  });

  it("rejects a MIDI file with no notes in the guitar layout", () => {
    expect(checkMidiChart(makeMidi([30, 31])).ok).toBe(false);
  });

  it("rejects a file that isn't MIDI", () => {
    expect(checkMidiChart(text("not midi")).ok).toBe(false);
  });

  it("rejects a truncated MIDI file", () => {
    const bytes = makeMidi();
    expect(checkMidiChart(bytes.subarray(0, bytes.length - 6)).ok).toBe(false);
  });
});

describe("chart JSON check", () => {
  it("accepts a version 2 chart", () => {
    expect(checkChartJson(makeChartJson()).ok).toBe(true);
  });

  it("accepts a version 1 chart (difficulties at the top)", () => {
    expect(checkChartJson(text(JSON.stringify({ version: 1, difficulties: { easy: [{ t: 0.5, lane: 0, len: 0 }] } }))).ok).toBe(true);
  });

  it("rejects an empty chart, bad lanes and invalid JSON", () => {
    expect(checkChartJson(text(JSON.stringify({ version: 2, parts: {} }))).ok).toBe(false);
    expect(checkChartJson(text(JSON.stringify({ version: 2, parts: { guitar: { easy: [{ t: 1, lane: 7 }] } } }))).ok).toBe(false);
    expect(checkChartJson(text("{nope"))).toMatchObject({ ok: false });
  });
});

describe("image and text checks", () => {
  it("accepts a PNG and rejects a mislabeled or oversized one", () => {
    expect(checkImage(makePng(), "png").ok).toBe(true);
    expect(checkImage(makePng(), "jpg").ok).toBe(false);
    expect(checkImage(makePng(9000, 10), "png").ok).toBe(false);
  });

  it("accepts UTF-8 text and rejects binary", () => {
    expect(checkText(text("MIT License\n\nCopyright…")).ok).toBe(true);
    expect(checkText(new Uint8Array([0xff, 0xfe, 0x00, 0x41])).ok).toBe(false);
    expect(checkText(text("   ")).ok).toBe(false);
  });

  it("hashes with sha256", () => {
    expect(sha256Hex(text("abc"))).toBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
  });
});

describe("upload request", () => {
  const base = {
    title: "Feelings",
    artist: "Sectoid",
    chartAuthor: "someone",
    license: "mit",
    credit: "\"Feelings\" by Sectoid, MIT License.",
    rightsConfirmed: true,
    licenseConfirmed: true,
    infringementAcknowledged: true,
    chartOrigin: "authored",
    audioRightsConfirmed: true,
    files: [
      { role: "chart", name: "notes.mid", size: 1000 },
      { role: "song", name: "song.ogg", size: 2_000_000 },
      { role: "license", name: "license.txt", size: 1000 },
    ],
  };

  it("accepts a complete package", () => {
    expect(uploadRequestSchema.safeParse(base).success).toBe(true);
  });

  it("accepts a chart-only package without the audio confirmation", () => {
    const r = uploadRequestSchema.safeParse({ ...base, license: "chart-only", audioRightsConfirmed: false, files: [{ role: "chart", name: "chart.json", size: 500 }] });
    expect(r.success).toBe(true);
  });

  it("refuses audio under the chart-only license", () => {
    expect(uploadRequestSchema.safeParse({ ...base, license: "chart-only" }).success).toBe(false);
  });

  it("refuses audio without the rights confirmation or a license file", () => {
    expect(uploadRequestSchema.safeParse({ ...base, audioRightsConfirmed: false }).success).toBe(false);
    expect(uploadRequestSchema.safeParse({ ...base, files: base.files.filter((f) => f.role !== "license") }).success).toBe(false);
  });

  it("refuses a license that isn't on the list", () => {
    expect(uploadRequestSchema.safeParse({ ...base, license: "all-rights-reserved" }).success).toBe(false);
  });

  it("needs a chart, the right file types and sizes under the limits", () => {
    expect(uploadRequestSchema.safeParse({ ...base, files: base.files.filter((f) => f.role !== "chart") }).success).toBe(false);
    expect(uploadRequestSchema.safeParse({ ...base, files: [...base.files.slice(0, 1), { role: "song", name: "song.mp3", size: 100 }, base.files[2]] }).success).toBe(false);
    expect(uploadRequestSchema.safeParse({ ...base, files: [...base.files.slice(0, 1), { role: "song", name: "song.ogg", size: 500 * 1024 * 1024 }, base.files[2]] }).success).toBe(false);
  });

  it("checks the source link is a web address", () => {
    expect(uploadRequestSchema.safeParse({ ...base, sourceUrl: "https://example.com/track/1" }).success).toBe(true);
    expect(uploadRequestSchema.safeParse({ ...base, sourceUrl: "" }).success).toBe(true);
    expect(uploadRequestSchema.safeParse({ ...base, sourceUrl: "javascript:alert(1)" }).success).toBe(false);
    expect(uploadRequestSchema.safeParse({ ...base, sourceUrl: "not a url" }).success).toBe(false);
  });

  it("requires every rights confirmation, and says how the chart was made", () => {
    expect(uploadRequestSchema.safeParse({ ...base, rightsConfirmed: false }).success).toBe(false);
    expect(uploadRequestSchema.safeParse({ ...base, licenseConfirmed: false }).success).toBe(false);
    expect(uploadRequestSchema.safeParse({ ...base, infringementAcknowledged: undefined }).success).toBe(false);
    expect(uploadRequestSchema.safeParse({ ...base, chartOrigin: "ripped" }).success).toBe(false);
    expect(uploadRequestSchema.safeParse({ ...base, chartOrigin: "generated" }).success).toBe(true);
  });
});
