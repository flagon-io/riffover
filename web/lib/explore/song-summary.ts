import { type ChartFormat, type ChartSummary, chartSummary } from "@riffover/source/chart-stats";
import { analyzePackage } from "@riffover/source/formats/folder";
import { parseSongIni, songMeta } from "@riffover/source/formats/ini";
import type { Inflate } from "@riffover/source/formats/zip";

export type SongFile = { role: "chart" | "ini" | "package"; format: string; bytes: Uint8Array };

/**
 * A community upload's summary for its listing: parts, difficulties, note counts and tempo from the chart,
 * album and delay from the song.ini, and, for a package, what's inside it (which chart, which stems, album
 * art), read from the package itself. Null when there's nothing readable.
 */
export async function songSummary(files: SongFile[], inflate: Inflate): Promise<ChartSummary | null> {
  const pkg = files.find((f) => f.role === "package");
  if (pkg) {
    if (pkg.format !== "sng" && pkg.format !== "zip") return null;
    try {
      const a = await analyzePackage(pkg.bytes, pkg.format, inflate);
      return { ...a.summary, contents: { format: pkg.format, chart: a.chart, stems: a.stems, ini: !!a.ini, cover: a.cover } };
    } catch {
      return null;
    }
  }
  const chart = files.find((f) => f.role === "chart");
  if (!chart) return null;
  const s = chartSummary(chart.bytes, chart.format as ChartFormat);
  if (!s) return null;
  const ini = files.find((f) => f.role === "ini");
  const meta = ini ? songMeta(parseSongIni(ini.bytes)) : null;
  return { ...s, ...(meta?.album ? { album: meta.album } : {}), ...(meta?.delayMs ? { delayMs: meta.delayMs } : {}) };
}
