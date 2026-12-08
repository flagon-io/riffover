import type { MatchQuery, ProtocolSong, SearchDoc, SongsQuery } from "./protocol";
import { searchTokens } from "./protocol";
import { type Rating, wilsonLowerBound } from "./ratings";
import { DURATION_TOLERANCE_SEC, fold, normalizeArtist, normalizeTitle } from "./track-keys";
import { similarity, trigrams, trigramSequence, wordSimilarity } from "./trigram";

/**
 * Search for every Riffover source, in memory: free text (prefix words, then typos), the protocol's
 * filters and sorts, /match, /suggest and /browse. Riffover's official source builds one from its catalog
 * and approved uploads; the song server players run builds one from their song folders. Both answer from
 * this same code.
 *
 * Typo tolerance is pg_trgm's (src/trigram.ts) with the thresholds the official source used in Postgres.
 * An index is immutable: rebuild it when what it lists changes (a few hundred songs build in milliseconds).
 */

/** How alike a search must be to a song's text (word similarity) to count as a typo'd match. */
export const FUZZY = 0.45;
const ROW_SIZE = 25;

/** A song in an index: its key ("official:<id>", "community:<id>", "folder:<id>") and the protocol Song. */
export type Hit = { key: string; song: ProtocolSong };

export type BrowseRow = { id: string; title: string; items: Hit[] };

/** Ratings for keys, for sort=popular. Missing keys count as no votes. */
export type RatingsLookup = (keys: string[]) => Promise<Map<string, Rating>>;

type Entry = {
  doc: SearchDoc;
  title: string[];
  artist: string[];
  extra: string[];
  seq: string[];
  matchArtist: Set<string>;
  matchTitle: Set<string>;
  listed: number;
};

const collator = new Intl.Collator("en", { sensitivity: "base", numeric: true });

function entry(doc: SearchDoc): Entry {
  return {
    doc,
    title: doc.titleFold.split(" ").filter(Boolean),
    artist: doc.artistFold.split(" ").filter(Boolean),
    extra: doc.extraFold.split(" ").filter(Boolean),
    seq: trigramSequence(doc.searchText),
    matchArtist: trigrams(doc.matchArtist),
    matchTitle: trigrams(doc.matchTitle),
    listed: doc.listedAt ? doc.listedAt.getTime() : Number.NEGATIVE_INFINITY,
  };
}

const hit = (e: Entry): Hit => ({ key: e.doc.id, song: e.doc.song });

/** Newest first (unknown dates last), then artist, then title. */
const newest = (a: Entry, b: Entry) => b.listed - a.listed || collator.compare(a.doc.artist, b.doc.artist) || collator.compare(a.doc.title, b.doc.title);
const byTitle = (a: Entry, b: Entry) => collator.compare(a.doc.title, b.doc.title) || collator.compare(a.doc.artist, b.doc.artist);
const byArtist = (a: Entry, b: Entry) => collator.compare(a.doc.artist, b.doc.artist) || collator.compare(a.doc.title, b.doc.title);

/** Full-text weights, as Postgres ranks setweight A (title), B (artist) and C (album, charter). */
const WEIGHT = { title: 1, artist: 0.4, extra: 0.2 };

/** Whether every token starts a word of the song, and a rank for how well (title words count most). */
function prefixMatch(e: Entry, tokens: string[]): number | null {
  let rank = 0;
  for (const t of tokens) {
    const w = e.title.some((x) => x.startsWith(t)) ? WEIGHT.title : e.artist.some((x) => x.startsWith(t)) ? WEIGHT.artist : e.extra.some((x) => x.startsWith(t)) ? WEIGHT.extra : 0;
    if (!w) return null;
    rank += w;
  }
  return (rank / tokens.length) * 0.1;
}

export class SongIndex {
  private readonly entries: Entry[];
  private readonly byKey: Map<string, Entry>;

  constructor(docs: SearchDoc[]) {
    this.entries = docs.map(entry).sort(newest);
    this.byKey = new Map(this.entries.map((e) => [e.doc.id, e]));
  }

  get size() {
    return this.entries.length;
  }

  has(key: string) {
    return this.byKey.has(key);
  }

  get(key: string): Hit | null {
    const e = this.byKey.get(key);
    return e ? hit(e) : null;
  }

  /** Every song, newest first. */
  all(): Hit[] {
    return this.entries.map(hit);
  }

  private filtered(q: SongsQuery): Entry[] {
    const artist = q.artist ? normalizeArtist(q.artist) : "";
    const title = q.title ? normalizeTitle(q.title) : "";
    const artistT = artist ? trigrams(artist) : null;
    const titleT = title ? trigrams(title) : null;
    const ids = q.ids.length ? new Set(q.ids) : null;
    return this.entries.filter((e) => {
      const d = e.doc;
      if (q.part && !d.instruments.includes(q.part)) return false;
      if (q.difficulty && !d.difficulties.includes(q.difficulty)) return false;
      if (q.minSec !== null && (d.durationSec === null || d.durationSec < q.minSec)) return false;
      if (q.maxSec !== null && (d.durationSec === null || d.durationSec > q.maxSec)) return false;
      if (q.delivers && d.hasAudio !== (q.delivers === "package")) return false;
      if (ids && !ids.has(d.refId)) return false;
      if (artistT && d.matchArtist !== artist && similarity(e.matchArtist, artistT) < 0.5) return false;
      if (titleT && d.matchTitle !== title && similarity(e.matchTitle, titleT) < 0.5) return false;
      return true;
    });
  }

