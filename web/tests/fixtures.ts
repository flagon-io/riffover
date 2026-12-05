/** Small, made-up files of each kind a package can hold, built byte by byte. */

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

/** A format-1 MIDI file with a "PART GUITAR" track holding note-ons at the given note numbers. */
export function makeMidi(notes: number[] = [96, 97, 98, 60]) {
  const events: number[] = [];
  const name = new TextEncoder().encode("PART GUITAR");
  events.push(0, 0xff, 0x03, name.length, ...name);
  for (const n of notes) {
    events.push(...varlen(240), 0x90, n, 100);
    events.push(...varlen(120), 0x80, n, 0);
  }
  events.push(0, 0xff, 0x2f, 0);
  const track = new Uint8Array(8 + events.length);
  track.set(new TextEncoder().encode("MTrk"), 0);
  new DataView(track.buffer).setUint32(4, events.length);
  track.set(events, 8);
  const header = new Uint8Array(14);
  const hv = new DataView(header.buffer);
  header.set(new TextEncoder().encode("MThd"), 0);
  hv.setUint32(4, 6);
  hv.setUint16(8, 1);
  hv.setUint16(10, 1);
  hv.setUint16(12, 480);
  return concat([header, track]);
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

export function makeChartJson() {
  return new TextEncoder().encode(
    JSON.stringify({ version: 2, title: "Song", artist: "Artist", parts: { guitar: { expert: [{ t: 1.2, lane: 2, len: 0 }] } } }),
  );
}

export const text = (s: string) => new TextEncoder().encode(s);
