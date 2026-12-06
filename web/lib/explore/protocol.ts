import type { Listing } from "@/lib/server/submissions";
import { type CatalogSong, catalogFileUrl } from "./catalog";
import { type ChartSummary, DIFFICULTIES, type Difficulty, INSTRUMENTS } from "./chart-stats";
import { freeToKeep } from "./listings";
import { formatOf, spdxId } from "./source-song";
import { fold, normalizeArtist, normalizeTitle } from "./track-keys";

/**
 * Riffover's official source: the source protocol (docs/search-protocol.md) as this site implements it at
 * https://api.riffover.com/explore. This file is the pure half: the protocol's Song built from a catalog
 * song or an approved upload, the search-index row for it, and the query parameters. The database half
 * is lib/server/explore-search.ts; the routes are app/api/explore/.
 */

export const PROTOCOL = "riffover-source/1";

export type ProtocolFile = { role: string; format: string; url: string; size: number; sha256: string };

export type ProtocolSong = {
  id: string;
  title: string;
  artist: string;
  album?: string;
  durationSec: number;
  recording?: string;
  charter?: string;
  chartOrigin?: "authored" | "generated";
  /** Charted parts → difficulties → note counts (0 when the count isn't known). */
  parts: Record<string, Partial<Record<Difficulty, number>>>;
  license: { id: string; name: string; url: string; credit: string };
  cover?: string;
  updatedAt?: string;
  /**
   * Optional: the chart's version, a whole number that goes up whenever its publisher puts out a newer one (charts
   * published from Riffover's STUDIO send the publisher's version number). A game that has an older one says an
   * update is available; it compares the chart file's sha256 either way.
   */
  version?: number;
  files: ProtocolFile[];
  /** Players' 👍/👎 on the chart, from players who finished a run of it. Optional: Riffover's own source sends it, other sources may not. */
  rating?: { up: number; down: number };
};

export const PARTS = ["guitar", "bass", "drums", "vocals"] as const;
export type Part = (typeof PARTS)[number];
export const SORTS = ["relevance", "new", "popular", "title", "artist"] as const;
export type Sort = (typeof SORTS)[number];
export const DEFAULT_LIMIT = 25;
export const MAX_LIMIT = 100;

/** Parts from the chart when it's been read; otherwise what the listing says, with unknown note counts. */
function partsOf(summary: ChartSummary | null, fallback: { instrument: string; difficulties: string[] } | null): ProtocolSong["parts"] {
  const parts: ProtocolSong["parts"] = {};
  if (summary) {
    for (const inst of INSTRUMENTS) {
      const p = summary.parts[inst];
      if (!p) continue;
      const counts: Partial<Record<Difficulty, number>> = {};
      for (const d of DIFFICULTIES) if (typeof p[d] === "number") counts[d] = p[d];
      if (Object.keys(counts).length) parts[inst] = counts;
    }
  }
  if (Object.keys(parts).length === 0 && fallback) {
    const ds = DIFFICULTIES.filter((d) => fallback.difficulties.includes(d));
    parts[fallback.instrument] = Object.fromEntries((ds.length ? ds : DIFFICULTIES).map((d) => [d, 0]));
  }
  return parts;
}

export function catalogProtocolSong(song: CatalogSong, base: string, summary: ChartSummary | null, updated: string | null): ProtocolSong {
  return {
    id: song.id,
    title: song.title,
    artist: song.artist,
    durationSec: song.durationSec ?? 0,
    ...(song.sourceUrl ? { recording: song.sourceUrl } : {}),
    ...(song.charter ? { charter: song.charter } : song.chartOrigin === "authored" && /frets on fire/i.test(song.source) ? { charter: "Frets on Fire pack" } : {}),
    ...(song.chartOrigin ? { chartOrigin: song.chartOrigin } : {}),
    // Catalog charts are guitar charts unless the chart says otherwise.
    parts: partsOf(summary, { instrument: "guitar", difficulties: song.difficulties }),
    license: { id: spdxId(song.license.id), name: song.license.name, url: song.license.url ?? "", credit: song.credit },
    ...(song.files.cover ? { cover: catalogFileUrl(base, song.files.cover) } : {}),
    ...(updated ? { updatedAt: updated } : {}),
    files: Object.entries(song.files).map(([role, f]) => ({ role, format: formatOf(f.path), url: catalogFileUrl(base, f), size: f.size, sha256: f.sha256 })),
  };
}

/** Where an upload's file downloads from on this site (a redirect to a short-lived link). Relative: made absolute per request. */
export const communityFilePath = (id: string, role: string) => `/explore/${id}/files/${role}`;

