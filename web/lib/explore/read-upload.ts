import { type ChartFormat, type ChartParts, chartFormatOf } from "@riffover/source/chart-stats";
import { chartSongPairs, parseChartSections, readDotChart } from "@riffover/source/formats/dotchart";
import { analyzePackage, isAudioFile } from "@riffover/source/formats/folder";
import { parseSongIni, songIniFromPairs, type SongMeta, songMeta } from "@riffover/source/formats/ini";
import { readMidiChart } from "@riffover/source/formats/midi";
import type { Inflate } from "@riffover/source/formats/zip";

/**
 * The upload form's first look at the files someone picked, in the browser: the chart's parts, what a
 * package holds, and the song.ini to fill the form in from. The server reads everything again; this is
 * only so the form can prefill fields and say what it found before anything is sent.
 */

export type UploadPreview =
  | { ok: true; chart: ChartFormat | null; parts: ChartParts | null; bpm: number | null; meta: SongMeta | null; stems: string[]; audioFiles: string[]; names: string[] }
  | { ok: false; error: string };

/** Raw inflate with the browser's DecompressionStream, stopping once the output passes maxSize. */
export const browserInflate: Inflate = async (data, maxSize) => {
  const stream = new Blob([data.slice()]).stream().pipeThrough(new DecompressionStream("deflate-raw"));
  const reader = stream.getReader();
  const chunks: Uint8Array[] = [];
  let total = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    total += value.length;
    if (total > maxSize) {
      await reader.cancel();
      throw new Error("a file is larger than allowed");
    }
    chunks.push(value);
  }
  const out = new Uint8Array(total);
  let o = 0;
  for (const c of chunks) {
    out.set(c, o);
    o += c.length;
  }
  return out;
};

const bytesOf = async (f: File) => new Uint8Array(await f.arrayBuffer());

/** A loose notes.mid or notes.chart. A notes.chart's [Song] Name, Artist, Album and Charter fill in for a missing song.ini. */
export async function previewChart(file: File): Promise<UploadPreview> {
  const format = chartFormatOf(file.name);
  if (!format) return { ok: false, error: "Pick a notes.mid or notes.chart." };
  try {
    const bytes = await bytesOf(file);
    const s = format === "mid" ? readMidiChart(bytes) : readDotChart(bytes);
    let meta: SongMeta | null = null;
    if (format === "chart") {
      const pairs = chartSongPairs(parseChartSections(bytes)).filter(([k]) => ["name", "artist", "album", "charter"].includes(k));
      if (pairs.length) meta = songMeta(songIniFromPairs(pairs));
    }
    return { ok: true, chart: format, parts: s.parts, bpm: s.bpm, meta, stems: [], audioFiles: [], names: [file.name] };
  } catch (e) {
    return { ok: false, error: `This isn't a ${format === "mid" ? "notes.mid" : "notes.chart"} the game can play: ${(e as Error).message}.` };
  }
}

export async function previewIni(file: File): Promise<UploadPreview> {
  const ini = parseSongIni(await bytesOf(file));
  if (!ini.size) return { ok: false, error: "This song.ini has no settings in it." };
  return { ok: true, chart: null, parts: null, bpm: null, meta: songMeta(ini), stems: [], audioFiles: [], names: [file.name] };
}

export async function previewPackage(file: File): Promise<UploadPreview> {
  const ext = file.name.toLowerCase().match(/\.([a-z0-9]+)$/)?.[1];
  if (ext !== "sng" && ext !== "zip") return { ok: false, error: "Pick a .sng, or a .zip of a song folder." };
  try {
    const a = await analyzePackage(await bytesOf(file), ext, browserInflate);
    return { ok: true, chart: a.chart, parts: a.summary.parts, bpm: a.summary.bpm, meta: a.meta, stems: a.stems, audioFiles: a.audioFiles, names: a.names };
  } catch (e) {
    return { ok: false, error: `This ${ext === "sng" ? ".sng" : "zip"} can't be used: ${(e as Error).message}.` };
  }
}

export { isAudioFile };
