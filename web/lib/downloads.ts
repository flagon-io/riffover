import type { BuildDownload, BuildPlatform } from "@/lib/builds";

/*
 * The download page's view of a dev build: every file, each for one system, ready for the client card.
 * lib/builds.ts reads the manifest (and fills in Windows' two files for an older one); lib/download-build.ts
 * turns it into this. Client-safe: only types come from builds.ts, which uses server-only caching.
 */

export const downloadPlatforms: readonly BuildPlatform[] = ["windows", "macos", "linux"];

/** One file, ready for the client: size already in words. */
export type OfferFile = { platform: BuildPlatform; kind: BuildDownload["kind"]; url: string; size: string; label: string };

/** The newest build as the download card needs it. Null: no build yet. */
export type DownloadBuild = { build: number; date: string; files: OfferFile[] } | null;

/** How each system is named: `short` in buttons, `long` with what it runs on. */
export const platformNames: Record<BuildPlatform, { short: string; long: string }> = {
  windows: { short: "Windows", long: "Windows 10 and 11" },
  macos: { short: "macOS", long: "macOS 11 or later" },
  linux: { short: "Linux", long: "Linux (x86_64)" },
};

/** What a file is, in a link: "Installer", "Portable zip", "App (zip)", "tar.gz". */
export function fileLabel(d: Pick<BuildDownload, "kind" | "name">): string {
  if (d.kind === "installer") return "Installer";
  if (d.kind === "app") return "App (zip)";
  return /\.(tar\.gz|tgz)$/i.test(d.name) ? "tar.gz" : "Portable zip";
}

/** A build's files for one system, main file first (the installer before the portable zip on Windows). */
export function filesFor(build: DownloadBuild, platform: BuildPlatform): OfferFile[] {
  return build ? build.files.filter((f) => f.platform === platform) : [];
}

/** Where the docs say what works on macOS and Linux today. */
export const comingToMacLinux = "/docs/getting-started#whats-coming-to-macos-and-linux";

/** "Windows", "Windows and macOS", "Windows, macOS and Linux". */
export const listOf = (names: string[]) => (names.length < 2 ? (names[0] ?? "") : `${names.slice(0, -1).join(", ")} and ${names[names.length - 1]}`);
