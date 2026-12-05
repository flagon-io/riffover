import { cacheLife } from "next/cache";
import { sha256Hex } from "@/lib/discover/validate";
import { type ChartSummary, chartSummary } from "@/lib/discover/chart-stats";
import { approvedChartBytes } from "./submissions";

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
    return chartSummary(bytes, url.toLowerCase().endsWith(".json") ? "json" : "mid");
  } catch {
    return null;
  }
}

/** The same for an approved community upload (keyed by its chart's sha256, so a new chart is read again). */
export async function communityChartParts(id: string, sha256: string): Promise<ChartSummary | null> {
  "use cache";
  cacheLife("max");
  void sha256;
  try {
    const chart = await approvedChartBytes(id);
    if (!chart || chart.bytes.length > MAX_CHART_BYTES) return null;
    return chartSummary(chart.bytes, chart.ext === "json" ? "json" : "mid");
  } catch {
    return null;
  }
}
