/**
 * A minimal zip reader for checking uploaded song folders: the end-of-central-directory record, the
 * central directory, and each file's local header. Stored (0) and deflated (8) files only; no zip64, no
 * encryption, no multi-disk archives (no song folder needs them). Decompression is passed in, so the
 * same code runs on the server (zlib) and in the browser (DecompressionStream).
 */

export type ZipEntry = {
  /** The path as stored, with "/" between folders. */
  path: string;
  method: number;
  flags: number;
  crc32: number;
  compressedSize: number;
  size: number;
  localOffset: number;
  /** Unix mode bits (upper 16 bits of the external attributes) when made on Unix. */
  unixMode: number;
  isDir: boolean;
};

const EOCD = 0x06054b50;
const CENTRAL = 0x02014b50;
const LOCAL = 0x04034b50;

export const isZip = (b: Uint8Array) => b.length >= 4 && b[0] === 0x50 && b[1] === 0x4b && (b[2] === 3 || b[2] === 5) && (b[3] === 4 || b[3] === 6);

/** The central directory. Throws (with a reason) on anything malformed or unsupported. */
export function readZipEntries(bytes: Uint8Array, maxEntries = 10_000): ZipEntry[] {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  if (bytes.length < 22) throw new Error("it isn't a zip file");
  let eocd = -1;
  for (let i = bytes.length - 22; i >= Math.max(0, bytes.length - 22 - 0xffff); i--) {
    if (view.getUint32(i, true) === EOCD) {
      eocd = i;
      break;
    }
  }
  if (eocd < 0) throw new Error("it isn't a zip file (no end of central directory)");
  const disk = view.getUint16(eocd + 4, true);
  const cdDisk = view.getUint16(eocd + 6, true);
  const total = view.getUint16(eocd + 10, true);
  const cdSize = view.getUint32(eocd + 12, true);
  const cdOffset = view.getUint32(eocd + 16, true);
  if (disk !== 0 || cdDisk !== 0) throw new Error("multi-part zip files aren't supported");
  if (total === 0xffff || cdOffset === 0xffffffff || cdSize === 0xffffffff) throw new Error("zip64 archives aren't supported; zip the folder again with a standard zip tool");
  if (cdOffset + cdSize > eocd) throw new Error("its central directory is out of place");
  if (total > maxEntries) throw new Error(`it has more than ${maxEntries} entries`);

  const entries: ZipEntry[] = [];
  let p = cdOffset;
  for (let k = 0; k < total; k++) {
    if (p + 46 > bytes.length || view.getUint32(p, true) !== CENTRAL) throw new Error("its central directory is corrupt");
    const madeBy = view.getUint16(p + 4, true);
    const flags = view.getUint16(p + 8, true);
    const method = view.getUint16(p + 10, true);
    const crc32 = view.getUint32(p + 16, true);
    const compressedSize = view.getUint32(p + 20, true);
    const size = view.getUint32(p + 24, true);
    const nameLen = view.getUint16(p + 28, true);
    const extraLen = view.getUint16(p + 30, true);
    const commentLen = view.getUint16(p + 32, true);
    const external = view.getUint32(p + 38, true);
    const localOffset = view.getUint32(p + 42, true);
    if (p + 46 + nameLen > bytes.length) throw new Error("its central directory is corrupt");
    const nameBytes = bytes.subarray(p + 46, p + 46 + nameLen);
    // Bit 11: the name is UTF-8; otherwise it's CP437, which for the ASCII names songs use is the same.
    const path = new TextDecoder(flags & 0x800 ? "utf-8" : "latin1").decode(nameBytes).replace(/\\/g, "/");
    if (compressedSize === 0xffffffff || size === 0xffffffff || localOffset === 0xffffffff) throw new Error("zip64 archives aren't supported; zip the folder again with a standard zip tool");
    entries.push({ path, method, flags, crc32, compressedSize, size, localOffset, unixMode: madeBy >> 8 === 3 ? external >>> 16 : 0, isDir: path.endsWith("/") });
    p += 46 + nameLen + extraLen + commentLen;
  }
  return entries;
}

export type Inflate = (data: Uint8Array, maxSize: number) => Promise<Uint8Array>;

/** The compressed bytes of an entry, after its local header. */
export function zipEntryRaw(bytes: Uint8Array, e: ZipEntry): Uint8Array {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const p = e.localOffset;
  if (p + 30 > bytes.length || view.getUint32(p, true) !== LOCAL) throw new Error(`${e.path}: its local header is missing`);
  const start = p + 30 + view.getUint16(p + 26, true) + view.getUint16(p + 28, true);
  const end = start + e.compressedSize;
  if (end > bytes.length) throw new Error(`${e.path} runs past the end of the archive`);
  return bytes.subarray(start, end);
}

/** An entry's contents (at most maxSize bytes, counted as they come out, not as the archive claims). */
export async function zipEntryData(bytes: Uint8Array, e: ZipEntry, inflate: Inflate, maxSize: number): Promise<Uint8Array> {
  if (e.flags & 0x1) throw new Error(`${e.path} is encrypted`);
  const raw = zipEntryRaw(bytes, e);
  let out: Uint8Array;
  if (e.method === 0) out = raw;
  else if (e.method === 8) out = await inflate(raw, maxSize);
  else throw new Error(`${e.path} uses a compression method that isn't supported (only stored and deflate)`);
  if (out.length > maxSize) throw new Error(`${e.path} is larger than allowed`);
  if (out.length !== e.size) throw new Error(`${e.path} isn't the size the archive says`);
  return out;
}

/* ---------- CRC-32 (zip's, not Ogg's) ---------- */

const CRC_TABLE = (() => {
  const t = new Uint32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    t[n] = c >>> 0;
  }
  return t;
})();

export function crc32(b: Uint8Array) {
  let c = 0xffffffff;
  for (let i = 0; i < b.length; i++) c = CRC_TABLE[(c ^ b[i]) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}
