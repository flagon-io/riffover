import { describe, expect, it } from "vitest";
import { downloadsFor, downloadsOf, parseDevBuild } from "@/lib/builds";

const base = "https://github.com/flagon-io/riffover/releases/download/dev";
const asset = (name: string, size = 1000) => ({
    name,
    url: `${base}/${name}`,
    sha256: "ab".repeat(32),
    size,
});

/** latest.json as .github/workflows/dev-build.yml writes it, with every OS. */
const manifest = {
    channel: "dev",
    version: "0.1.0",
    build: 42,
    commit: "abc1234",
    date: "2026-12-05T12:00:00Z",
    installer: asset("RiffoverSetup.exe"),
    portable: asset("Riffover-windows-portable.zip"),
    downloads: [
        {
            platform: "linux",
            kind: "portable",
            ...asset("Riffover-linux-x86_64.tar.gz"),
        },
        {
            platform: "windows",
            kind: "installer",
            ...asset("RiffoverSetup.exe"),
        },
        {
            platform: "windows",
            kind: "portable",
            ...asset("Riffover-windows-portable.zip"),
        },
        { platform: "macos", kind: "app", ...asset("Riffover-macos.zip") },
    ],
};

describe("dev build manifest", () => {
    it("reads every OS's downloads, Windows first", () => {
        const build = parseDevBuild(manifest)!;
        expect(build.installer.name).toBe("RiffoverSetup.exe");
        expect(
            downloadsOf(build).map((d) => `${d.platform}/${d.kind}`),
        ).toEqual([
            "windows/installer",
            "windows/portable",
            "macos/app",
            "linux/portable",
        ]);
        expect(downloadsFor(build, "macos")).toEqual([
            { platform: "macos", kind: "app", ...asset("Riffover-macos.zip") },
        ]);
        expect(downloadsFor(build, "linux")[0].name).toBe(
            "Riffover-linux-x86_64.tar.gz",
        );
    });

    it("gives Windows' two downloads for a manifest from before macOS and Linux", () => {
        const old: Partial<typeof manifest> = { ...manifest };
        delete old.downloads;
        const build = parseDevBuild(old)!;
        expect(downloadsOf(build).map((d) => d.name)).toEqual([
            "RiffoverSetup.exe",
            "Riffover-windows-portable.zip",
        ]);
        expect(downloadsFor(build, "macos")).toEqual([]);
    });

    it("drops downloads it doesn't understand", () => {
        const build = parseDevBuild({
            ...manifest,
            downloads: [
                ...manifest.downloads,
                { platform: "amiga", kind: "app", ...asset("x.adf") },
                { platform: "linux", kind: "portable" },
            ],
        })!;
        expect(downloadsOf(build)).toHaveLength(4);
    });

    it("offers nothing without a build number or an installer", () => {
        expect(parseDevBuild(null)).toBeNull();
        expect(parseDevBuild({ ...manifest, build: 0 })).toBeNull();
        expect(
            parseDevBuild({ ...manifest, installer: { name: "x" } }),
        ).toBeNull();
    });
});