export function communityProtocolSong(l: Listing, summary: ChartSummary | null): ProtocolSong {
  const files: ProtocolFile[] = [];
  for (const f of l.files) {
    if (!f.sha256) continue; // never checked: the game would refuse it anyway
    files.push({ role: f.role, format: f.format, url: communityFilePath(l.id, f.role), size: f.size, sha256: f.sha256 });
  }
  return {
    id: l.id,
    title: l.title,
    artist: l.artist,
    ...(summary?.album ? { album: summary.album } : {}),
    durationSec: l.durationSec ?? 0,
    recording: `/explore/${l.id}`,
    charter: l.chartAuthor,
    chartOrigin: l.chartOrigin,
    parts: partsOf(summary, null),
    license: { id: spdxId(l.license.id), name: l.license.name, url: l.license.url ?? "", credit: l.credit },
    ...(l.files.some((f) => f.role === "cover" && f.sha256) ? { cover: communityFilePath(l.id, "cover") } : {}),
    // Published from the game: updated in place by its publisher, so the last change is what's current.
    ...(l.trackKey ? { updatedAt: l.updatedAt.toISOString() } : l.reviewedAt ? { updatedAt: l.reviewedAt.toISOString() } : {}),
    ...(l.chartVersion ? { version: l.chartVersion } : {}),
    files,
  };
}

/** A Song with this site's relative links (community uploads) made absolute against the site's origin. */
export function absolutize(song: ProtocolSong, siteOrigin: string): ProtocolSong {
  const abs = (u: string) => (u.startsWith("/") ? `${siteOrigin}${u}` : u);
  return {
    ...song,
    ...(song.recording ? { recording: abs(song.recording) } : {}),
    ...(song.cover ? { cover: abs(song.cover) } : {}),
    files: song.files.map((f) => ({ ...f, url: abs(f.url) })),
  };
}

/** A song with its rating counts (filled per response, never stored in the index). Unchanged without counts. */
export const withRating = (song: ProtocolSong, rating: { up: number; down: number } | undefined): ProtocolSong => (rating ? { ...song, rating } : song);

export type SearchDoc = {
  id: string;
  source: "official" | "community";
  refId: string;
  title: string;
  artist: string;
  titleFold: string;
  artistFold: string;
  extraFold: string;
  searchText: string;
  matchArtist: string;
  matchTitle: string;
  durationSec: number | null;
  chartOrigin: string | null;
  licenseId: string;
  isOpen: boolean;
  hasAudio: boolean;
  instruments: string[];
  difficulties: string[];
  listedAt: Date | null;
  song: ProtocolSong;
};

const AUDIO_ROLES = new Set(["song", "guitar", "bass", "drums", "vocals", "keys", "rhythm"]);

export function searchDoc(
  source: "official" | "community",
  song: ProtocolSong,
  extra: { album?: string; credit?: string; listedAt: string | Date | null; licenseId: string; hasAudio?: boolean },
): SearchDoc {
  const titleFold = fold(song.title);
  const artistFold = fold(song.artist);
  const extraFold = fold([extra.album, song.charter].filter(Boolean).join(" "));
  const instruments = Object.keys(song.parts);
  const difficulties = DIFFICULTIES.filter((d) => instruments.some((i) => song.parts[i]?.[d] !== undefined));
  const listedAt = extra.listedAt ? new Date(extra.listedAt) : null;
  return {
    id: `${source}:${song.id}`,
    source,
    refId: song.id,
    title: song.title,
    artist: song.artist,
    titleFold,
    artistFold,
    extraFold,
    searchText: [artistFold, titleFold, extraFold].filter(Boolean).join(" "),
    matchArtist: normalizeArtist(song.artist),
    matchTitle: normalizeTitle(song.title),
    durationSec: song.durationSec > 0 ? song.durationSec : null,
    chartOrigin: song.chartOrigin ?? null,
    licenseId: extra.licenseId,
    isOpen: !!freeToKeep(extra.licenseId),
    // A package counts as audio unless it's known to be chart only.
    hasAudio: extra.hasAudio ?? song.files.some((f) => AUDIO_ROLES.has(f.role) || f.role === "package"),
    instruments,
    difficulties,
    listedAt: listedAt && !Number.isNaN(listedAt.getTime()) ? listedAt : null,
    song,
  };
}

/* ---------- Query parameters ---------- */

export type SongsQuery = {
  q: string;
  artist: string;
  title: string;
  part: Part | null;
  difficulty: Difficulty | null;
  minSec: number | null;
  maxSec: number | null;
  delivers: "chart" | "package" | null;
  sort: Sort;
  offset: number;
  limit: number;
  /** Only these songs (the source's own ids), for a game checking whether what it installed has been updated. Empty: no filter. */
  ids: string[];
};

export const MAX_IDS = 100;
const SONG_ID = /^[A-Za-z0-9_-]{1,64}$/;

