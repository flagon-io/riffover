import { createHash } from "node:crypto";
import * as z from "zod";
import type { FileRole } from "./package";

/**
 * Checks the bytes of an uploaded file: that it's what it claims to be, and that the game could load it.
 * Runs on the server after the browser has put the file in storage; nothing here trusts the file name,
 * the declared type or anything the browser said.
 */

export type FileCheck = { ok: true; durationSec?: number; summary: string } | { ok: false; error: string };

export function sha256Hex(bytes: Uint8Array) {
  return createHash("sha256").update(bytes).digest("hex");
}

export function checkFile(role: FileRole, ext: string, bytes: Uint8Array): FileCheck {
  switch (role) {
    case "chart":
      return ext === "json" ? checkChartJson(bytes) : checkMidiChart(bytes);
    case "song":
    case "guitar":
      return checkOggVorbis(bytes);
    case "cover":
      return checkImage(bytes, ext);
    case "license":
    case "readme":
      return checkText(bytes);
  }
}

/* ---------- MIDI (Frets on Fire notes.mid) ---------- */

/** Frets on Fire's note numbers for each difficulty's five frets. */
const FOF_DIFFICULTIES = [
  { name: "easy", low: 60 },
  { name: "medium", low: 72 },
  { name: "hard", low: 84 },
  { name: "expert", low: 96 },
] as const;

export function checkMidiChart(bytes: Uint8Array): FileCheck {
  try {
    const { noteCounts } = parseMidi(bytes);
    const found = FOF_DIFFICULTIES.filter((d) => {
      let n = 0;
      for (let k = d.low; k < d.low + 5; k++) n += noteCounts[k] ?? 0;
      return n > 0;
    }).map((d) => d.name);
    if (found.length === 0) return { ok: false, error: "The MIDI file has no notes in the Frets on Fire guitar layout (easy 60-64, medium 72-76, hard 84-88, expert 96-100)." };
    return { ok: true, summary: `MIDI chart: ${found.join(", ")}` };
  } catch (e) {
    return { ok: false, error: `The chart isn't a valid MIDI file: ${(e as Error).message}` };
  }
}

/** Walks a Standard MIDI File and counts note-ons per note number. Throws on anything malformed. */
export function parseMidi(bytes: Uint8Array) {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const ascii = (at: number) => String.fromCharCode(bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]);
  if (bytes.length < 14 || ascii(0) !== "MThd") throw new Error("missing MThd header");
  const headerLen = view.getUint32(4);
  if (headerLen < 6) throw new Error("short header");
  const format = view.getUint16(8);
  const trackCount = view.getUint16(10);
  if (format > 2) throw new Error(`unknown format ${format}`);

  const noteCounts: number[] = new Array(128).fill(0);
  let pos = 8 + headerLen;
  let tracks = 0;
  while (pos + 8 <= bytes.length) {
    const type = ascii(pos);
    const len = view.getUint32(pos + 4);
    const start = pos + 8;
    const end = start + len;
    if (end > bytes.length) throw new Error("a track runs past the end of the file");
    if (type === "MTrk") {
      parseTrack(bytes, start, end, noteCounts);
      tracks++;
    }
    pos = end;
  }
  if (tracks === 0) throw new Error("no tracks");
  if (tracks < trackCount) throw new Error(`header says ${trackCount} tracks, found ${tracks}`);
  return { format, tracks, noteCounts };
}

function parseTrack(bytes: Uint8Array, start: number, end: number, noteCounts: number[]) {
  let p = start;
  let running = 0;
  const varlen = () => {
    let v = 0;
    for (let i = 0; i < 4; i++) {
      if (p >= end) throw new Error("truncated event");
      const b = bytes[p++];
      v = (v << 7) | (b & 0x7f);
      if (!(b & 0x80)) return v;
    }
    throw new Error("bad variable-length number");
  };
  const need = (n: number) => {
    if (p + n > end) throw new Error("truncated event");
  };
  while (p < end) {
    varlen(); // delta time
    need(1);
    let status = bytes[p];
    if (status & 0x80) p++;
    else if (running) status = running;
    else throw new Error("data byte without a status");

    if (status === 0xff) {
      need(1);
      const metaType = bytes[p++];
      const len = varlen();
      need(len);
      p += len;
      if (metaType === 0x2f) return; // end of track
    } else if (status === 0xf0 || status === 0xf7) {
      const len = varlen();
      need(len);
      p += len;
    } else if (status >= 0x80 && status < 0xf0) {
      running = status;
      const kind = status & 0xf0;
      const dataLen = kind === 0xc0 || kind === 0xd0 ? 1 : 2;
      need(dataLen);
      if (kind === 0x90 && bytes[p + 1] > 0) noteCounts[bytes[p] & 0x7f]++;
      p += dataLen;
    } else {
      throw new Error(`unexpected status byte 0x${status.toString(16)}`);
    }
  }
}

