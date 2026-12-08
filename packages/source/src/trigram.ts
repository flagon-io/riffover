/**
 * Trigram similarity, as Postgres's pg_trgm defines it, for typo-tolerant search without a database.
 * Riffover's official source used pg_trgm before its index moved into memory; these keep the same
 * thresholds meaningful.
 *
 * A word's trigrams are taken from it padded with two spaces in front and one behind ("cat" gives
 * "  c", " ca", "cat", "at "). Words are runs of letters and digits, lowercased.
 */

export function words(s: string): string[] {
  return s.toLowerCase().match(/[\p{L}\p{N}]+/gu) ?? [];
}

/** Every trigram of the text, in order, repeats kept (word_similarity walks this sequence). */
export function trigramSequence(s: string): string[] {
  const out: string[] = [];
  for (const w of words(s)) {
    const padded = [..."  ", ...w, " "];
    for (let i = 0; i + 3 <= padded.length; i++) out.push(padded.slice(i, i + 3).join(""));
  }
  return out;
}

export const trigrams = (s: string) => new Set(trigramSequence(s));

function shared(a: Set<string>, b: Set<string>) {
  let n = 0;
  for (const t of a) if (b.has(t)) n++;
  return n;
}

/** pg_trgm similarity(): trigrams in common over trigrams in either. 0 to 1. */
export function similarity(a: string | Set<string>, b: string | Set<string>): number {
  const ta = typeof a === "string" ? trigrams(a) : a;
  const tb = typeof b === "string" ? trigrams(b) : b;
  if (!ta.size || !tb.size) return 0;
  const n = shared(ta, tb);
  return n / (ta.size + tb.size - n);
}

/**
 * pg_trgm word_similarity(needle, haystack): the best similarity between the needle's trigrams and any
 * continuous stretch of the haystack's trigram sequence. "word" in "two words" is 0.8. A stretch that
 * starts or ends on a trigram the needle doesn't have only scores lower, so only stretches between the
 * needle's own trigrams are tried.
 */
export function wordSimilarity(needle: string | Set<string>, haystack: string | string[]): number {
  const ta = typeof needle === "string" ? trigrams(needle) : needle;
  const seq = typeof haystack === "string" ? trigramSequence(haystack) : haystack;
  if (!ta.size || !seq.length) return 0;
  const hits: number[] = [];
  for (let i = 0; i < seq.length; i++) if (ta.has(seq[i])) hits.push(i);
  let best = 0;
  for (let s = 0; s < hits.length; s++) {
    const seen = new Set<string>();
    let common = 0;
    for (let i = hits[s]; i < seq.length; i++) {
      const t = seq[i];
      if (!seen.has(t)) {
        seen.add(t);
        if (ta.has(t)) common++;
      }
      if (ta.has(t)) {
        const score = common / (ta.size + seen.size - common);
        if (score > best) best = score;
      }
    }
  }
  return best;
}
