import type { Listing } from "@/lib/server/submissions";
import { CATALOG_ID, type CatalogSong, catalogFileUrl, type ChartOrigin } from "./catalog";
import { type ChartFormat, type ChartParts, type ChartSummary, chartFormatOf, DIFFICULTIES, type Difficulty, difficultiesOf, type Instrument, type SongContents, type SongFormat } from "./chart-stats";
import { STEM_ORDER } from "./formats/folder";
import { fileRoles, type FileRole } from "./package";
import { type Rating, wilsonLowerBound } from "./ratings";

const NO_VOTES: Rating = { up: 0, down: 0 };

/**
 * One Explore listing, whichever way it got there: a song from the game's free catalog ("official")
 * or an approved community upload ("community"). Explore page, the listing pages, the sitemap and
 * the "Open in Riffover" links all work from this shape.
 */
export type ExploreSource = "official" | "community";

/**
 * What a listing delivers (the source protocol's `delivers`): a "song" is a full package, music included,
 * that plays right in Riffover; a "chart" is notes only, played along to your own copy in your music app.
 */
export type ExploreKind = "song" | "chart";

export const kindCopy: Record<ExploreKind, { label: string; short: string; long: string }> = {
  song: {
    label: "Song",
    short: "Music included",
    long: "A full package: the music comes with the chart and plays right in Riffover, no music app needed.",
  },
  chart: {
    label: "Chart",
    short: "Notes only",
    long: "Notes only: play along with your own copy of the song in your music app.",
  },
};

export type ExploreItem = {
  source: ExploreSource;
  kind: ExploreKind;
  /** Catalog id, or submission id. */
  id: string;
  /** The listing page on this site. */
  href: string;
  title: string;
  artist: string;
  durationSec: number | null;
  license: { id: string; name: string; url: string | null };
  credit: string;
  /** Free text about where the music comes from (catalog songs). */
  sourceText: string | null;
  sourceUrl: string | null;
  coverUrl: string | null;
  charter: string | null;
  chartOrigin: ChartOrigin | null;
  difficulties: Difficulty[];
  /** Note counts per part and difficulty, when the chart has been read. */
  parts: ChartParts | null;
  instruments: Instrument[];
  /** Tempo from the chart, when it says. */
  bpm: number | null;
  /** The album, from the song.ini, when there is one. */
  album: string | null;
  /** How it's delivered, in the source protocol's terms: a song folder with notes.mid or notes.chart, or a .sng or .zip package. */
  format: SongFormat | null;
  /** What the download holds (chart, stems, extras), from the files themselves; null when a package hasn't been read. */
  contents: SongContents | null;
  sharedBy: string | null;
  /**
   * Published from the game's STUDIO: the publisher's version number, how that version was made ("take", "edit",
   * "hand-made") and when it last changed. Publishing again updates the listing in place. Null for everything else.
   */
  published: { version: number; how: string | null; updatedAt: string } | null;
  /** What a download holds; url is a public link to the file (catalog) or this site's file route (uploads). */
  files: { role: string; label: string; size: number; sha256: string | null; url: string | null }[];
  totalSize: number;
  /** Has a backing track, so the game can play it by itself. */
  hasAudio: boolean;
  /** riffover:// link that opens it in the game, or null when the game can't open it from a link. */
  deepLink: string | null;
  /** When it was listed, for sorting (community) and the sitemap. */
  listedAt: string | null;
  /** Players' 👍/👎 counts, where the page loaded them (Explore and listing pages). */
  rating?: Rating;
};

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;

/** riffover://song/<catalog id> or riffover://community/<submission id>; null for an id the game would refuse. */
export function deepLink(source: ExploreSource, id: string): string | null {
  if (source === "official") return CATALOG_ID.test(id) && !id.startsWith("community-") ? `riffover://song/${id}` : null;
  const lower = id.toLowerCase();
  return UUID.test(lower) ? `riffover://community/${lower}` : null;
}

const PUBLIC_DOMAIN = new Set(["pd", "public-domain", "publicdomain", "pdm", "cc-pdm-1.0"]);

/**
 * Creative Commons, CC0 or public domain, from the license id alone (never from a name or a credit line):
 * files under these licenses are free to download and keep.
 */
export function freeToKeep(licenseId: string): "cc" | "pd" | null {
  const id = licenseId.trim().toLowerCase();
  if (PUBLIC_DOMAIN.has(id)) return "pd";
  if (id.startsWith("cc0") || id.startsWith("cc-")) return "cc";
  return null;
}