/* ---------- Riffover chart JSON (docs/chart-format.md) ---------- */

const note = z.object({ t: z.number().finite().min(0), lane: z.number().int().min(0).max(4), len: z.number().finite().min(0).optional() });
const difficulty = z.array(note).max(50_000);
const part = z.object({ easy: difficulty.optional(), medium: difficulty.optional(), hard: difficulty.optional(), expert: difficulty.optional() });
const chartJson = z.object({
  version: z.union([z.literal(1), z.literal(2)]),
  title: z.string().max(500).optional(),
  artist: z.string().max(500).optional(),
  durationSec: z.number().finite().min(0).optional(),
  bpm: z.number().finite().min(0).optional(),
  parts: z.record(z.string(), part).optional(),
  difficulties: part.optional(),
});

export function checkChartJson(bytes: Uint8Array): FileCheck {
  let raw: unknown;
  try {
    raw = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(bytes));
  } catch {
    return { ok: false, error: "The chart isn't valid JSON." };
  }
  const parsed = chartJson.safeParse(raw);
  if (!parsed.success) {
    const first = parsed.error.issues[0];
    return { ok: false, error: `The chart doesn't match the Riffover chart format (${first.path.join(".") || "root"}: ${first.message}).` };
  }
  const parts = { ...parsed.data.parts, ...(parsed.data.difficulties ? { guitar: parsed.data.difficulties } : {}) };
  const notes = Object.values(parts).reduce((n, p) => n + Object.values(p).reduce((m, d) => m + (d?.length ?? 0), 0), 0);
  if (notes === 0) return { ok: false, error: "The chart has no notes." };
  return { ok: true, summary: `Riffover chart v${parsed.data.version}: ${Object.keys(parts).join(", ")}, ${notes} notes` };
}

/* ---------- Ogg Vorbis ---------- */

const CRC_TABLE = (() => {
  const t = new Uint32Array(256);
  for (let i = 0; i < 256; i++) {
    let r = i << 24;
    for (let j = 0; j < 8; j++) r = r & 0x80000000 ? (r << 1) ^ 0x04c11db7 : r << 1;
    t[i] = r >>> 0;
  }
  return t;
})();

function oggCrc(bytes: Uint8Array, start: number, end: number, crcAt: number) {
  let crc = 0;
  for (let i = start; i < end; i++) {
    const b = i >= crcAt && i < crcAt + 4 ? 0 : bytes[i];
    crc = ((crc << 8) ^ CRC_TABLE[((crc >>> 24) ^ b) & 0xff]) >>> 0;
  }
  return crc;
}

const MAX_DURATION_SEC = 20 * 60;

/**
 * Confirms a file is a single Ogg Vorbis stream: every page has the capture pattern and a correct CRC,
 * the first packet is a Vorbis identification header and the second a Vorbis comment header. The length
 * comes from the last page's granule position.
 */
