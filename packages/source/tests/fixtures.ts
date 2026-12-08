import { deflateRawSync } from "node:zlib";

/** Small, made-up files of each kind an upload can hold, built byte by byte: no real charts, no downloads. */

const CRC_TABLE = (() => {
  const t = new Uint32Array(256);
  for (let i = 0; i < 256; i++) {
    let r = i << 24;
    for (let j = 0; j < 8; j++) r = r & 0x80000000 ? (r << 1) ^ 0x04c11db7 : r << 1;
    t[i] = r >>> 0;
  }
  return t;
})();

function crc(bytes: Uint8Array) {
  let c = 0;
  for (const b of bytes) c = ((c << 8) ^ CRC_TABLE[((c >>> 24) ^ b) & 0xff]) >>> 0;
  return c;
}

function oggPage(packet: Uint8Array, { flags, granule, serial, seq }: { flags: number; granule: number; serial: number; seq: number }) {
  const segs: number[] = [];
  let left = packet.length;
  while (left >= 255) {
    segs.push(255);
    left -= 255;
  }
  segs.push(left);
  const page = new Uint8Array(27 + segs.length + packet.length);
  const v = new DataView(page.buffer);
  page.set([0x4f, 0x67, 0x67, 0x53], 0);
  page[4] = 0;
  page[5] = flags;
  v.setUint32(6, granule % 2 ** 32, true);
  v.setUint32(10, Math.floor(granule / 2 ** 32), true);
  v.setUint32(14, serial, true);
  v.setUint32(18, seq, true);
  page[26] = segs.length;
  page.set(segs, 27);
  page.set(packet, 27 + segs.length);
  v.setUint32(22, crc(page), true);
  return page;
}

const concat = (parts: Uint8Array[]) => {
  const out = new Uint8Array(parts.reduce((n, p) => n + p.length, 0));
  let o = 0;
  for (const p of parts) {
    out.set(p, o);
    o += p.length;
  }
  return out;
};

/** An Ogg stream with Vorbis headers and one page of (fake) audio ending at `seconds`. `codec: "opus"` makes an Ogg Opus header instead. */
export function makeOgg({ seconds = 3, sampleRate = 44100, channels = 2, codec = "vorbis" as "vorbis" | "opus" } = {}) {
  const serial = 1234;
  const ident = new Uint8Array(30);
  const iv = new DataView(ident.buffer);
  if (codec === "vorbis") {
    ident.set([0x01, ...new TextEncoder().encode("vorbis")], 0);
    iv.setUint32(7, 0, true);
    ident[11] = channels;
    iv.setUint32(12, sampleRate, true);
    ident[28] = 0xb8;
    ident[29] = 1;
  } else {
    ident.set(new TextEncoder().encode("OpusHead"), 0);
  }
  const comment = concat([new Uint8Array([0x03]), new TextEncoder().encode("vorbis"), new Uint8Array(20)]);
  const audio = new Uint8Array(400).map((_, i) => (i * 37) & 0xff);
  return concat([
    oggPage(ident, { flags: 0x02, granule: 0, serial, seq: 0 }),
    oggPage(comment, { flags: 0, granule: 0, serial, seq: 1 }),
    oggPage(audio, { flags: 0x04, granule: Math.round(seconds * sampleRate), serial, seq: 2 }),
  ]);
}

function varlen(n: number) {
  const bytes = [n & 0x7f];
  while ((n >>= 7)) bytes.unshift((n & 0x7f) | 0x80);
  return bytes;
}

export type MidiTrack = { name?: string; notes?: number[]; texts?: string[]; tempo?: number };