export const keepBadgeText = (kind: "cc" | "pd") => (kind === "pd" ? "Public domain: free to download and keep" : "Creative Commons: free to download and keep");

const catalogLabels: Record<string, string> = {
  ini: "song.ini",
  package: "Song package",
  song: "Backing track",
  guitar: "Guitar stem",
  chart: "Chart",
  cover: "Cover art",
  license: "License file",
  readme: "Readme",
};

const ROLE_ORDER = ["package", "chart", "ini", "song", "guitar", "cover", "license", "readme"];
const rank = (role: string) => (ROLE_ORDER.includes(role) ? ROLE_ORDER.indexOf(role) : ROLE_ORDER.length);
const byRole = (a: { role: string }, b: { role: string }) => rank(a.role) - rank(b.role);

const instrumentsOf = (parts: ChartParts | null): Instrument[] => (parts ? (Object.keys(parts) as Instrument[]) : []);

/** A catalog song's files with their formats. */
const catalogFiles = (song: CatalogSong) => Object.entries(song.files).map(([role, f]) => ({ role, format: f.path.slice(f.path.lastIndexOf(".") + 1).toLowerCase() }));

/** Audio stems among a listing's loose files (song.ogg, guitar.ogg…), in the game's order. */
const looseStems = (roles: string[]) => STEM_ORDER.filter((s) => roles.includes(s));

/**
 * What a listing's files hold, from the files themselves: loose files by their roles and formats; a
 * package by what the server read inside it (null until it has).
 */
export function contentsOf(files: { role: string; format: string }[], summary: ChartSummary | null): SongContents | null {
  const pkg = files.find((f) => f.role === "package");
  if (pkg) return summary?.contents ?? null;
  const chart = files.find((f) => f.role === "chart");
  const format = chart ? (chartFormatOf(`x.${chart.format}`) as ChartFormat | null) : null;
  if (!format) return null;
  const roles = files.map((f) => f.role);
  return { format, chart: format, stems: looseStems(roles), ini: roles.includes("ini"), cover: roles.includes("cover") };
}

/** Whether an upload has audio the game can play: loose stems, or a package with stems in it. */
export const communityHasAudio = (l: Pick<Listing, "files">, summary: ChartSummary | null) => {
  const c = contentsOf(l.files, summary);
  return c ? c.stems.length > 0 : l.files.some((f) => f.role === "package");
};

export function fromCatalog(song: CatalogSong, base: string, summary: ChartSummary | null = null, listedAt: string | null = null): ExploreItem {
  const parts = summary?.parts ?? null;
  const files = Object.entries(song.files)
    .map(([role, f]) => ({ role, label: catalogLabels[role] ?? role, size: f.size, sha256: f.sha256, url: catalogFileUrl(base, f) }))
    .sort(byRole);
  return {
    source: "official",
    kind: "song",
    id: song.id,
    href: `/explore/songs/${song.id}`,
    title: song.title,
    artist: song.artist,
    durationSec: song.durationSec,
    license: song.license,
    credit: song.credit,
    sourceText: song.source || null,
    sourceUrl: song.sourceUrl,
    coverUrl: song.files.cover ? catalogFileUrl(base, song.files.cover) : null,
    charter: song.charter ?? (song.chartOrigin === "authored" && /frets on fire/i.test(song.source) ? "Frets on Fire pack" : null),
    chartOrigin: song.chartOrigin,
    difficulties: parts ? difficultiesOf(parts) : DIFFICULTIES.filter((d) => song.difficulties.includes(d)),
    parts,
    // Catalog charts are Frets on Fire guitar charts unless the chart says otherwise.
    instruments: parts ? instrumentsOf(parts) : ["guitar"],
    bpm: summary?.bpm ?? null,
    album: summary?.album ?? null,
    format: contentsOf(catalogFiles(song), summary)?.format ?? null,
    contents: contentsOf(catalogFiles(song), summary),
    sharedBy: null,
    published: null,
    files,
    totalSize: files.reduce((n, f) => n + f.size, 0),
    hasAudio: true,
    deepLink: deepLink("official", song.id),
    listedAt,
  };
}