export function checkOggVorbis(bytes: Uint8Array): FileCheck {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  let pos = 0;
  let pages = 0;
  let serial = -1;
  let sampleRate = 0;
  let channels = 0;
  let lastGranule = 0;
  const isVorbisPacket = (at: number, type: number) =>
    bytes[at] === type && String.fromCharCode(...bytes.subarray(at + 1, at + 7)) === "vorbis";

  while (pos < bytes.length) {
    if (pos + 27 > bytes.length) return { ok: false, error: "The audio file ends in the middle of an Ogg page." };
    if (bytes[pos] !== 0x4f || bytes[pos + 1] !== 0x67 || bytes[pos + 2] !== 0x67 || bytes[pos + 3] !== 0x53)
      return { ok: false, error: pages === 0 ? "The audio file isn't an Ogg file." : "The Ogg stream is corrupt (lost the page pattern)." };
    if (bytes[pos + 4] !== 0) return { ok: false, error: "Unsupported Ogg version." };
    const headerType = bytes[pos + 5];
    const granuleLo = view.getUint32(pos + 6, true);
    const granuleHi = view.getUint32(pos + 10, true);
    const pageSerial = view.getUint32(pos + 14, true);
    const segments = bytes[pos + 26];
    if (pos + 27 + segments > bytes.length) return { ok: false, error: "The audio file ends in the middle of an Ogg page." };
    let dataLen = 0;
    for (let i = 0; i < segments; i++) dataLen += bytes[pos + 27 + i];
    const dataStart = pos + 27 + segments;
    const end = dataStart + dataLen;
    if (end > bytes.length) return { ok: false, error: "The audio file ends in the middle of an Ogg page." };
    if (oggCrc(bytes, pos, end, pos + 22) !== view.getUint32(pos + 22, true)) return { ok: false, error: "The Ogg stream is corrupt (a page checksum doesn't match)." };

    if (pages === 0) {
      if (!(headerType & 0x02)) return { ok: false, error: "The Ogg stream doesn't start properly." };
      if (dataLen < 30 || !isVorbisPacket(dataStart, 0x01)) return { ok: false, error: "The Ogg file doesn't contain Vorbis audio (Opus, FLAC and others aren't supported; use Ogg Vorbis)." };
      if (view.getUint32(dataStart + 7, true) !== 0) return { ok: false, error: "Unsupported Vorbis version." };
      channels = bytes[dataStart + 11];
      sampleRate = view.getUint32(dataStart + 12, true);
      if (channels < 1 || channels > 8 || sampleRate < 8000 || sampleRate > 192000) return { ok: false, error: "The Vorbis header has an impossible channel count or sample rate." };
      serial = pageSerial;
    } else {
      if (pageSerial !== serial) return { ok: false, error: "The Ogg file holds more than one stream. Upload a single Vorbis track." };
      if (pages === 1 && !(headerType & 0x01) && !isVorbisPacket(dataStart, 0x03)) return { ok: false, error: "The Vorbis comment header is missing." };
    }
    // A granule of -1 means no packet ends on this page.
    if (!(granuleLo === 0xffffffff && granuleHi === 0xffffffff)) lastGranule = granuleHi * 2 ** 32 + granuleLo;
    pages++;
    pos = end;
  }
  if (pages < 3) return { ok: false, error: "The Ogg file has no audio in it." };
  const durationSec = Math.round((lastGranule / sampleRate) * 1000) / 1000;
  if (!(durationSec > 0)) return { ok: false, error: "The audio has no length." };
  if (durationSec > MAX_DURATION_SEC) return { ok: false, error: `The audio is longer than ${MAX_DURATION_SEC / 60} minutes.` };
  return { ok: true, durationSec, summary: `Ogg Vorbis, ${channels === 1 ? "mono" : channels === 2 ? "stereo" : `${channels} channels`}, ${sampleRate} Hz, ${formatDuration(durationSec)}` };
}

function formatDuration(sec: number) {
  const m = Math.floor(sec / 60);
  const s = Math.floor(sec % 60);
  return `${m}:${String(s).padStart(2, "0")}`;
}

/* ---------- Cover image ---------- */

const MAX_IMAGE_SIDE = 4096;

export function checkImage(bytes: Uint8Array, ext: string): FileCheck {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const png = bytes.length > 33 && [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a].every((b, i) => bytes[i] === b);
  const jpeg = bytes.length > 4 && bytes[0] === 0xff && bytes[1] === 0xd8 && bytes[2] === 0xff;
  if (ext === "png") {
    if (!png) return { ok: false, error: "The cover isn't a PNG image." };
    if (String.fromCharCode(...bytes.subarray(12, 16)) !== "IHDR") return { ok: false, error: "The PNG is missing its header." };
    const w = view.getUint32(16);
    const h = view.getUint32(20);
    if (!w || !h || w > MAX_IMAGE_SIDE || h > MAX_IMAGE_SIDE) return { ok: false, error: `The cover must be at most ${MAX_IMAGE_SIDE}×${MAX_IMAGE_SIDE} pixels.` };
    return { ok: true, summary: `PNG ${w}×${h}` };
  }
  if (ext === "jpg") {
    if (!jpeg) return { ok: false, error: "The cover isn't a JPEG image." };
    if (bytes[bytes.length - 2] !== 0xff || bytes[bytes.length - 1] !== 0xd9) return { ok: false, error: "The JPEG is cut off." };
    return { ok: true, summary: "JPEG" };
  }
  return { ok: false, error: "The cover must be a PNG or JPEG." };
}

/* ---------- License and readme ---------- */

export function checkText(bytes: Uint8Array): FileCheck {
  let text: string;
  try {
    text = new TextDecoder("utf-8", { fatal: true }).decode(bytes);
  } catch {
    return { ok: false, error: "Text files must be plain UTF-8 text." };
  }
  if (text.includes("\u0000")) return { ok: false, error: "Text files must be plain text." };
  if (!text.trim()) return { ok: false, error: "The text file is empty." };
  return { ok: true, summary: `${text.split("\n").length} lines of text` };
}
