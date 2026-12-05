import type { ChartFormat, ChartSummary } from "../chart-stats";
import { chartSongPairs, parseChartSections, readDotChart } from "./dotchart";
import { parseSongIni, type SongIni, songIniFromPairs, type SongMeta, songMeta } from "./ini";
import { readMidiChart } from "./midi";
import { isSng, readSng, sngFileData } from "./sng";
import { type Inflate, isZip, readZipEntries, type ZipEntry, zipEntryData, crc32 } from "./zip";

/**
 * Song folders in the community layout (song.ini, notes.mid or notes.chart, audio stems, album art),
 * whether they arrive as a .zip or packed into a .sng, checked the way game/src/Discover/PackageArchive.cs
 * unpacks them and read the way game/src/Charts/Import/ChartImporter.cs imports them. The archive rules
 * are docs/search-protocol.md's: at most 64 files and 300 MB unpacked, only known file types, no paths
 * that leave the folder, nothing executable.
 */

const MB = 1024 * 1024;
export const MAX_PACKAGE_FILES = 64;
export const MAX_UNPACKED_BYTES = 300 * MB;
const MAX_CHART_BYTES = 2 * MB;

/** File types a song folder may hold, and the largest each may be (the game's PackageArchive.Allowed). */
export const PACKAGE_TYPES: Record<string, number> = {
  ini: 256 * 1024,
  txt: 256 * 1024,
  chart: MAX_CHART_BYTES,
  mid: MAX_CHART_BYTES,
  midi: MAX_CHART_BYTES,
  sng: 200 * MB,
  ogg: 100 * MB,
  opus: 100 * MB,
  mp3: 100 * MB,
  wav: 200 * MB,
  flac: 200 * MB,
  png: 5 * MB,
  jpg: 5 * MB,
  jpeg: 5 * MB,
};

/** Never extracted, never run: one of these rejects the whole package. */
export const EXECUTABLE = new Set(
  "exe dll com bat cmd ps1 psm1 vbs vbe js jse wsf wsh msi msp scr pif lnk url hta cpl jar sh reg appx msix so dylib app apk deb rpm".split(" "),
);

const AUDIO = ["ogg", "opus", "mp3", "wav"];
/** Stems by their reserved names (game/src/Charts/Import/SongStems.cs), in the order a listing names them. */
export const STEM_ORDER = ["song", "guitar", "bass", "rhythm", "keys", "drums", "vocals", "crowd"];

/** An audio file by its name (.ogg, .opus, .mp3, .wav, .flac). */
export const isAudioFile = (name: string) => [...AUDIO, "flac"].includes(extOf(name));

export const extOf = (name: string) => name.toLowerCase().match(/\.([a-z0-9]+)$/)?.[1] ?? "";
const baseName = (path: string) => path.slice(path.lastIndexOf("/") + 1);

/** A file of a song folder: its name in the folder and a way to read it (at most maxSize bytes). */
export type FolderFile = { name: string; size: number; read: (maxSize: number) => Promise<Uint8Array> };

export type FolderOptions = {
  /** Read and check every file (the server), not just the chart and song.ini (the upload form's preview). */
  deep?: boolean;
  /** Checks an audio file's bytes; returns its length in seconds when it can tell, or throws. */
  checkAudio?: (name: string, ext: string, bytes: Uint8Array) => number | null;
};

export type FolderAnalysis = {
  chart: ChartFormat;
  summary: ChartSummary;
  ini: SongIni | null;
  meta: SongMeta | null;
  stems: string[];
  cover: boolean;
  names: string[];
  /** Every audio file in it, stem or not (preview.ogg counts): any at all makes it an upload with audio. */
  audioFiles: string[];
  durationSec: number | null;
};

/** Stem names present in a folder's top-level file names: drums_1…drums_4 count as drums, vocals_1/2 as vocals; preview is skipped. */
export function stemsOf(names: string[]): string[] {
  const found = new Set<string>();
  for (const n of names) {
    if (n.includes("/")) continue;
    const ext = extOf(n);
    if (!AUDIO.includes(ext)) continue;
    const stem = n.slice(0, -(ext.length + 1)).toLowerCase();
    const m = stem.match(/^(drums|vocals)_(\d)$/);
    const key = m && Number(m[2]) >= 1 && Number(m[2]) <= (m[1] === "drums" ? 4 : 2) ? m[1] : stem;
    if (STEM_ORDER.includes(key)) found.add(key);
  }
  return STEM_ORDER.filter((s) => found.has(s));
}

function magicOk(ext: string, b: Uint8Array) {
  const s = (from: number, n: number) => String.fromCharCode(...b.subarray(from, from + n));
  switch (ext) {
    case "ogg":
    case "opus":
      return s(0, 4) === "OggS";
    case "mp3":
      return s(0, 3) === "ID3" || (b[0] === 0xff && (b[1] & 0xe0) === 0xe0);
    case "wav":
      return s(0, 4) === "RIFF" && s(8, 4) === "WAVE";
    case "flac":
      return s(0, 4) === "fLaC";
    case "png":
      return [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a].every((x, i) => b[i] === x);
    case "jpg":
    case "jpeg":
      return b[0] === 0xff && b[1] === 0xd8 && b[2] === 0xff;
    default:
      return true;
  }
}