/** A format-1 MIDI file from tracks: each a name, note-ons at the given note numbers (one after another), text events and a tempo in BPM. */
export function makeMidiTracks(tracks: MidiTrack[]) {
  const chunks = tracks.map((t) => {
    const events: number[] = [];
    if (t.name) {
      const name = new TextEncoder().encode(t.name);
      events.push(0, 0xff, 0x03, name.length, ...name);
    }
    if (t.tempo) {
      const us = Math.round(60_000_000 / t.tempo);
      events.push(0, 0xff, 0x51, 3, (us >> 16) & 0xff, (us >> 8) & 0xff, us & 0xff);
    }
    for (const text of t.texts ?? []) {
      const b = new TextEncoder().encode(text);
      events.push(0, 0xff, 0x01, b.length, ...b);
    }
    for (const n of t.notes ?? []) {
      events.push(...varlen(240), 0x90, n, 100);
      events.push(...varlen(120), 0x80, n, 0);
    }
    events.push(0, 0xff, 0x2f, 0);
    const track = new Uint8Array(8 + events.length);
    track.set(new TextEncoder().encode("MTrk"), 0);
    new DataView(track.buffer).setUint32(4, events.length);
    track.set(events, 8);
    return track;
  });
  const header = new Uint8Array(14);
  const hv = new DataView(header.buffer);
  header.set(new TextEncoder().encode("MThd"), 0);
  hv.setUint32(4, 6);
  hv.setUint16(8, 1);
  hv.setUint16(10, tracks.length);
  hv.setUint16(12, 480);
  return concat([header, ...chunks]);
}

/** A notes.mid with a "PART GUITAR" track holding note-ons at the given note numbers. */
export function makeMidi(notes: number[] = [96, 97, 98, 60]) {
  return makeMidiTracks([{ name: "PART GUITAR", notes }]);
}

/** A notes.chart: [Song] with a name and artist, a tempo, and instrument sections of `N lane 0` lines. */
export function makeDotChart({ name = "Feelings", artist = "Sectoid", bpm = 120, tracks = { ExpertSingle: [0, 1, 2, 7] } as Record<string, number[]> } = {}) {
  const lines = ["[Song]", "{", `  Name = "${name}"`, `  Artist = "${artist}"`, "  Resolution = 192", "  Offset = 0", "}", "[SyncTrack]", "{", "  0 = TS 4", `  0 = B ${bpm * 1000}`, "}", "[Events]", "{", '  0 = E "section Intro"', "}"];
  for (const [section, lanes] of Object.entries(tracks)) {
    lines.push(`[${section}]`, "{");
    lanes.forEach((lane, i) => lines.push(`  ${(i + 1) * 192} = N ${lane} 0`));
    lines.push("}");
  }
  return text(lines.join("\r\n"));
}

/** A song.ini under [song]. */
export function makeSongIni(values: Record<string, string | number> = { name: "Feelings", artist: "Sectoid", album: "Demo Tape", charter: "Jo", song_length: 184000, diff_guitar: 3, diff_drums: -1, delay: 120 }) {
  return text(["[song]", ...Object.entries(values).map(([k, v]) => `${k} = ${v}`)].join("\n"));
}

/** A .sng (the community SngFileFormat) of the given files and metadata, masked the way the spec says. */
export function makeSng(metadata: [string, string][], files: { name: string; data: Uint8Array }[], mask = new Uint8Array(16).map((_, i) => (i * 29 + 7) & 0xff)) {
  const enc = new TextEncoder();
  const out: number[] = [];
  const u64 = (n: number) => {
    const b = new Uint8Array(8);
    new DataView(b.buffer).setBigUint64(0, BigInt(n), true);
    return [...b];
  };
  const i32 = (n: number) => {
    const b = new Uint8Array(4);
    new DataView(b.buffer).setInt32(0, n, true);
    return [...b];
  };
  const meta: number[] = [...u64(metadata.length)];
  for (const [k, v] of metadata) {
    const kb = enc.encode(k);
    const vb = enc.encode(v);
    meta.push(...i32(kb.length), ...kb, ...i32(vb.length), ...vb);
  }
  const names = files.map((f) => enc.encode(f.name));
  const indexLen = 8 + names.reduce((n, nb) => n + 1 + nb.length + 16, 0);
  const dataStart = 6 + 4 + 16 + 8 + meta.length + 8 + indexLen + 8;
  out.push(...enc.encode("SNGPKG"), ...i32(1), ...mask, ...u64(meta.length), ...meta, ...u64(indexLen), ...u64(files.length));
  let offset = dataStart;
  files.forEach((f, k) => {
    out.push(names[k].length, ...names[k], ...u64(f.data.length), ...u64(offset));
    offset += f.data.length;
  });
  out.push(...u64(files.reduce((n, f) => n + f.data.length, 0)));
  const masked = files.map((f) => f.data.map((b, i) => b ^ mask[i & 15] ^ (i & 0xff)));
  return concat([Uint8Array.from(out), ...masked]);
}