  /** /songs: free text, filters, a sort and offset paging. */
  async search(q: SongsQuery, ratings?: RatingsLookup): Promise<{ hits: Hit[]; more: boolean }> {
    let found = this.filtered(q);
    const tokens = searchTokens(q.q);
    const score = new Map<Entry, number>();
    if (tokens.length) {
      const needle = trigrams(tokens.join(" "));
      found = found.filter((e) => {
        const prefix = prefixMatch(e, tokens);
        const fuzzy = wordSimilarity(needle, e.seq);
        if (prefix === null && fuzzy < FUZZY) return false;
        score.set(e, (prefix === null ? 0 : 1 + prefix) + fuzzy);
        return true;
      });
    }
    if (q.sort === "title") found.sort(byTitle);
    else if (q.sort === "artist") found.sort(byArtist);
    else if (q.sort === "relevance" && score.size) found.sort((a, b) => score.get(b)! - score.get(a)! || newest(a, b));
    else found.sort(newest);
    if (q.sort === "popular") {
      const votes = ratings ? await ratings(found.map((e) => e.doc.id)).catch(() => new Map<string, Rating>()) : new Map<string, Rating>();
      const rank = new Map(found.map((e) => [e, wilsonLowerBound(votes.get(e.doc.id) ?? { up: 0, down: 0 })]));
      found = [...found].sort((a, b) => rank.get(b)! - rank.get(a)!); // stable: ties stay newest first
    }
    return { hits: found.slice(q.offset, q.offset + q.limit).map(hit), more: found.length > q.offset + q.limit };
  }

  /**
   * /match: the recording that's playing. Exact first: the same normalized artist and title as the game's
   * track keys, within ±2 s. Then a looser pass for spelling differences between apps and sources: similar
   * title and artist, still within ±2 s, or the same title and artist where the source doesn't know the length.
   */
  match(m: MatchQuery, limit = 25): Hit[] {
    const a = normalizeArtist(m.artist);
    const t = normalizeTitle(m.title);
    const aT = trigrams(a);
    const tT = trigrams(t);
    const near = (e: Entry) => m.durationSec === null || (e.doc.durationSec !== null && Math.abs(e.doc.durationSec - m.durationSec) <= DURATION_TOLERANCE_SEC);
    const sameNames = (e: Entry) => (a ? e.doc.matchArtist === a : true) && e.doc.matchTitle === t;
    const exact = this.entries.filter((e) => sameNames(e) && near(e)).slice(0, limit);
    if (exact.length >= limit) return exact.map(hit);
    const sim = (e: Entry) => similarity(e.matchTitle, tT) + similarity(e.matchArtist, aT);
    const similar = (e: Entry) => (a ? similarity(e.matchTitle, tT) >= 0.6 && similarity(e.matchArtist, aT) >= 0.6 : similarity(e.matchTitle, tT) >= 0.75);
    const seen = new Set(exact);
    const loose = this.entries
      .filter((e) => !seen.has(e) && ((similar(e) && near(e)) || (sameNames(e) && e.doc.durationSec === null)))
      .sort((x, y) => sim(y) - sim(x));
    return [...exact, ...loose].slice(0, limit).map(hit);
  }

  /** /suggest: "Artist — Title" for the on-screen keyboard. Prefix words first, then typo'd ones. Two letters minimum. */
  suggest(q: string, limit = 10): string[] {
    const tokens = searchTokens(q);
    if (fold(q).replace(/ /g, "").length < 2 || !tokens.length) return [];
    const needle = trigrams(tokens.join(" "));
    const scored: { e: Entry; s: number }[] = [];
    for (const e of this.entries) {
      const prefix = prefixMatch(e, tokens) !== null;
      const fuzzy = wordSimilarity(needle, e.seq);
      if (prefix || fuzzy >= FUZZY) scored.push({ e, s: (prefix ? 1 : 0) + fuzzy });
    }
    scored.sort((x, y) => y.s - x.s || collator.compare(x.e.doc.title, y.e.doc.title));
    const out: string[] = [];
    for (const { e } of scored) {
      const s = e.doc.artist ? `${e.doc.artist} — ${e.doc.title}` : e.doc.title;
      if (!out.includes(s)) out.push(s);
      if (out.length === limit) break;
    }
    return out;
  }

  /** /browse: Explore's front page, for players with a guitar in hand. Empty rows are left out. */
  browse(): BrowseRow[] {
    const row = (id: string, title: string, keep: (d: SearchDoc) => boolean): BrowseRow => ({
      id,
      title,
      items: this.entries
        .filter((e) => keep(e.doc))
        .slice(0, ROW_SIZE)
        .map(hit),
    });
    return [
      row("new", "New", () => true),
      row("free", "Free songs (CC)", (d) => d.isOpen),
      row("authored", "Hand-made charts", (d) => d.chartOrigin === "authored"),
      row("generated", "Generated charts", (d) => d.chartOrigin === "generated"),
      row("part-guitar", "Guitar", (d) => d.instruments.includes("guitar")),
      row("part-bass", "Bass", (d) => d.instruments.includes("bass")),
      row("part-drums", "Drums", (d) => d.instruments.includes("drums")),
      row("part-vocals", "Vocals", (d) => d.instruments.includes("vocals")),
    ].filter((r) => r.items.length > 0);
  }
}
