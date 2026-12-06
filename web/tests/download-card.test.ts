import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import DownloadCard, { detectOs, pickOffer } from "@/components/sections/DownloadCard";
import { parseDevBuild } from "@/lib/builds";
import { downloadBuild } from "@/lib/download-build";
import { filesFor } from "@/lib/downloads";

const base = "https://github.com/flagon-io/riffover/releases/download/dev";
const asset = (name: string, size = 98_000_000) => ({ name, url: `${base}/${name}`, sha256: "ab".repeat(32), size });

/** Today's manifest: Windows' installer and zip only. */
const windowsOnly = {
  channel: "dev",
  version: "0.1.0",
  build: 42,
  commit: "abc1234",
  date: "2026-12-05T12:00:00Z",
  installer: asset("RiffoverSetup.exe"),
  portable: asset("Riffover-windows-portable.zip"),
};

/** A manifest with every system, listed out of order. */
const everyOs = {
  ...windowsOnly,
  downloads: [
    { platform: "linux", kind: "portable", ...asset("Riffover-linux-x86_64.tar.gz") },
    { platform: "windows", kind: "portable", ...asset("Riffover-windows-portable.zip") },
    { platform: "macos", kind: "app", ...asset("Riffover-macos.zip") },
    { platform: "windows", kind: "installer", ...asset("RiffoverSetup.exe") },
  ],
};

const render = (props: Parameters<typeof DownloadCard>[0]) => renderToStaticMarkup(createElement(DownloadCard, props));
/** Every <a ...>…</a> in the markup. */
const anchors = (html: string) => [...html.matchAll(/<a\b([^>]*)>(.*?)<\/a>/g)].map((m) => ({ attrs: m[1], text: m[2].replace(/<[^>]+>/g, "") }));
const href = (attrs: string) => /href="([^"]*)"/.exec(attrs)?.[1].replaceAll("&amp;", "&");

describe("download card", () => {
  const build = downloadBuild(parseDevBuild(windowsOnly));

  it("asks $10 at the button, with the free download right beside it, never through checkout", () => {
    const html = render({ build, support: true });
    expect(html).toContain("Support &amp; download · $10");
    expect(html).toContain('action="/download/checkout"');
    expect(html).toContain('name="amount" value="10"');

    const free = anchors(html).find((a) => a.text.includes("Download free"));
    expect(free).toBeDefined();
    // The free button is the installer itself: no checkout, no form, no page in between.
    expect(href(free!.attrs)).toBe(`${base}/RiffoverSetup.exe`);
    // And it isn't inside the checkout form.
    const form = html.slice(html.indexOf("<form"), html.indexOf("</form>"));
    expect(form).not.toContain("Download free");
    expect(form).not.toContain("<a ");
    // No link anywhere on the card leads to checkout.
    for (const a of anchors(html)) expect(href(a.attrs)).not.toContain("checkout");
  });

  it("is the free download alone without Stripe: no $10, no checkout", () => {
    const html = render({ build, support: false });
    expect(html).not.toContain("$10");
    expect(html).not.toContain("checkout");
    expect(html).not.toContain("<form");
    expect(html).toContain(">Free<");
    const main = anchors(html).find((a) => a.text.includes("Download for Windows"));
    expect(href(main!.attrs)).toBe(`${base}/RiffoverSetup.exe`);
  });

  it("drops the ask on the thank-you page", () => {
    const html = render({ build, support: false, plain: true });
    expect(html).not.toContain("$10");
    expect(anchors(html).some((a) => a.text.includes("Download for Windows"))).toBe(true);
  });

  it("never asks with no build to download", () => {
    const html = render({ build: null, support: true });
    expect(html).not.toContain("$10");
    expect(html).not.toContain("<form");
    expect(html).toContain("Builds on the way");
  });

  it("never uses selling words", () => {
    for (const support of [true, false]) {
      const text = render({ build, support }).replace(/<[^>]+>/g, " ");
      expect(text).not.toMatch(/\b(price|cost|discount|coupon|sale|pay what you want|steam)\b/i);
    }
  });
});

describe("the visitor's system", () => {
  it("reads the user agent", () => {
    expect(detectOs("Mozilla/5.0 (Windows NT 10.0; Win64; x64)")).toBe("windows");
    expect(detectOs("Mozilla/5.0 (Macintosh; Intel Mac OS X 14_0)")).toBe("macos");
    expect(detectOs("Mozilla/5.0 (Macintosh; Intel Mac OS X 14_0)", 5)).toBe("mobile");
    expect(detectOs("Mozilla/5.0 (X11; Linux x86_64)")).toBe("linux");
    expect(detectOs("Mozilla/5.0 (X11; CrOS x86_64 14541.0.0)")).toBe("chromeos");
    expect(detectOs("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) Mobile")).toBe("mobile");
  });

  it("offers each system its own build when there is one, main file first", () => {
    const build = downloadBuild(parseDevBuild(everyOs));
    expect(build!.files.map((f) => `${f.platform}/${f.kind}`)).toEqual(["windows/installer", "windows/portable", "macos/app", "linux/portable"]);
    expect(pickOffer(build, "macos")).toMatchObject({ native: true, platform: "macos", files: [{ label: "App (zip)" }] });
    expect(pickOffer(build, "linux")).toMatchObject({ native: true, platform: "linux", files: [{ label: "tar.gz" }] });
    expect(pickOffer(build, "windows").files.map((f) => f.label)).toEqual(["Installer", "Portable zip"]);
    expect(filesFor(build, "linux")[0].url).toBe(`${base}/Riffover-linux-x86_64.tar.gz`);
  });

  it("offers Windows for another computer where there's no build yet", () => {
    const build = downloadBuild(parseDevBuild(windowsOnly));
    expect(pickOffer(build, "macos")).toMatchObject({ native: false, platform: "windows" });
    expect(pickOffer(build, "mobile")).toMatchObject({ native: false, platform: "windows" });
    expect(pickOffer(null, "windows")).toMatchObject({ native: true, files: [] });
  });
});