export function fromCommunity(l: Listing, summary: ChartSummary | null = null): ExploreItem {
  const parts = summary?.parts ?? null;
  const files = l.files.map((f) => ({
    role: f.role,
    label: fileRoles[f.role as FileRole]?.label ?? f.role,
    size: f.size,
    sha256: f.sha256 ?? null,
    url: `/explore/${l.id}/files/${f.role}`,
  }));
  const contents = contentsOf(l.files, summary);
  const pkg = l.files.find((f) => f.role === "package");
  const hasAudio = contents ? contents.stems.length > 0 : false;
  // The game opens links to loose notes.mid + song.ogg uploads (game/src/Catalog/SourceSong.cs); everything else installs from Explore in the game.
  const playable = l.files.some((f) => f.role === "chart" && f.format === "mid") && l.files.some((f) => f.role === "song");
  return {
    source: "community",
    kind: hasAudio ? "song" : "chart",
    id: l.id,
    href: `/explore/${l.id}`,
    title: l.title,
    artist: l.artist,
    durationSec: l.durationSec,
    license: l.license,
    credit: l.credit,
    sourceText: null,
    sourceUrl: l.sourceUrl,
    coverUrl: l.files.some((f) => f.role === "cover") ? `/explore/${l.id}/files/cover` : null,
    charter: l.chartAuthor,
    // The uploader says whether the chart came from LEARN ("Generated by Riffover") or was made by hand.
    chartOrigin: l.chartOrigin ?? null,
    difficulties: difficultiesOf(parts),
    parts,
    instruments: instrumentsOf(parts),
    bpm: summary?.bpm ?? null,
    album: summary?.album ?? null,
    format: contents?.format ?? ((pkg?.format as SongFormat | undefined) || null),
    contents,
    sharedBy: l.uploader,
    published: l.trackKey && l.chartVersion ? { version: l.chartVersion, how: l.chartHow, updatedAt: l.updatedAt.toISOString() } : null,
    files,
    totalSize: files.reduce((n, f) => n + f.size, 0),
    hasAudio,
    deepLink: playable ? deepLink("community", l.id) : null,
    listedAt: (l.reviewedAt ?? l.submittedAt)?.toISOString() ?? null,
  };
}

/** How a listing is delivered, as its listing page says it: "Song folder (notes.mid)", "notes.chart", ".sng package", "Song folder (zip)". */
export const formatLabel: Record<SongFormat, string> = {
  mid: "Song folder (notes.mid)",
  chart: "notes.chart",
  sng: ".sng package",
  zip: "Song folder (zip)",
};

/** The same, short, for cards and the line above the results. */
export const formatShort: Record<SongFormat, string> = { mid: "notes.mid", chart: "notes.chart", sng: ".sng", zip: "Zip" };

/** "Chart only", or "Chart + audio stems: song, guitar, drums". */
export function contentsLine(c: SongContents) {
  return c.stems.length ? `Chart + audio stems: ${c.stems.join(", ")}` : "Chart only";
}

export type ExploreSort = "new" | "top" | "title" | "artist";

const cmp = (a: string, b: string) => a.localeCompare(b, "en", { sensitivity: "base" });

/** Sorted for Explore: newest first (catalog songs carry the catalog's date), or by title or artist. */
export function sortListings(items: ExploreItem[], sort: ExploreSort = "new"): ExploreItem[] {
  return [...items].sort((a, b) => {
    if (sort === "title") return cmp(a.title, b.title) || cmp(a.artist, b.artist);
    if (sort === "artist") return cmp(a.artist, b.artist) || cmp(a.title, b.title);
    if (sort === "top") {
      const d = wilsonLowerBound(b.rating ?? NO_VOTES) - wilsonLowerBound(a.rating ?? NO_VOTES);
      if (d) return d;
    }
    return (b.listedAt ?? "").localeCompare(a.listedAt ?? "") || cmp(a.artist, b.artist) || cmp(a.title, b.title);
  });
}

/** Catalog songs and community uploads as one list, newest first. */
export const mergeListings = (catalog: ExploreItem[], community: ExploreItem[]) => sortListings([...catalog, ...community], "new");

/** Total notes of a part at a difficulty, if known. */
export const notesAt = (i: ExploreItem, inst: Instrument, d: Difficulty) => i.parts?.[inst]?.[d] ?? null;

export function formatSize(bytes: number) {
  if (bytes >= 1_000_000) return `${(bytes / 1_000_000).toFixed(1)} MB`;
  return `${Math.max(1, Math.round(bytes / 1000))} KB`;
}

export function formatLength(sec: number | null) {
  if (!sec) return null;
  return `${Math.floor(sec / 60)}:${String(Math.floor(sec % 60)).padStart(2, "0")}`;
}