const find = (files: FolderFile[], name: string) =>
  files.find((f) => f.name.toLowerCase() === name) ?? files.find((f) => baseName(f.name).toLowerCase() === name);

/** Reads a song folder's chart, song.ini and stems; with `deep`, reads and checks every file too. Throws (with a reason) when the game couldn't import it. */
export async function analyzeFolder(files: FolderFile[], opts: FolderOptions = {}): Promise<FolderAnalysis> {
  const mid = find(files, "notes.mid");
  const dot = find(files, "notes.chart");
  if (!mid && !dot) throw new Error("it has no chart (notes.mid or notes.chart)");

  let chart: ChartFormat = "mid";
  let summary: ChartSummary | null = null;
  let chartPairs: [string, string][] = [];
  let midError: Error | null = null;
  if (mid) {
    try {
      summary = readMidiChart(await mid.read(MAX_CHART_BYTES));
    } catch (e) {
      midError = e as Error;
    }
  }
  if (dot) {
    const bytes = await dot.read(MAX_CHART_BYTES);
    try {
      const sections = parseChartSections(bytes);
      chartPairs = chartSongPairs(sections);
      // notes.mid wins when there are both (as in the game); notes.chart is used when the MIDI has nothing playable.
      if (!summary) {
        summary = readDotChart(bytes);
        chart = "chart";
      }
    } catch (e) {
      if (!summary) throw new Error(`notes.chart: ${(e as Error).message}${midError ? `; notes.mid: ${midError.message}` : ""}`);
      if (opts.deep) throw new Error(`notes.chart: ${(e as Error).message}`);
    }
  }
  if (!summary) throw new Error(`notes.mid: ${midError?.message ?? "it can't be read"}`);

  const iniFile = find(files, "song.ini");
  let ini: SongIni | null = iniFile ? parseSongIni(await iniFile.read(PACKAGE_TYPES.ini)) : null;
  if (!ini && chartPairs.length) {
    // No song.ini: the .chart's own [Song] Name, Artist, Album and Charter, as the game falls back to.
    const fromChart = songIniFromPairs(chartPairs.filter(([k]) => ["name", "artist", "album", "charter"].includes(k)));
    ini = fromChart.size ? fromChart : null;
  }
  const meta = ini ? songMeta(ini) : null;

  const names = files.map((f) => f.name);
  const stems = stemsOf(names);
  const audioFiles = names.filter(isAudioFile);
  const cover = names.some((n) => /^album\.(png|jpe?g)$/i.test(n));

  let durationSec = meta?.durationSec ?? null;
  if (opts.deep) {
    let audioLength: number | null = null;
    for (const f of files) {
      const ext = extOf(f.name);
      const bytes = await f.read(PACKAGE_TYPES[ext] ?? 0);
      if (!magicOk(ext, bytes)) throw new Error(`${f.name} isn't the kind of file its name says`);
      if (AUDIO.includes(ext) || ext === "flac") {
        const len = opts.checkAudio ? wrap(f.name, () => opts.checkAudio!(f.name, ext, bytes)) : null;
        const stem = f.name.slice(0, -(ext.length + 1)).toLowerCase();
        if (len && (stem === "song" || audioLength === null)) audioLength = len;
      }
    }
    if (!durationSec && audioLength) durationSec = audioLength;
  }

  return { chart, summary: { ...summary, ...(meta?.album ? { album: meta.album } : {}), ...(meta?.delayMs ? { delayMs: meta.delayMs } : {}) }, ini, meta, stems, cover, names, audioFiles, durationSec };
}

function wrap<T>(name: string, fn: () => T): T {
  try {
    return fn();
  } catch (e) {
    throw new Error(`${name}: ${(e as Error).message}`);
  }
}

