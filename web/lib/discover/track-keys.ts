/**
 * Song identity, exactly as the game computes it (game/src/Charts/TrackKeys.cs): normalized artist +
 * title + length rounded to the second, e.g. "queen|bohemian rhapsody|355". The search API's /match uses
 * it so "what's playing" in the game finds the same song here. Both sides are tested against the shared
 * fixture tools/fixtures/track-keys.json; change one, change the other.
 *
 * .NET's regex classes are Unicode-aware where JavaScript's aren't, so `\w`, `\d` and `\b` are spelled
 * out with Unicode properties below.
 */

export const DURATION_TOLERANCE_SEC = 2;

/** .NET's \w: letters, nonspacing marks, decimal digits and connector punctuation. */
const W = String.raw`[\p{L}\p{Mn}\p{Nd}\p{Pc}]`;

const WHITESPACE = /\s+/gu;
const FEAT_WORD = new RegExp(String.raw`(?<!(?:${W}|\.))(?:featuring|feat|ft)(?!${W})\.?`, "gu");
const REMASTER_TAG = String.raw`(?:\p{Nd}{4}\s+)?(?:digital(?:ly)?\s+)?re-?master(?:ed)?(?:\s+\p{Nd}{4})?(?:\s+version)?`;
const REMASTER_IN_BRACKETS = new RegExp(String.raw`\s*[(\[]\s*${REMASTER_TAG}\s*[)\]]`, "gu");
const REMASTER_AFTER_DASH = new RegExp(String.raw`\s+-\s+${REMASTER_TAG}(?=\s+-\s|\s*$)`, "gu");
const FEAT_IN_SQUARE_BRACKETS = /\[\s*feat\.\s*([^\]]*?)\s*\]/gu;

const QUOTE = new Set(["‘", "’", "‛", "′", "`"]);
const DOUBLE_QUOTE = new Set(["“", "”", "‟", "″"]);
const DASH = new Set(["‐", "‑", "‒", "–", "—", "―", "−"]);

/** Lowercase one UTF-16 unit the way .NET's char.ToLower(InvariantCulture) does: one unit in, one out. */
function lowerUnit(ch: string) {
  const l = ch.toLowerCase();
  return l.length === ch.length ? l : ch;
}

export function normalize(s: string | null | undefined): string {
  if (!s || !s.trim()) return "";
  let out = "";
  const kc = s.normalize("NFKC");
  for (let i = 0; i < kc.length; i++) {
    const ch = kc[i];
    if (QUOTE.has(ch)) out += "'";
    else if (DOUBLE_QUOTE.has(ch)) out += '"';
    else if (DASH.has(ch)) out += "-";
    else if (ch === "|") out += "/";
    else out += lowerUnit(ch);
  }
  return out.replace(WHITESPACE, " ").trim();
}

const feat = (s: string) => s.replace(FEAT_WORD, "feat.");

export const normalizeArtist = (artist: string | null | undefined) => feat(normalize(artist));

export function normalizeTitle(title: string | null | undefined) {
  let t = feat(normalize(title));
  t = t.replace(REMASTER_IN_BRACKETS, "");
  t = t.replace(REMASTER_AFTER_DASH, "");
  t = t.replace(FEAT_IN_SQUARE_BRACKETS, "(feat. $1)");
  return t.replace(WHITESPACE, " ").trim();
}

/** Math.Round(x, MidpointRounding.AwayFromZero) for positive lengths; 0 when unknown. */
export const seconds = (durationSec: number | null | undefined) => (durationSec && durationSec > 0 ? Math.floor(durationSec + 0.5) : 0);

export const trackKey = (artist: string, title: string, durationSec: number | null | undefined) =>
  `${normalizeArtist(artist)}|${normalizeTitle(title)}|${seconds(durationSec)}`;

/**
 * For full-text search, not identity: lowercase, accents removed, anything that isn't a letter or digit
 * turned into a space. "Mötley Crüe – Kickstart" → "motley crue kickstart".
 */
export function fold(s: string | null | undefined) {
  if (!s) return "";
  return s
    .normalize("NFKD")
    .replace(/\p{M}+/gu, "")
    .toLowerCase()
    .replace(/[^\p{L}\p{N}]+/gu, " ")
    .trim();
}
