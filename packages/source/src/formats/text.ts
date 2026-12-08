/**
 * Text as community song files come: UTF-16 (by BOM, or by the zero bytes of ASCII text), UTF-8 with or
 * without a BOM, else Latin-1. The same order as the game's SongIni.Decode.
 */
export function decodeText(b: Uint8Array): string {
  if (b.length >= 2 && b[0] === 0xff && b[1] === 0xfe) return new TextDecoder("utf-16le").decode(b.subarray(2));
  if (b.length >= 2 && b[0] === 0xfe && b[1] === 0xff) return new TextDecoder("utf-16be").decode(b.subarray(2));
  if (b.length >= 3 && b[0] === 0xef && b[1] === 0xbb && b[2] === 0xbf) return new TextDecoder("utf-8").decode(b.subarray(3));
  if (b.length >= 4 && b[1] === 0 && b[3] === 0 && b[0] !== 0) return new TextDecoder("utf-16le").decode(b);
  if (b.length >= 4 && b[0] === 0 && b[2] === 0 && b[1] !== 0) return new TextDecoder("utf-16be").decode(b);
  try {
    return new TextDecoder("utf-8", { fatal: true }).decode(b);
  } catch {
    return new TextDecoder("latin1").decode(b);
  }
}

/** Rich-text tags (`<color=#FF0000>`) removed and whitespace collapsed, like SongIni.StripTags. */
export const stripTags = (s: string) =>
  s
    .replace(/<\s*\/?\s*[a-zA-Z][a-zA-Z-]*(\s*=\s*[^>]*)?\s*>/g, "")
    .replace(/\s+/g, " ")
    .trim();