/** Checks one name in a package: a plain relative path of known type. Throws for what rejects the package; false for what's merely skipped. */
function checkName(path: string) {
  if (path.startsWith("/") || /^[a-zA-Z]:/.test(path) || path.includes("\0")) throw new Error(`${path} has an absolute path`);
  const parts = path.split("/");
  if (parts.some((p) => p === "" || p === "." || p === "..")) throw new Error(`${path} tries to leave the song folder`);
  const name = parts[parts.length - 1];
  const ext = extOf(name);
  if (EXECUTABLE.has(ext)) throw new Error(`it contains a program (${name}), which is never allowed`);
  if (!(ext in PACKAGE_TYPES) || name.startsWith(".")) throw new Error(`${name} isn't a file type a song folder holds (song.ini, notes.mid, notes.chart, audio, album art or .txt)`);
  if (/[<>:"|?*\u0000-\u001f]/.test(name) || name.length > 100) throw new Error(`${name} has a name Windows can't use`);
  return parts;
}

/**
 * A zip's files as a song folder, after the archive checks: the folder at the root or inside one top-level
 * folder and nothing deeper, no links, no duplicates, the limits. Throws (with a reason) for anything else.
 */
export function zipFolder(bytes: Uint8Array, inflate: Inflate, verifyCrc = true): FolderFile[] {
  if (!isZip(bytes)) throw new Error("it isn't a zip file");
  const entries = readZipEntries(bytes, MAX_PACKAGE_FILES * 4).filter((e) => !e.isDir);
  if (entries.length > MAX_PACKAGE_FILES) throw new Error(`it has more than ${MAX_PACKAGE_FILES} files`);
  if (entries.reduce((n, e) => n + e.size, 0) > MAX_UNPACKED_BYTES) throw new Error("it unpacks to more than 300 MB");
  const planned: { e: ZipEntry; parts: string[] }[] = [];
  for (const e of entries) {
    if ((e.unixMode & 0xf000) === 0xa000) throw new Error(`${e.path} is a link, which isn't allowed`);
    planned.push({ e, parts: checkName(e.path) });
  }
  const tops = new Set(planned.map((p) => (p.parts.length > 1 ? p.parts[0].toLowerCase() : "")));
  const strip = tops.size === 1 && !tops.has("") ? 1 : 0;
  const seen = new Set<string>();
  let unpacked = 0;
  return planned.map(({ e, parts }) => {
    if (parts.length - strip !== 1) throw new Error("its files aren't in one song folder (put them at the top of the zip, or in one folder)");
    const name = parts[parts.length - 1];
    if (seen.has(name.toLowerCase())) throw new Error(`it has two files named ${name}`);
    seen.add(name.toLowerCase());
    const limit = PACKAGE_TYPES[extOf(name)];
    if (e.size > limit) throw new Error(`${name} is larger than allowed`);
    return {
      name,
      size: e.size,
      read: async (max: number) => {
        const data = await zipEntryData(bytes, e, inflate, Math.min(max || limit, limit));
        unpacked += data.length;
        if (unpacked > MAX_UNPACKED_BYTES) throw new Error("it unpacks to more than 300 MB");
        if (verifyCrc && crc32(data) !== e.crc32) throw new Error(`${name} is corrupt (its checksum doesn't match)`);
        return data;
      },
    };
  });
}

/** A .sng's files as a song folder, with its metadata as song.ini. Throws (with a reason) for a malformed package. */
export function sngFolder(bytes: Uint8Array): { files: FolderFile[]; ini: SongIni } {
  const sng = readSng(bytes);
  if (sng.files.length > MAX_PACKAGE_FILES) throw new Error(`it has more than ${MAX_PACKAGE_FILES} files`);
  if (sng.files.reduce((n, f) => n + f.size, 0) > MAX_UNPACKED_BYTES) throw new Error("it unpacks to more than 300 MB");
  const seen = new Set<string>();
  const files = sng.files.map((entry) => {
    checkName(entry.name);
    if (extOf(entry.name) === "sng") throw new Error("a .sng can't hold another .sng");
    if (seen.has(entry.name.toLowerCase())) throw new Error(`it has two files named ${entry.name}`);
    seen.add(entry.name.toLowerCase());
    const limit = PACKAGE_TYPES[extOf(entry.name)];
    if (entry.size > limit) throw new Error(`${entry.name} is larger than allowed`);
    return { name: entry.name, size: entry.size, read: async () => sngFileData(bytes, sng, entry) };
  });
  return { files, ini: songIniFromPairs(sng.metadata) };
}

export type PackageAnalysis = FolderAnalysis & { format: "sng" | "zip" };

/** Checks and reads an uploaded .sng or .zip. A zip may hold a song folder or a single .sng. Throws (with a reason). */
export async function analyzePackage(bytes: Uint8Array, format: "sng" | "zip", inflate: Inflate, opts: FolderOptions = {}): Promise<PackageAnalysis> {
  if (format === "sng") {
    if (!isSng(bytes)) throw new Error("it isn't a .sng file (no SNGPKG header)");
    const { files, ini } = sngFolder(bytes);
    // The metadata is the .sng's song.ini.
    const withIni: FolderFile[] = files.some((f) => f.name.toLowerCase() === "song.ini")
      ? files
      : [...files, { name: "song.ini", size: 0, read: async () => new TextEncoder().encode(["[song]", ...[...ini].map(([k, v]) => `${k} = ${v}`)].join("\n")) }];
    const a = await analyzeFolder(withIni, opts);
    return { ...a, ini: a.ini?.size ? a.ini : null, names: files.map((f) => f.name), format };
  }
  const files = zipFolder(bytes, inflate, !!opts.deep);
  const inner = files.filter((f) => extOf(f.name) === "sng");
  if (inner.length && !files.some((f) => /^notes\.(mid|chart)$/i.test(f.name))) {
    if (inner.length > 1) throw new Error("it holds more than one .sng; upload one song at a time");
    const sng = await analyzePackage(await inner[0].read(PACKAGE_TYPES.sng), "sng", inflate, opts);
    return { ...sng, names: files.map((f) => f.name), format };
  }
  if (opts.deep) for (const f of inner) await analyzePackage(await f.read(PACKAGE_TYPES.sng), "sng", inflate, opts);
  return { ...(await analyzeFolder(files, opts)), format };
}
