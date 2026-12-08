import { createReadStream } from "node:fs";

/**
 * A song folder as a zip, written the same way every time: files in name order, stored (audio and art are
 * already compressed), one fixed timestamp, no extras. The same files give the same bytes, so the song
 * server can list the zip's size and sha256 and build it again for each download without keeping a copy.
 */

export type ZipInput = { name: string; path: string; size: number; crc32: number };

const TABLE = (() => {
  const t = new Uint32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    t[n] = c >>> 0;
  }
  return t;
})();

/** CRC-32 kept across chunks: start with crc32Update(0xffffffff, …) and finish with crc32Final. */
export function crc32Update(crc: number, chunk: Uint8Array) {
  let c = crc;
  for (let i = 0; i < chunk.length; i++) c = TABLE[(c ^ chunk[i]) & 0xff] ^ (c >>> 8);
  return c >>> 0;
}
export const crc32Final = (crc: number) => (crc ^ 0xffffffff) >>> 0;

const DOS_DATE = (0 << 9) | (1 << 5) | 1; // 1980-01-01
const UTF8 = 0x0800;

function localHeader(name: Uint8Array, f: ZipInput) {
  const b = new Uint8Array(30 + name.length);
  const v = new DataView(b.buffer);
  v.setUint32(0, 0x04034b50, true);
  v.setUint16(4, 20, true);
  v.setUint16(6, UTF8, true);
  v.setUint16(8, 0, true); // stored
  v.setUint16(10, 0, true);
  v.setUint16(12, DOS_DATE, true);
  v.setUint32(14, f.crc32, true);
  v.setUint32(18, f.size, true);
  v.setUint32(22, f.size, true);
  v.setUint16(26, name.length, true);
  v.setUint16(28, 0, true);
  b.set(name, 30);
  return b;
}

function centralHeader(name: Uint8Array, f: ZipInput, offset: number) {
  const b = new Uint8Array(46 + name.length);
  const v = new DataView(b.buffer);
  v.setUint32(0, 0x02014b50, true);
  v.setUint16(4, 20, true);
  v.setUint16(6, 20, true);
  v.setUint16(8, UTF8, true);
  v.setUint16(10, 0, true);
  v.setUint16(12, 0, true);
  v.setUint16(14, DOS_DATE, true);
  v.setUint32(16, f.crc32, true);
  v.setUint32(20, f.size, true);
  v.setUint32(24, f.size, true);
  v.setUint16(28, name.length, true);
  v.setUint32(42, offset, true);
  b.set(name, 46);
  return b;
}

function end(count: number, size: number, offset: number) {
  const b = new Uint8Array(22);
  const v = new DataView(b.buffer);
  v.setUint32(0, 0x06054b50, true);
  v.setUint16(8, count, true);
  v.setUint16(10, count, true);
  v.setUint32(12, size, true);
  v.setUint32(16, offset, true);
  return b;
}

const sorted = (files: ZipInput[]) => [...files].sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));

/** The zip's size in bytes, without writing it. */
export function zipSize(files: ZipInput[]) {
  const enc = new TextEncoder();
  let n = 22;
  for (const f of files) {
    const len = enc.encode(f.name).length;
    n += 30 + len + f.size + 46 + len;
  }
  return n;
}

/** The zip, chunk by chunk. Throws if a file no longer has the size it was listed with. */
export async function* zipChunks(files: ZipInput[]): AsyncGenerator<Uint8Array> {
  const enc = new TextEncoder();
  const central: Uint8Array[] = [];
  let offset = 0;
  for (const f of sorted(files)) {
    const name = enc.encode(f.name);
    const header = localHeader(name, f);
    central.push(centralHeader(name, f, offset));
    yield header;
    let read = 0;
    for await (const chunk of createReadStream(f.path)) {
      read += (chunk as Buffer).length;
      if (read > f.size) throw new Error(`${f.name} changed`);
      yield new Uint8Array(chunk as Buffer);
    }
    if (read !== f.size) throw new Error(`${f.name} changed`);
    offset += header.length + f.size;
  }
  let size = 0;
  for (const c of central) {
    size += c.length;
    yield c;
  }
  yield end(files.length, size, offset);
}
