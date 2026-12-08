import type { Listing } from "@/lib/server/submissions";
import { type ChartSummary } from "@riffover/source/chart-stats";
import { formatOf, spdxId } from "@riffover/source/licenses";
import { partsOf, type ProtocolFile, type ProtocolSong } from "@riffover/source/protocol";
import { type CatalogSong, catalogFileUrl } from "./catalog";

export * from "@riffover/source/protocol";

/**
 * Riffover's official source (api.riffover.com/explore): the protocol's Song built from a catalog song or
 * an approved upload. Everything else about the protocol (queries, search, the endpoints) is the shared
 * package in packages/source, which the song server players run uses too.
 */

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

