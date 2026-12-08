import { describe, expect, it } from "vitest";
import { chartSummary } from "@riffover/source/chart-stats";
import { readDotChart } from "@riffover/source/formats/dotchart";
import { analyzePackage, stemsOf } from "@riffover/source/formats/folder";
import { parseSongIni, songMeta } from "@riffover/source/formats/ini";
import { readMidiChart } from "@riffover/source/formats/midi";
import { readSng } from "@riffover/source/formats/sng";
import { songSummary } from "@/lib/explore/song-summary";
import { checkChart, checkFile, checkPackage, checkSongIni, serverInflate } from "@/lib/explore/validate";
import { makeDotChart, makeMidi, makeMidiTracks, makeOgg, makePng, makeSng, makeSongIni, makeZip, songFolder, text } from "@riffover/source/tests/fixtures";

const iniPairs: [string, string][] = [
  ["name", "Feelings"],
  ["artist", "Sectoid"],
  ["charter", "Jo"],
  ["song_length", "184000"],
];
const zipOf = (files: { name: string; data: Uint8Array }[], prefix = "", deflate = false) => makeZip(files.map((f) => ({ path: prefix + f.name, data: f.data, deflate })));

describe("notes.mid", () => {
  it("reads every part the game plays, by track name", () => {
    const s = readMidiChart(
      makeMidiTracks([
        { tempo: 128 },
        { name: "PART GUITAR", notes: [96, 97, 60] },
        { name: "PART BASS", notes: [84, 85] },
        { name: "PART RHYTHM", notes: [72] },
        { name: "PART KEYS", notes: [96] },
        { name: "PART DRUMS", notes: [96, 101, 60] },
        { name: "PART VOCALS", notes: [60, 61, 62] },
      ]),
    );
    expect(s.parts).toEqual({ guitar: { easy: 1, expert: 2 }, bass: { hard: 2 }, rhythm: { medium: 1 }, keys: { expert: 1 }, drums: { easy: 1, expert: 2 } });
    expect(s.bpm).toBe(128);
  });

  it("has Expert+ for drums with the double kick (note 95)", () => {
    const s = readMidiChart(makeMidiTracks([{ name: "PART DRUMS", notes: [96, 97, 95, 95] }]));
    expect(s.parts.drums).toEqual({ expert: 2, expert_plus: 4 });
  });

  it("counts open notes only with [ENHANCED_OPENS], and reads a file without PART tracks as guitar", () => {
    expect(readMidiChart(makeMidiTracks([{ name: "PART GUITAR", notes: [95, 96], texts: ["[ENHANCED_OPENS]"] }])).parts.guitar).toEqual({ expert: 2 });
    expect(readMidiChart(makeMidiTracks([{ name: "PART GUITAR", notes: [95, 96] }])).parts.guitar).toEqual({ expert: 1 });
    expect(readMidiChart(makeMidiTracks([{ notes: [60, 61] }, { notes: [96] }])).parts).toEqual({ guitar: { easy: 2, expert: 1 } });
  });

  it("takes T1 GEMS, then PART GUITAR COOP, for guitar", () => {
    expect(readMidiChart(makeMidiTracks([{ name: "PART GUITAR COOP", notes: [96] }])).parts.guitar).toEqual({ expert: 1 });
    expect(readMidiChart(makeMidiTracks([{ name: "T1 GEMS", notes: [84] }, { name: "PART GUITAR COOP", notes: [96] }])).parts.guitar).toEqual({ hard: 1 });
  });

  it("refuses MIDI with nothing to play, truncated MIDI and non-MIDI", () => {
    expect(() => readMidiChart(makeMidiTracks([{ name: "PART VOCALS", notes: [60] }]))).toThrow(/no part Riffover can play/);
    expect(() => readMidiChart(makeMidi([30, 31]))).toThrow(/no part/);
    const bytes = makeMidi();
    expect(() => readMidiChart(bytes.subarray(0, bytes.length - 6))).toThrow();
    expect(() => readMidiChart(text("not midi"))).toThrow(/MThd/);
  });
});

