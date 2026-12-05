/**
 * The game's free song catalog, catalog.json on content.riffover.com (written by tools/catalog/publish.py,
 * read by game/src/Catalog/CatalogIndex.cs). The site lists it on Discover next to approved
 * community uploads. Everything here reads the file defensively: a song with an unsafe id or without the
 * files the game needs is dropped, and optional fields (chart provenance, difficulties, a source link)
 * are only used when they're there and make sense.
 */

export const CATALOG_URL = "https://content.riffover.com/catalog/v1/catalog.json";

/** Catalog ids, as the game accepts them (CatalogIndex.SafeId). Ids starting "community-" are the game's own names for community songs. */
export const CATALOG_ID = /^[a-z0-9][a-z0-9-]{0,63}$/;

export type CatalogFile = { path: string; size: number; sha256: string };

export type ChartOrigin = "authored" | "generated";

export type CatalogSong = {
  id: string;
  title: string;
  artist: string;
  durationSec: number | null;
  license: { id: string; name: string; url: string | null };
  credit: string;
  /** Free text: where the song comes from ("Frets on Fire song pack by …"). */
  source: string;
  /** A web address for the source, when the catalog gives one. */
  sourceUrl: string | null;
  files: Record<string, CatalogFile>;
  chartOrigin: ChartOrigin | null;
  charter: string | null;
  difficulties: string[];
};

export type Catalog = { base: string; updated: string | null; songs: CatalogSong[] };

const HEX64 = /^[0-9a-f]{64}$/i;
const SAFE_NAME = /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/;
const DIFFICULTY_ORDER = ["easy", "medium", "hard", "expert"];

const isObj = (v: unknown): v is Record<string, unknown> => typeof v === "object" && v !== null && !Array.isArray(v);
const str = (v: unknown) => (typeof v === "string" ? v.trim() : "");

export function httpUrl(v: unknown): string | null {
  const s = str(v);
  if (!s) return null;
  try {
    const u = new URL(s);
    return (u.protocol === "https:" || u.protocol === "http:") && !u.username && !u.password ? u.toString() : null;
  } catch {
    return null;
  }
}

function originOf(v: unknown): ChartOrigin | null {
  const s = str(v).toLowerCase();
  if (!s) return null;
  if (s.includes("generat")) return "generated";
  if (/hand|author|manual|human/.test(s)) return "authored";
  return null;
}

/** Chart provenance, wherever the catalog keeps it: chartOrigin, provenance{origin}, chart{origin}, … or a credit line that says "Hand-made chart". */
function readOrigin(s: Record<string, unknown>, credit: string): ChartOrigin | null {
  const nested = (k: string) => (isObj(s[k]) ? (s[k] as Record<string, unknown>).origin : s[k]);
  for (const c of [s.chartOrigin, s.chart_origin, nested("provenance"), nested("chartProvenance"), isObj(s.chart) ? s.chart.origin : null, s.chartSource]) {
    const o = originOf(c);
    if (o) return o;
  }
  if (/hand-?made chart/i.test(credit)) return "authored";
  if (/generated chart/i.test(credit)) return "generated";
  return null;
}

function readCharter(s: Record<string, unknown>): string | null {
  for (const c of [s.charter, s.chartAuthor, isObj(s.provenance) ? s.provenance.author : null, isObj(s.chart) ? s.chart.author : null]) {
    const v = str(c);
    if (v && v.length <= 120) return v;
  }
  return null;
}

function readDifficulties(s: Record<string, unknown>): string[] {
  let found: string[] = [];
  if (Array.isArray(s.difficulties)) found = s.difficulties.map(str);
  else if (isObj(s.parts) && isObj(s.parts.guitar)) found = Object.keys(s.parts.guitar);
  else if (isObj(s.chart) && Array.isArray(s.chart.difficulties)) found = s.chart.difficulties.map(str);
  return DIFFICULTY_ORDER.filter((d) => found.map((f) => f.toLowerCase()).includes(d));
}

function readFiles(v: unknown): Record<string, CatalogFile> | null {
  if (!isObj(v)) return null;
  const files: Record<string, CatalogFile> = {};
  const names = new Set<string>();
  for (const [role, f] of Object.entries(v)) {
    if (!isObj(f)) return null;
    const path = str(f.path);
    const size = typeof f.size === "number" && Number.isInteger(f.size) && f.size > 0 ? f.size : 0;
    const sha256 = str(f.sha256);
    const name = path.slice(path.lastIndexOf("/") + 1);
    if (!path || path.includes("..") || path.includes("\\") || !size || !HEX64.test(sha256) || !SAFE_NAME.test(name) || names.has(name.toLowerCase())) return null;
    names.add(name.toLowerCase());
    files[role] = { path, size, sha256 };
  }
  return files;
}

/** One catalog entry, or null when the game wouldn't offer it either. */
export function parseCatalogSong(v: unknown): CatalogSong | null {
  if (!isObj(v)) return null;
  const id = str(v.id);
  const title = str(v.title);
  if (!CATALOG_ID.test(id) || id.startsWith("community-") || !title) return null;
  const files = readFiles(v.files);
  if (!files || !files.song || !files.chart) return null;
  const lic = isObj(v.license) ? v.license : {};
  const licenseId = str(lic.id);
  const credit = str(v.credit);
  const source = str(v.source);
  return {
    id,
    title,
    artist: str(v.artist),
    durationSec: typeof v.durationSec === "number" && v.durationSec > 0 ? v.durationSec : null,
    license: { id: licenseId, name: str(lic.name) || licenseId || "See license file", url: httpUrl(lic.url) },
    credit,
    source,
    sourceUrl: httpUrl(v.sourceUrl) ?? httpUrl(source),
    files,
    chartOrigin: readOrigin(v, credit),
    charter: readCharter(v),
    difficulties: readDifficulties(v),
  };
}

/** catalog.json, or null when it isn't a catalog this site (or the game) can read. */
export function parseCatalog(raw: unknown): Catalog | null {
  if (!isObj(raw) || raw.version !== 1 || !Array.isArray(raw.songs)) return null;
  const base = httpUrl(raw.base);
  if (!base || !base.startsWith("https://")) return null;
  const seen = new Set<string>();
  const songs: CatalogSong[] = [];
  for (const s of raw.songs) {
    const song = parseCatalogSong(s);
    if (song && !seen.has(song.id)) {
      seen.add(song.id);
      songs.push(song);
    }
  }
  return { base: base.replace(/\/+$/, ""), updated: str(raw.updated) || null, songs };
}

/** Where a catalog file downloads from. */
export const catalogFileUrl = (base: string, file: CatalogFile) => `${base.replace(/\/+$/, "")}/${file.path.replace(/^\/+/, "")}`;
