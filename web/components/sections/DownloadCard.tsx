"use client";

import { type MouseEvent, type ReactNode, useRef, useState, useSyncExternalStore } from "react";
import InstallGuide from "@/components/sections/InstallGuide";
import PaidTo from "@/components/sections/PaidTo";
import { SupportNotice } from "@/components/sections/SupportAmount";
import type { BuildPlatform } from "@/lib/builds";
import { type DownloadBuild, type OfferFile, downloadPlatforms, filesFor, listOf, onMacLinux, platformNames } from "@/lib/downloads";
import { showInstallGuide } from "@/lib/install-guide";
import { formatDollars, support } from "@/lib/support";

export type { DownloadBuild } from "@/lib/downloads";

export type Os = BuildPlatform | "chromeos" | "mobile";

/** How the card names a system it has no build for: "Riffover isn't out for ChromeOS yet." */
const osName = (os: Os) => (os === "chromeos" ? "ChromeOS" : os === "mobile" ? "phones and tablets" : platformNames[os].short);

/**
 * Best guess at the system it's running on. iPads that ask for the desktop site say "Macintosh", so a Mac
 * with a touch screen counts as a tablet.
 */
export function detectOs(ua: string, touchPoints = 0): Os {
  if (/Android|iPhone|iPad|iPod|Mobile/.test(ua) || (/Macintosh/.test(ua) && touchPoints > 1)) return "mobile";
  if (/Windows/.test(ua)) return "windows";
  if (/Mac OS X|Macintosh/.test(ua)) return "macos";
  if (/CrOS/.test(ua)) return "chromeos";
  if (/Linux|X11/.test(ua)) return "linux";
  return "windows";
}

/** What to expect the first time it runs (the builds are unsigned), per system. */
const firstLaunch: Record<BuildPlatform, string> = {
  windows: "Unsigned for now: if SmartScreen warns you, choose More info, then Run anyway.",
  macos: "Unsigned for now: the first time, right-click Riffover and choose Open.",
  linux: "Extract it and run Riffover.x86_64 (needs Vulkan).",
};

/** macOS and Linux have builds; one the dev release is missing is only waiting for the next build. */
const nextBuild = (os: Os) => os === "macos" || os === "linux";

const noop = () => () => {};
// A string, so useSyncExternalStore sees the same value each time.
const detect = () => detectOs(navigator.userAgent, navigator.maxTouchPoints);

/**
 * What the card offers on a system: its own files when the build has them ("native"), otherwise another
 * system's (Windows first) for another computer. `files` is empty only when there's no build at all.
 */
export function pickOffer(build: DownloadBuild, os: Os): { native: boolean; platform: BuildPlatform; files: OfferFile[] } {
  if (os !== "chromeos" && os !== "mobile") {
    const own = filesFor(build, os);
    if (own.length) return { native: true, platform: os, files: own };
    if (!build) return { native: os === "windows", platform: "windows", files: [] };
  }
  const other = downloadPlatforms.find((p) => filesFor(build, p).length) ?? "windows";
  return { native: false, platform: other, files: filesFor(build, other) };
}

/**
 * The page's download card. `support` (Stripe is set up): $10 is the amount we ask, right at the button: the
 * primary path is "Support & download", a plain form POST to Stripe Checkout that lands on the thank-you page
 * with the download; beside it, "Download free" is the file itself, one click, never through checkout. Without
 * Stripe it's the free download alone. `plain` drops the headline, for the thank-you page.
 *
 * The server renders the Windows card and the client swaps in its guess on hydration; every system's card has
 * the same rows, so nothing below moves. While showInstallGuide is on, a click on a Windows download also opens
 * the install steps in a window; the download has started by then.
 */