const ZIP_CRC = (() => {
  const t = new Uint32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    t[n] = c >>> 0;
  }
  return t;
})();

function zipCrc(b: Uint8Array) {
  let c = 0xffffffff;
  for (const x of b) c = ZIP_CRC[(c ^ x) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}

/**
 * A zip of the given files: deflated when `deflate` is set (with node's zlib), stored otherwise. `mode` sets Unix
 * mode bits (0o120777 for a link); `size` overrides the declared uncompressed size (a lie, for bomb tests).
 */
export function makeZip(files: { path: string; data: Uint8Array; deflate?: boolean; mode?: number; size?: number }[]) {
  const enc = new TextEncoder();
  const parts: Uint8Array[] = [];
  const central: Uint8Array[] = [];
  let offset = 0;
  for (const f of files) {
    const name = enc.encode(f.path);
    const body = f.deflate ? new Uint8Array(deflateRawSync(f.data)) : f.data;
    const crc = zipCrc(f.data);
    const size = f.size ?? f.data.length;
    const local = new Uint8Array(30 + name.length);
    const lv = new DataView(local.buffer);
    lv.setUint32(0, 0x04034b50, true);
    lv.setUint16(4, 20, true);
    lv.setUint16(6, 0x800, true);
    lv.setUint16(8, f.deflate ? 8 : 0, true);
    lv.setUint32(14, crc, true);
    lv.setUint32(18, body.length, true);
    lv.setUint32(22, size, true);
    lv.setUint16(26, name.length, true);
    local.set(name, 30);
    const c = new Uint8Array(46 + name.length);
    const cv = new DataView(c.buffer);
    cv.setUint32(0, 0x02014b50, true);
    cv.setUint16(4, f.mode ? (3 << 8) | 20 : 20, true);
    cv.setUint16(6, 20, true);
    cv.setUint16(8, 0x800, true);
    cv.setUint16(10, f.deflate ? 8 : 0, true);
    cv.setUint32(16, crc, true);
    cv.setUint32(20, body.length, true);
    cv.setUint32(24, size, true);
    cv.setUint16(28, name.length, true);
    cv.setUint32(38, f.mode ? (f.mode << 16) >>> 0 : 0, true);
    cv.setUint32(42, offset, true);
    c.set(name, 46);
    parts.push(local, body);
    central.push(c);
    offset += local.length + body.length;
  }
  const cdSize = central.reduce((n, c) => n + c.length, 0);
  const eocd = new Uint8Array(22);
  const ev = new DataView(eocd.buffer);
  ev.setUint32(0, 0x06054b50, true);
  ev.setUint16(8, files.length, true);
  ev.setUint16(10, files.length, true);
  ev.setUint32(12, cdSize, true);
  ev.setUint32(16, offset, true);
  return concat([...parts, ...central, eocd]);
}

/** A song folder's files: song.ini, notes.mid (guitar and drums with Expert+), and optionally Ogg stems. */
export function songFolder({ audio = false } = {}) {
  const files: { name: string; data: Uint8Array }[] = [
    { name: "song.ini", data: makeSongIni() },
    {
      name: "notes.mid",
      data: makeMidiTracks([
        { tempo: 150 },
        { name: "PART GUITAR", notes: [96, 97, 98, 60] },
        { name: "PART DRUMS", notes: [96, 97, 95, 95, 84] },
      ]),
    },
  ];
  if (audio) files.push({ name: "song.ogg", data: makeOgg({ seconds: 5 }) }, { name: "drums_1.ogg", data: makeOgg({ seconds: 5 }) }, { name: "license.txt", data: text("CC BY 4.0\n") });
  return files;
}

export function makePng(width = 64, height = 64) {
  const bytes = new Uint8Array(64);
  bytes.set([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a], 0);
  const v = new DataView(bytes.buffer);
  v.setUint32(8, 13);
  bytes.set(new TextEncoder().encode("IHDR"), 12);
  v.setUint32(16, width);
  v.setUint32(20, height);
  return bytes;
}

export const text = (s: string) => new TextEncoder().encode(s);