describe("notes.chart", () => {
  it("reads parts from the instrument sections, the tempo and Expert+ (N 32)", () => {
    const s = readDotChart(
      makeDotChart({ bpm: 140, tracks: { ExpertSingle: [0, 1, 2, 7, 5, 6], HardDoubleBass: [0, 1], ExpertKeyboard: [3], ExpertDrums: [0, 1, 32, 5], ExpertGHLGuitar: [0, 1] } }),
    );
    // Lanes 5 and 6 on guitar are modifiers, not notes; 6-fret tracks are skipped.
    expect(s.parts).toEqual({ guitar: { expert: 4 }, bass: { hard: 2 }, keys: { expert: 1 }, drums: { expert: 3, expert_plus: 4 } });
    expect(s.bpm).toBe(140);
  });

  it("refuses text that isn't a .chart, and a .chart with no playable part", () => {
    expect(() => readDotChart(text("hello"))).toThrow(/\[Song\] or \[SyncTrack\]/);
    expect(() => readDotChart(makeDotChart({ tracks: { ExpertVocals: [0] } }))).toThrow(/no part/);
  });

  it("is checked as an upload, and summarized for listings", () => {
    expect(checkChart(makeDotChart(), "chart")).toMatchObject({ ok: true, summary: expect.stringContaining("notes.chart: guitar (Expert)") });
    expect(checkChart(text("[Song]\n{\n}\n"), "chart")).toMatchObject({ ok: false });
    expect(chartSummary(makeDotChart(), "chart")?.parts).toEqual({ guitar: { expert: 4 } });
  });

  it("reads UTF-16 files", () => {
    const utf8 = new TextDecoder().decode(makeDotChart());
    const u16 = new Uint8Array(2 + utf8.length * 2);
    u16.set([0xff, 0xfe]);
    for (let i = 0; i < utf8.length; i++) u16[2 + i * 2] = utf8.charCodeAt(i);
    expect(readDotChart(u16).parts.guitar).toEqual({ expert: 4 });
  });
});

describe("song.ini", () => {
  it("reads the metadata the form fills in from", () => {
    const meta = songMeta(parseSongIni(makeSongIni()));
    expect(meta).toMatchObject({ title: "Feelings", artist: "Sectoid", album: "Demo Tape", charter: "Jo", durationSec: 184, delayMs: 120, ratings: { guitar: 3 } });
    expect(meta.ratings.drums).toBeUndefined();
  });

  it("ignores case, takes the first value, skips other sections and strips rich-text tags", () => {
    const meta = songMeta(parseSongIni(text("[Song]\nNAME = <color=#ff0000>Red</color> Song\nname = second\nfrets = Old Charter\nriffover_origin = generated\n[other]\nartist = nope\n")));
    expect(meta).toMatchObject({ title: "Red Song", artist: "", charter: "Old Charter", riffover: { riffover_origin: "generated" } });
  });

  it("is checked as an upload", () => {
    expect(checkSongIni(makeSongIni())).toMatchObject({ ok: true, durationSec: 184 });
    expect(checkSongIni(text("just words"))).toMatchObject({ ok: false });
    expect(checkSongIni(new Uint8Array([0x41, 0, 0, 0x42]))).toMatchObject({ ok: false });
  });
});