export default function DownloadCard({ build, support: asking = false, plain = false }: { build: DownloadBuild; support?: boolean; plain?: boolean }) {
  const os = useSyncExternalStore(noop, detect, (): Os => "windows");
  const [started, setStarted] = useState(false);
  const [copied, setCopied] = useState(false);
  const [guide, setGuide] = useState<{ kind: "installer" | "zip"; url: string } | null>(null);
  const [guideOpen, setGuideOpen] = useState(false);
  const opener = useRef<HTMLElement | null>(null);

  const offer = pickOffer(build, os);
  const main = offer.files[0] ?? null;
  const extra = offer.files[1] ?? null;
  const name = platformNames[offer.platform];
  const ask = asking && !!main;
  const amount = formatDollars(support.suggested);

  /** A download link (data-kind) was clicked: its default action, the download, goes ahead; this only adds the steps. */
  function downloaded(e: MouseEvent<HTMLAnchorElement>) {
    setStarted(true);
    const link = e.currentTarget;
    // The install steps are written for Windows (SmartScreen, the installer); other systems get the page's section.
    if (!showInstallGuide || link.dataset.platform !== "windows") return;
    opener.current = link;
    setGuide({ kind: link.dataset.kind === "portable" ? "zip" : "installer", url: link.href });
    setGuideOpen(true);
  }

  async function copyLink() {
    try {
      await navigator.clipboard.writeText(window.location.href.split(/[?#]/)[0]);
      setCopied(true);
    } catch {
      setCopied(false);
    }
  }

  const fileLink = (f: OfferFile, className: string, children: ReactNode) => (
    <a href={f.url} rel="noopener" data-platform={f.platform} data-kind={f.kind} onClick={downloaded} className={className}>
      {children}
    </a>
  );
  const quiet = "underline underline-offset-4 hover:text-white";

  return (
    <div className="mx-auto max-w-2xl text-center">
      {/* Row 1: which system this is for, or that it isn't out there yet. */}
      <p className={`eyebrow text-[11px] ${offer.native ? "text-white/60" : "text-amber"}`}>
        {offer.native ? <>For {name.long}</> : nextBuild(os) ? <>Next dev build</> : <>Coming later</>}
      </p>

      {/* Row 2: the headline. Natively, the amount we ask (or free); elsewhere, what's on offer instead. */}
      {!plain && (
        <>
          <div className="mt-3 flex min-h-24 flex-col items-center justify-center sm:min-h-28">
            {offer.native && ask ? (
              <p className="flex items-center justify-center gap-3">
                <span className="font-display text-7xl leading-none text-white sm:text-8xl">{amount}</span>
                <span className="eyebrow text-left text-[11px] leading-snug text-amber">
                  Suggested
                  <br />
                  support
                </span>
              </p>
            ) : offer.native ? (
              <p className="font-display text-7xl uppercase leading-none text-white sm:text-8xl">Free</p>
            ) : (
              <p className="text-balance text-2xl font-bold leading-tight text-white sm:text-3xl">
                {nextBuild(os) ? <>The {osName(os)} build is coming in the next dev build.</> : <>Riffover isn&apos;t out for {osName(os)} yet.</>}
              </p>
            )}
          </div>
          <p className="mx-auto mt-3 min-h-15 max-w-lg text-balance text-sm leading-relaxed text-white/65 sm:min-h-12">
            {!offer.native
              ? nextBuild(os)
                ? `Until then, here's the ${name.short} download, for another computer. Every system's is listed below.`
                : `It's on ${listOf(downloadPlatforms.filter((p) => filesFor(build, p).length).map((p) => platformNames[p].short)) || name.short} today, and meant for every system. There's no date for this one yet. Want it on a computer?`
              : ask
                ? "It's what we ask, if you can: it keeps Riffover going and unlocks nothing. The free download is the whole game."
                : "You don't need to sign in to play, and there are no song packs to buy."}
          </p>
        </>
      )}

      {/* Row 3: the buttons. Supporting goes to checkout; the free download is the file, straight away. */}
      <div className={`flex flex-col items-center gap-3 ${plain ? "mt-5" : "mt-7"}`}>
        {main ? (
          <div className={`grid w-full gap-3 ${ask ? "sm:grid-cols-2" : "justify-items-center"}`}>
            {ask && (
              <form method="post" action="/download/checkout" className="contents">
                <input type="hidden" name="amount" value={support.suggested} />
                <button type="submit" className={`btn btn-lg w-full min-w-0 gap-2.5 px-4 max-sm:tracking-widest sm:px-5 ${offer.native ? "btn-primary" : "btn-secondary"}`}>
                  <HeartIcon />
                  {offer.native ? `Support & download · ${amount}` : `Support · ${amount}`}
                </button>
              </form>
            )}
            {fileLink(
              main,
              `btn btn-lg w-full ${ask ? "min-w-0 gap-2.5 px-4 max-sm:tracking-widest sm:px-5" : "min-w-0 gap-3 max-sm:px-5 sm:w-auto sm:min-w-80"} ${offer.native && !ask ? "btn-primary" : "btn-secondary"}`,
              <>
                <DownloadIcon />
                {offer.native && ask ? "Download free" : `Download for ${name.short}`}
              </>,
            )}
          </div>
        ) : (
          <span className="btn btn-lg w-full gap-3 bg-amber/10 text-amber sm:w-auto sm:min-w-80">
            <span className="size-2 animate-pulse rounded-full bg-amber" aria-hidden="true" />
            Builds on the way
          </span>
        )}
        <p className="font-mono text-xs text-white/60">
          {build && main ? (
            <>
              Pre-alpha build #{build.build} · {build.date} · {main.size}
            </>
          ) : (
            "Pre-alpha builds are on the way"
          )}
        </p>
        {/* The first launch on this system: every system has the line, so swapping systems moves nothing. */}
        <p className="mx-auto min-h-15 max-w-lg text-balance text-xs leading-relaxed text-white/55 sm:min-h-10">
          {firstLaunch[offer.platform]}
          {offer.platform !== "windows" && (
            <>
              {" "}
              <a href={onMacLinux} className={quiet}>
                What to know
              </a>
            </>
          )}
        </p>
      </div>
      {ask && <SupportNotice className="mx-auto mt-4 max-w-lg" />}
      {ask && <PaidTo className="mx-auto mt-4 max-w-lg text-balance" />}

      {/* Row 4: after the click, or the other ways to get it. Always the same height, so it can change in place. */}
      <p role="status" className="mx-auto mt-5 min-h-10 max-w-lg text-sm leading-relaxed text-white/70 sm:min-h-5">
        {started && main ? (
          <>
            Your download has started. Next,{" "}
            <a href="/download#install" className="font-semibold text-amber underline underline-offset-4 hover:text-amber-hot">
              {main.kind === "installer" ? "run the installer" : "see how to install"}
            </a>
            . Nothing yet?{" "}
            <a href={main.url} rel="noopener" className={quiet}>
              Try again
            </a>
            .
          </>
        ) : os === "mobile" ? (
          <>
            <button type="button" onClick={copyLink} className="font-semibold text-amber underline underline-offset-4 hover:text-amber-hot">
              {copied ? "Link copied" : "Copy this page's link"}
            </button>{" "}
            to open it on your computer.
          </>
        ) : (
          <>
            {extra && (
              <>
                {fileLink(extra, quiet, `${extra.label} (${extra.size})`)}
                {" · "}
              </>
            )}
            {ask && (
              <>
                <a href="/download#support" className={quiet}>
                  Another amount
                </a>
                {" · "}
              </>
            )}
            <a href="/download#platforms" className={quiet}>
              Other systems
            </a>
          </>
        )}
      </p>
      {guide && <InstallGuide open={guideOpen} kind={guide.kind} url={guide.url} returnTo={opener} onClose={() => setGuideOpen(false)} />}
    </div>
  );
}

function DownloadIcon() {
  return (
    <svg viewBox="0 0 24 24" className="size-5" fill="none" stroke="currentColor" strokeWidth={2.4} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M12 4v11M7 10l5 5 5-5M5 20h14" />
    </svg>
  );
}

function HeartIcon() {
  return (
    <svg viewBox="0 0 24 24" className="size-5" fill="none" stroke="currentColor" strokeWidth={2.4} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M12 20s-7-4.4-7-10a4 4 0 0 1 7-2.6A4 4 0 0 1 19 10c0 5.6-7 10-7 10z" />
    </svg>
  );
}