type Parsed<T> = { ok: true; value: T } | { ok: false; errors: Record<string, string[]> };

const text = (p: URLSearchParams, k: string, max = 200) => (p.get(k) ?? "").trim().slice(0, max);

function num(p: URLSearchParams, k: string, errors: Record<string, string[]>): number | null {
  const v = p.get(k);
  if (v === null || v.trim() === "") return null;
  const n = Number(v);
  if (!Number.isFinite(n) || n < 0) {
    errors[k] = [`${k} must be a number of seconds, 0 or more.`];
    return null;
  }
  return n;
}

/** Cursors are opaque to clients: today, the offset of the next page. */
export const encodeCursor = (offset: number) => Buffer.from(JSON.stringify({ o: offset })).toString("base64url");

export function decodeCursor(cursor: string): number | null {
  try {
    const v = JSON.parse(Buffer.from(cursor, "base64url").toString("utf8")) as { o?: unknown };
    return typeof v.o === "number" && Number.isInteger(v.o) && v.o >= 0 && v.o <= 10_000 ? v.o : null;
  } catch {
    return null;
  }
}

export function parseSongsQuery(p: URLSearchParams): Parsed<SongsQuery> {
  const errors: Record<string, string[]> = {};
  const part = text(p, "part").toLowerCase();
  const difficulty = text(p, "difficulty").toLowerCase();
  const delivers = text(p, "delivers").toLowerCase();
  const sort = text(p, "sort").toLowerCase();
  if (part && !PARTS.includes(part as Part)) errors.part = [`part must be one of ${PARTS.join(", ")}.`];
  if (difficulty && !DIFFICULTIES.includes(difficulty as Difficulty)) errors.difficulty = [`difficulty must be one of ${DIFFICULTIES.join(", ")}.`];
  if (delivers && delivers !== "chart" && delivers !== "package") errors.delivers = ["delivers must be chart or package."];
  // An unknown sort is ignored, as the protocol allows.
  const minSec = num(p, "min_sec", errors);
  const maxSec = num(p, "max_sec", errors);
  let limit = DEFAULT_LIMIT;
  const rawLimit = p.get("limit");
  if (rawLimit !== null && rawLimit !== "") {
    const n = Number(rawLimit);
    if (!Number.isInteger(n) || n < 1) errors.limit = [`limit must be a whole number from 1 to ${MAX_LIMIT}.`];
    else limit = Math.min(n, MAX_LIMIT);
  }
  let offset = 0;
  const cursor = p.get("cursor");
  if (cursor) {
    const o = decodeCursor(cursor);
    if (o === null) errors.cursor = ["cursor isn't one this source gave out."];
    else offset = o;
  }
  const rawIds = (p.get("ids") ?? "").trim();
  const ids = rawIds ? [...new Set(rawIds.split(",").map((s) => s.trim()).filter(Boolean))] : [];
  if (ids.length > MAX_IDS) errors.ids = [`ids takes at most ${MAX_IDS} ids.`];
  else if (ids.some((id) => !SONG_ID.test(id))) errors.ids = ["ids must be song ids ([A-Za-z0-9_-], at most 64 characters), separated by commas."];
  if (ids.length && rawLimit === null) limit = Math.min(MAX_LIMIT, Math.max(DEFAULT_LIMIT, ids.length));
  if (Object.keys(errors).length) return { ok: false, errors };
  const q = text(p, "q");
  return {
    ok: true,
    value: {
      q,
      artist: text(p, "artist"),
      title: text(p, "title"),
      part: (part as Part) || null,
      difficulty: (difficulty as Difficulty) || null,
      minSec,
      maxSec,
      delivers: (delivers as "chart" | "package") || null,
      sort: SORTS.includes(sort as Sort) ? (sort as Sort) : "relevance",
      offset,
      limit,
      ids,
    },
  };
}

export type MatchQuery = { artist: string; title: string; durationSec: number | null; album: string };

export function parseMatchQuery(p: URLSearchParams): Parsed<MatchQuery> {
  const errors: Record<string, string[]> = {};
  const artist = text(p, "artist");
  const title = text(p, "title");
  if (!title) errors.title = ["title is required."];
  const durationSec = num(p, "duration_sec", errors);
  if (Object.keys(errors).length) return { ok: false, errors };
  return { ok: true, value: { artist, title, durationSec: durationSec && durationSec > 0 ? durationSec : null, album: text(p, "album") } };
}

/** Search words for full-text search: folded, at most 8, each at most 32 characters. Safe to put in a tsquery. */
export function searchTokens(q: string) {
  return fold(q)
    .split(" ")
    .filter(Boolean)
    .slice(0, 8)
    .map((t) => t.slice(0, 32));
}