describe(".sng packages", () => {
  it("reads the header, metadata and file index, and unmasks the files", async () => {
    const sng = makeSng(iniPairs, songFolder().filter((f) => f.name !== "song.ini"));
    const s = readSng(sng);
    expect(s.metadata).toEqual(iniPairs);
    expect(s.files.map((f) => f.name)).toEqual(["notes.mid"]);
    const r = await checkPackage(sng, "sng");
    expect(r).toMatchObject({ ok: true, hasAudio: false, meta: { title: "Feelings", charter: "Jo" }, durationSec: 184 });
    if (r.ok) expect(r.analysis?.summary.parts).toEqual({ guitar: { expert: 3, easy: 1 }, drums: { expert: 2, hard: 1, expert_plus: 4 } });
  });

  it("counts audio inside as an audio upload, and names the stems", async () => {
    const files = songFolder({ audio: true }).filter((f) => f.name !== "song.ini");
    const r = await checkPackage(makeSng(iniPairs, files), "sng");
    expect(r).toMatchObject({ ok: true, hasAudio: true, hasLicenseFile: true });
    if (r.ok) expect(r.analysis?.stems).toEqual(["song", "drums"]);
  });

  it("refuses bad offsets, overlapping files, truncation and a bad header", async () => {
    const good = makeSng(iniPairs, [{ name: "notes.mid", data: makeMidi() }]);
    const s = readSng(good);
    // The file index entry's offset is the last 8 bytes of the index; point it past the end.
    const indexEnd = s.dataStart - 8;
    const bad = good.slice();
    new DataView(bad.buffer).setBigUint64(indexEnd - 8, BigInt(good.length + 100), true);
    expect(await checkPackage(bad, "sng")).toMatchObject({ ok: false, error: expect.stringMatching(/outside the package's file data|past the end/) });

    const overlap = makeSng(iniPairs, [
      { name: "notes.mid", data: makeMidi() },
      { name: "readme.txt", data: text("hi") },
    ]);
    const o = readSng(overlap);
    new DataView(overlap.buffer).setBigUint64(o.dataStart - 8 - 8, BigInt(o.files[0].offset), true);
    expect(await checkPackage(overlap, "sng")).toMatchObject({ ok: false, error: expect.stringMatching(/overlaps/) });

    expect(await checkPackage(good.subarray(0, 40), "sng")).toMatchObject({ ok: false });
    expect(await checkPackage(text("SNGPKX and more"), "sng")).toMatchObject({ ok: false, error: expect.stringMatching(/SNGPKG/) });
  });

  it("refuses executables and paths that leave the folder", async () => {
    expect(await checkPackage(makeSng(iniPairs, [{ name: "notes.mid", data: makeMidi() }, { name: "setup.exe", data: text("MZ") }]), "sng")).toMatchObject({ ok: false, error: expect.stringMatching(/program/) });
    expect(await checkPackage(makeSng(iniPairs, [{ name: "../notes.mid", data: makeMidi() }]), "sng")).toMatchObject({ ok: false, error: expect.stringMatching(/leave/) });
  });
});

describe("zipped song folders", () => {
  it("accepts a folder at the root or in one top-level folder, stored or deflated", async () => {
    for (const zip of [zipOf(songFolder()), zipOf(songFolder(), "Sectoid - Feelings/"), zipOf(songFolder({ audio: true }), "", true)]) {
      const r = await checkPackage(zip, "zip");
      expect(r.ok).toBe(true);
    }
    const r = await checkPackage(zipOf(songFolder({ audio: true }), "Feelings/", true), "zip");
    expect(r).toMatchObject({ ok: true, hasAudio: true, hasLicenseFile: true, meta: { title: "Feelings", album: "Demo Tape" } });
    if (r.ok) expect(r.analysis).toMatchObject({ chart: "mid", stems: ["song", "drums"], cover: false });
  });

  it("prefers notes.mid, and falls back to notes.chart when the MIDI has nothing playable", async () => {
    const both = await analyzePackage(zipOf([{ name: "notes.chart", data: makeDotChart() }, { name: "notes.mid", data: makeMidi() }]), "zip", serverInflate);
    expect(both.chart).toBe("mid");
    const fallback = await analyzePackage(zipOf([{ name: "notes.chart", data: makeDotChart() }, { name: "notes.mid", data: makeMidiTracks([{ name: "PART VOCALS", notes: [60] }]) }]), "zip", serverInflate);
    expect(fallback.chart).toBe("chart");
    // No song.ini: the .chart's [Song] fills in.
    expect(fallback.meta).toMatchObject({ title: "Feelings", artist: "Sectoid" });
  });

  it("takes a zip holding a single .sng", async () => {
    const sng = makeSng(iniPairs, [{ name: "notes.mid", data: makeMidi() }, { name: "album.png", data: makePng() }]);
    const r = await checkPackage(makeZip([{ path: "Feelings.sng", data: sng }]), "zip");
    expect(r).toMatchObject({ ok: true, meta: { title: "Feelings" } });
    if (r.ok) expect(r.analysis?.cover).toBe(true);
  });

  it("refuses path traversal, absolute paths and links", async () => {
    const midi = makeMidi();
    expect(await checkPackage(makeZip([{ path: "../notes.mid", data: midi }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/leave/) });
    expect(await checkPackage(makeZip([{ path: "song/../../notes.mid", data: midi }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/leave/) });
    expect(await checkPackage(makeZip([{ path: "/etc/notes.mid", data: midi }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/absolute/) });
    expect(await checkPackage(makeZip([{ path: "C:/notes.mid", data: midi }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/absolute/) });
    expect(await checkPackage(makeZip([{ path: "notes.mid", data: midi }, { path: "song.ogg", data: text("/etc/passwd"), mode: 0o120777 }]), "zip")).toMatchObject({
      ok: false,
      error: expect.stringMatching(/link/),
    });
  });

  it("refuses too many files, executables and unknown types", async () => {
    const many = Array.from({ length: 65 }, (_, i) => ({ path: `readme${i}.txt`, data: text("x") }));
    expect(await checkPackage(makeZip([{ path: "notes.mid", data: makeMidi() }, ...many]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/more than 64 files/) });
    for (const name of ["setup.exe", "run.bat", "tool.ps1", "lib.dll", "script.js"])
      expect(await checkPackage(makeZip([{ path: "notes.mid", data: makeMidi() }, { path: name, data: text("MZ") }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/program/) });
    expect(await checkPackage(makeZip([{ path: "notes.mid", data: makeMidi() }, { path: "video.mp4", data: text("x") }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/file type/) });
  });

  it("refuses files deeper than one folder, duplicates, mislabeled files and corrupt data", async () => {
    const midi = makeMidi();
    expect(await checkPackage(makeZip([{ path: "a/b/notes.mid", data: midi }, { path: "a/song.ini", data: makeSongIni() }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/one song folder/) });
    expect(await checkPackage(makeZip([{ path: "notes.mid", data: midi }, { path: "x/song.ini", data: makeSongIni() }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/one song folder/) });
    expect(await checkPackage(makeZip([{ path: "notes.mid", data: midi }, { path: "NOTES.MID", data: midi }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/two files/) });
    expect(await checkPackage(makeZip([{ path: "notes.mid", data: midi }, { path: "song.ogg", data: makePng() }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/isn't the kind of file/) });
    const corrupt = makeZip([{ path: "notes.mid", data: midi }]);
    corrupt[40] ^= 0xff;
    expect(await checkPackage(corrupt, "zip")).toMatchObject({ ok: false });
  });

  it("stops a zip bomb at the declared limits, and at the real size when the archive lies", async () => {
    const big = new Uint8Array(3 * 1024 * 1024);
    expect(await checkPackage(makeZip([{ path: "notes.mid", data: big, deflate: true }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/larger than allowed/) });
    // Declares a tiny size but inflates to 3 MB: caught as it decompresses.
    expect(await checkPackage(makeZip([{ path: "notes.mid", data: makeMidi() }, { path: "readme.txt", data: big, deflate: true, size: 10 }]), "zip")).toMatchObject({ ok: false });
  });

  it("needs a chart", async () => {
    expect(await checkPackage(makeZip([{ path: "song.ini", data: makeSongIni() }]), "zip")).toMatchObject({ ok: false, error: expect.stringMatching(/no chart/) });
    expect(await checkPackage(text("not a zip"), "zip")).toMatchObject({ ok: false });
  });
});

describe("listing summaries", () => {
  it("say what a package holds, read from the package", async () => {
    const s = await songSummary([{ role: "package", format: "zip", bytes: zipOf(songFolder({ audio: true })) }], serverInflate);
    expect(s?.contents).toEqual({ format: "zip", chart: "mid", stems: ["song", "drums"], ini: true, cover: false });
    expect(s?.album).toBe("Demo Tape");
  });

  it("read a loose chart with its song.ini", async () => {
    const s = await songSummary(
      [
        { role: "chart", format: "chart", bytes: makeDotChart() },
        { role: "ini", format: "ini", bytes: makeSongIni() },
      ],
      serverInflate,
    );
    expect(s).toMatchObject({ parts: { guitar: { expert: 4 } }, bpm: 120, album: "Demo Tape", delayMs: 120 });
  });

  it("name stems the way the game does", () => {
    expect(stemsOf(["drums_1.ogg", "drums_2.ogg", "vocals_1.opus", "preview.ogg", "Song.OGG", "crowd.mp3", "drums_9.ogg", "x/guitar.ogg"])).toEqual(["song", "drums", "vocals", "crowd"]);
  });

  it("check every role through checkFile", async () => {
    expect(await checkFile("chart", "mid", makeMidi())).toMatchObject({ ok: true });
    expect(await checkFile("ini", "ini", makeSongIni())).toMatchObject({ ok: true });
    expect(await checkFile("package", "zip", zipOf(songFolder()))).toMatchObject({ ok: true });
    expect(await checkFile("song", "ogg", makeOgg())).toMatchObject({ ok: true });
  });
});
