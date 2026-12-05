import { cacheLife } from "next/cache";
import { type ChartSummary, chartFormatOf, chartSummary } from "@/lib/discover/chart-stats";
import { songSummary } from "@/lib/discover/song-summary";
import { serverInflate, sha256Hex } from "@/lib/discover/validate";
import { approvedSongFiles } from "./submissions";

/** Charts never change under the same sha256, so their summaries are cached for as long as the cache keeps them. */
const MAX_CHART_BYTES = 2 * 1024 * 1024;

/** Parts, difficulties and note counts of a catalog song's chart, read from content.riffover.com once per sha256. */
export async function catalogChartParts(url: string, sha256: string): Promise<ChartSummary | null> {
  "use cache";
  cacheLife("max");
  try {
    const res = await fetch(url);
    if (!res.ok) return null;
    const bytes = new Uint8Array(await res.arrayBuffer());
    if (bytes.length > MAX_CHART_BYTES || sha256Hex(bytes) !== sha256.toLowerCase()) return null;
    return chartSummary(bytes, chartFormatOf(new URL(url).pathname) ?? "mid");
  } catch {
    return null;
  }
}

/**
 * The same for an approved community upload: its chart (and song.ini), or its package, read. Keyed by the
 * sha256 of the chart or package, so a new file is read again.
 */
export async function communityChartParts(id: string, sha256: string): Promise<ChartSummary | null> {
  "use cache";
  cacheLife("max");
  void sha256;
  try {
    const files = await approvedSongFiles(id);
    return files ? await songSummary(files, serverInflate) : null;
  } catch {
    return null;
  }
}
