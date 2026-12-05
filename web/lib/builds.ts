import { cacheLife } from "next/cache";
import { site } from "@/lib/site";

/** One file of a development build, as latest.json describes it. */
export type BuildAsset = { name: string; url: string; sha256: string; size: number };

/** latest.json from the rolling "dev" release, written by .github/workflows/dev-build.yml. */
export type DevBuild = {
  channel: string;
  version: string;
  build: number;
  commit: string;
  date: string;
  installer: BuildAsset;
  portable?: BuildAsset;
};

/**
 * The newest development build, straight from its GitHub release. The download page is prerendered
 * with it and refreshed in the background (every minute or so), so a new build shows up on the site
 * without a deploy. Null when there's no build to offer yet (or GitHub can't be reached), and the
 * page falls back to "builds on the way" rather than linking to a file that isn't there.
 */
export async function getDevBuild(): Promise<DevBuild | null> {
  "use cache";
  cacheLife("minutes");
  try {
    const res = await fetch(site.downloads.manifest, { redirect: "follow" });
    if (!res.ok) return null;
    const build = (await res.json()) as DevBuild;
    return build?.installer?.url && build.build > 0 ? build : null;
  } catch {
    return null;
  }
}

export const formatSize = (bytes: number) => `${Math.round(bytes / 1_000_000)} MB`;

export const formatBuildDate = (iso: string) =>
  new Date(iso).toLocaleDateString("en-US", { month: "short", day: "numeric", year: "numeric", timeZone: "UTC" });
