import { type BuildDownload, type DevBuild, downloadsOf, formatBuildDate, formatSize } from "@/lib/builds";
import { type DownloadBuild, downloadPlatforms, fileLabel } from "@/lib/downloads";

/* The server half of lib/downloads.ts: from the manifest to what the page and its client card show. */

/** Within a system, the main file first: the installer (or the app) before a portable copy. */
const kindOrder: readonly BuildDownload["kind"][] = ["installer", "app", "portable"];

/** Every file of a build in the page's order: Windows, macOS, Linux, and the main file first within each. */
export function pageDownloads(dev: DevBuild): BuildDownload[] {
  return downloadsOf(dev).sort(
    (a, b) => downloadPlatforms.indexOf(a.platform) - downloadPlatforms.indexOf(b.platform) || kindOrder.indexOf(a.kind) - kindOrder.indexOf(b.kind),
  );
}

/** The card's build, from the manifest (or null when there's nothing to offer). */
export function downloadBuild(dev: DevBuild | null): DownloadBuild {
  if (!dev) return null;
  return {
    build: dev.build,
    date: formatBuildDate(dev.date),
    files: pageDownloads(dev).map((d) => ({ platform: d.platform, kind: d.kind, url: d.url, size: formatSize(d.size), label: fileLabel(d) })),
  };
}
