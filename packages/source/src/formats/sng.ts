/**
 * The single-file .sng song container (the community "SngFileFormat" spec), read the way
 * game/src/Charts/Import/SngPackage.cs reads it. Little-endian throughout:
 *
 *   "SNGPKG"          6 bytes
 *   version           uint32
 *   xorMask           16 bytes
 *   metadataLen       uint64   (bytes after this field, including the count)
 *   metadataCount     uint64
 *     keyLen int32, key UTF-8, valueLen int32, value UTF-8        (× count: the song.ini keys)
 *   fileMetaLen       uint64
 *   fileCount         uint64
 *     nameLen uint8, name, contentsLen uint64, contentsIndex uint64 (from the start of the file)  (× count)
 *   fileDataLen       uint64
 *   file data         each byte masked: data[i] ^ (xorMask[i % 16] ^ (i & 0xff)), i from the file's start
 *
 * Stricter than the game on purpose, since this checks uploads: every file must sit inside the data
 * block, files can't overlap, and names must be plain file names.
 */

export type SngEntry = { name: string; size: number; offset: number };
export type Sng = { version: number; mask: Uint8Array; metadata: [string, string][]; files: SngEntry[]; dataStart: number; dataEnd: number };

export const SNG_MAGIC = "SNGPKG";

export const isSng = (b: Uint8Array) => b.length >= 6 && String.fromCharCode(...b.subarray(0, 6)) === SNG_MAGIC;

const utf8 = new TextDecoder("utf-8");

/** Reads the header, metadata and file index. Throws (with a reason) on anything malformed. */
export function readSng(bytes: Uint8Array): Sng {
  if (!isSng(bytes)) throw new Error("it isn't a .sng file (no SNGPKG header)");
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  let p = 6;
  const need = (n: number) => {
    if (n < 0 || p + n > bytes.length) throw new Error("it's cut off");
  };
  const u64 = () => {
    need(8);
    const v = view.getBigUint64(p, true);
    p += 8;
    if (v > BigInt(Number.MAX_SAFE_INTEGER)) throw new Error("it has an impossible size or offset");
    return Number(v);
  };
  const i32 = () => {
    need(4);
    const v = view.getInt32(p, true);
    p += 4;
    return v;
  };
  const str = (len: number) => {
    if (len < 0) throw new Error("it has a bad string length");
    need(len);
    const s = utf8.decode(bytes.subarray(p, p + len));
    p += len;
    return s;
  };

  need(4);
  const version = view.getUint32(p, true);
  p += 4;
  need(16);
  const mask = bytes.slice(p, p + 16);
  p += 16;

  const metadataLen = u64();
  const metadataEnd = p + metadataLen;
  if (metadataEnd > bytes.length) throw new Error("its metadata runs past the end of the file");
  const count = u64();
  if (count > 1000) throw new Error("it has too many metadata keys");
  const metadata: [string, string][] = [];
  for (let k = 0; k < count; k++) {
    const key = str(i32());
    const value = str(i32());
    if (p > metadataEnd) throw new Error("its metadata runs past its declared length");
    metadata.push([key, value]);
  }
  p = metadataEnd;

  const fileMetaLen = u64();
  const fileMetaEnd = p + fileMetaLen;
  if (fileMetaEnd > bytes.length) throw new Error("its file index runs past the end of the file");
  const fileCount = u64();
  if (fileCount > 1000) throw new Error("it lists too many files");
  const files: SngEntry[] = [];
  for (let k = 0; k < fileCount; k++) {
    need(1);
    const name = str(bytes[p++]);
    const size = u64();
    const offset = u64();
    if (p > fileMetaEnd) throw new Error("its file index runs past its declared length");
    files.push({ name, size, offset });
  }
  p = fileMetaEnd;

  const dataLen = u64();
  const dataStart = p;
  const dataEnd = dataStart + dataLen;
  if (dataEnd > bytes.length) throw new Error("its file data runs past the end of the file");

  const sorted = [...files].sort((a, b) => a.offset - b.offset);
  let last = dataStart;
  for (const f of sorted) {
    if (f.offset < dataStart || f.offset + f.size > dataEnd) throw new Error(`${f.name || "a file"} points outside the package's file data`);
    if (f.offset < last) throw new Error(`${f.name || "a file"} overlaps another file`);
    last = f.offset + f.size;
  }
  return { version, mask, metadata, files, dataStart, dataEnd };
}

/** One file's bytes, unmasked. */
export function sngFileData(bytes: Uint8Array, sng: Sng, entry: SngEntry): Uint8Array {
  const data = bytes.slice(entry.offset, entry.offset + entry.size);
  for (let i = 0; i < data.length; i++) data[i] ^= sng.mask[i & 15] ^ (i & 0xff);
  return data;
}
