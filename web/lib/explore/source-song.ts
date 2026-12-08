import type { Listing } from "@/lib/server/submissions";
import { formatOf, spdxId } from "@riffover/source/licenses";
import { type CatalogSong, catalogFileUrl } from "./catalog";

/**
 * The "Song" object of the source protocol (docs/search-protocol.md): what a source returns for a song,
 * and what the game installs from. Explore's entry routes answer in this shape:
 *   GET /explore/<submission id>/entry   an approved community upload (signed, short-lived file URLs)
 *   GET /explore/songs/<catalog id>/entry a catalog song (public cdn.riffover.com URLs)
 * The game reads it with game/src/Catalog/SourceSong.cs.
 */
export type SourceFile = { role: string; format: string; url: string; size: number; sha256: string };

export type SourceSong = {
  id: string;
  title: string;
  artist: string;
  durationSec: number;
  recording?: string;
  charter?: string;
  chartOrigin?: "authored" | "generated";
  license: { id: string; name: string; url: string | null; credit: string };
  cover?: string;
  updatedAt?: string;
  files: SourceFile[];
};

export { formatOf, spdxId };

export function catalogSourceSong(song: CatalogSong, base: string): SourceSong {
  const files = Object.entries(song.files).map(([role, f]) => ({
    role,
    format: formatOf(f.path),
    url: catalogFileUrl(base, f),
    size: f.size,
    sha256: f.sha256,
  }));
  return {
    id: song.id,
    title: song.title,
    artist: song.artist,
    durationSec: song.durationSec ?? 0,
    ...(song.sourceUrl ? { recording: song.sourceUrl } : {}),
    ...(song.charter ? { charter: song.charter } : {}),
    ...(song.chartOrigin ? { chartOrigin: song.chartOrigin } : {}),
    license: { id: spdxId(song.license.id), name: song.license.name, url: song.license.url, credit: song.credit },
    ...(song.files.cover ? { cover: catalogFileUrl(base, song.files.cover) } : {}),
    files,
  };
}

/**
 * An approved upload as a Song. `urls` holds each file's download URL by role (signed and short-lived when the
 * bucket is private). Files without a recorded sha256 are left out: the game would refuse them anyway.
 */
export function communitySourceSong(l: Listing, pageUrl: string, urls: Record<string, string>, coverUrl: string | null): SourceSong {
  const files: SourceFile[] = [];
  for (const f of l.files) {
    const url = urls[f.role];
    if (!url || !f.sha256) continue;
    files.push({ role: f.role, format: f.format, url, size: f.size, sha256: f.sha256 });
  }
  return {
    id: l.id,
    title: l.title,
    artist: l.artist,
    durationSec: l.durationSec ?? 0,
    recording: pageUrl,
    charter: l.chartAuthor,
    chartOrigin: l.chartOrigin,
    license: { id: spdxId(l.license.id), name: l.license.name, url: l.license.url, credit: l.credit },
    ...(coverUrl ? { cover: coverUrl } : {}),
    ...(l.reviewedAt ? { updatedAt: l.reviewedAt.toISOString() } : {}),
    files,
  };
}
