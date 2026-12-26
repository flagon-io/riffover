import { cacheLife } from "next/cache";
import { site } from "@/lib/site";

/** One file of a development build, as latest.json describes it. */
export type BuildAsset = {
    name: string;
    url: string;
    sha256: string;
    size: number;
};

/** The operating systems a build has downloads for. */
export type BuildPlatform = "windows" | "macos" | "linux";

/**
 * One download in latest.json's `downloads`: a file for one OS. `kind` says what it is: "installer" (Windows setup,
 * updates itself), "portable" (unzip or extract and run: Windows zip, Linux tar.gz) or "app" (the macOS app, zipped).
 */
export type BuildDownload = BuildAsset & {
    platform: BuildPlatform;
    kind: "installer" | "portable" | "app";
};

/** latest.json from the rolling "dev" release, written by .github/workflows/dev-build.yml. */
export type DevBuild = {
    channel: string;
    version: string;
    build: number;
    commit: string;
    date: string;
    /** Windows' installer. The game's updater reads this one, so it stays where it was. */
    installer: BuildAsset;
    /** Windows' portable zip. */
    portable?: BuildAsset;
    /** Every download, per OS. Builds from before macOS and Linux have none; {@link downloadsOf} fills Windows' in. */
    downloads?: BuildDownload[];
    /** The last builds' patch notes, newest first; lib/patch-notes.ts only looks at which build is which. */
    whatsNew?: { build: number; title: string }[];
};

const platforms: readonly BuildPlatform[] = ["windows", "macos", "linux"];
const kinds: readonly BuildDownload["kind"][] = [
    "installer",
    "portable",
    "app",
];

const isAsset = (a: unknown): a is BuildAsset =>
    !!a &&
    typeof a === "object" &&
    typeof (a as BuildAsset).name === "string" &&
    typeof (a as BuildAsset).url === "string" &&
    (a as BuildAsset).url.length > 0 &&
    typeof (a as BuildAsset).sha256 === "string" &&
    typeof (a as BuildAsset).size === "number";

/** latest.json as parsed JSON → a build to offer, or null when it's missing what the page needs. Unknown downloads are dropped. */
export function parseDevBuild(json: unknown): DevBuild | null {
    const b = json as DevBuild | null;
    if (
        !b ||
        typeof b !== "object" ||
        !isAsset(b.installer) ||
        !(typeof b.build === "number" && b.build > 0)
    )
        return null;
    const downloads = Array.isArray(b.downloads)
        ? b.downloads.filter(
              (d): d is BuildDownload =>
                  isAsset(d) &&
                  platforms.includes(d.platform) &&
                  kinds.includes(d.kind),
          )
        : undefined;
    return {
        ...b,
        portable: isAsset(b.portable) ? b.portable : undefined,
        downloads,
        whatsNew: Array.isArray(b.whatsNew)
            ? b.whatsNew.filter(
                  (n) =>
                      typeof n?.build === "number" &&
                      typeof n?.title === "string",
              )
            : undefined,
    };
}

/** Every download of a build, Windows first, then macOS, then Linux. An older manifest without `downloads` gives Windows' two. */
export function downloadsOf(build: DevBuild): BuildDownload[] {
    const list: BuildDownload[] = build.downloads?.length
        ? [...build.downloads]
        : [
              { ...build.installer, platform: "windows", kind: "installer" },
              ...(build.portable
                  ? [
                        {
                            ...build.portable,
                            platform: "windows" as const,
                            kind: "portable" as const,
                        },
                    ]
                  : []),
          ];
    return list.sort(
        (a, b) => platforms.indexOf(a.platform) - platforms.indexOf(b.platform),
    );
}

/** The downloads for one OS (installer before portable on Windows), empty when the build has none for it. */
export const downloadsFor = (build: DevBuild, platform: BuildPlatform) =>
    downloadsOf(build).filter((d) => d.platform === platform);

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
        const res = await fetch(site.downloads.manifest, {
            redirect: "follow",
        });
        if (!res.ok) return null;
        return parseDevBuild(await res.json());
    } catch {
        return null;
    }
}

export const formatSize = (bytes: number) =>
    `${Math.round(bytes / 1_000_000)} MB`;

export const formatBuildDate = (iso: string) =>
    new Date(iso).toLocaleDateString("en-US", {
        month: "short",
        day: "numeric",
        year: "numeric",
        timeZone: "UTC",
    });
