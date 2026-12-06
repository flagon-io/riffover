"use client";

import { type MouseEvent, useRef, useState, useSyncExternalStore } from "react";
import InstallGuide from "@/components/sections/InstallGuide";
import { showInstallGuide } from "@/lib/install-guide";

/** The newest build's files, as the server read them from the dev build's manifest. Null: no build yet. */
export type DownloadBuild = {
  build: number;
  date: string;
  installer: { url: string; size: string };
  portable: { url: string; size: string } | null;
} | null;

type Os = "windows" | "macos" | "linux" | "chromeos" | "mobile";

/** How the card names each system: "Riffover isn't out for macOS yet." */
const NAMES: Record<Os, string> = { windows: "Windows", macos: "macOS", linux: "Linux", chromeos: "ChromeOS", mobile: "phones and tablets" };

/**
 * Best guess at the system it's running on (a string, so useSyncExternalStore sees the same value each time).
 * iPads that ask for the desktop site say "Macintosh", so a Mac with a touch screen counts as a tablet.
 */
function detect(): Os {
  const ua = navigator.userAgent;
  if (/Android|iPhone|iPad|iPod|Mobile/.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1)) return "mobile";
  if (/Windows/.test(ua)) return "windows";
  if (/Mac OS X|Macintosh/.test(ua)) return "macos";
  if (/CrOS/.test(ua)) return "chromeos";
  if (/Linux|X11/.test(ua)) return "linux";
  return "windows";
}

const noop = () => () => {};

/**
 * The page's one big button. On Windows it's the installer, free, with the build's size and date beside it.
 * Anywhere else it says plainly that Riffover isn't out for that system yet and still offers the Windows
 * download, for another PC. The server renders the Windows card and the client swaps in its guess on
 * hydration; both cards have the same rows, so nothing below moves. While showInstallGuide is on, a click on
 * the installer or the zip also opens the install steps in a window; the download has started by then.
 */
export default function DownloadCard({ build }: { build: DownloadBuild }) {
  const os = useSyncExternalStore(noop, detect, (): Os => "windows");
  const [started, setStarted] = useState(false);
  const [copied, setCopied] = useState(false);
  const [guide, setGuide] = useState<{ kind: "installer" | "zip"; url: string } | null>(null);
  const [guideOpen, setGuideOpen] = useState(false);
  const opener = useRef<HTMLElement | null>(null);
  const onWindows = os === "windows";

  /** A download link (data-kind) was clicked: its default action, the download, goes ahead; this only adds the steps. */
  function downloaded(e: MouseEvent<HTMLAnchorElement>) {
    setStarted(true);
    if (!showInstallGuide) return;
    const link = e.currentTarget;
    opener.current = link;
    setGuide({ kind: link.dataset.kind === "zip" ? "zip" : "installer", url: link.href });
    setGuideOpen(true);
  }

  const meta = build ? (
    <>
      Pre-alpha build #{build.build} · {build.date} · {build.installer.size}
    </>
  ) : (
    "Pre-alpha builds are on the way"
  );

  async function copyLink() {
    try {
      await navigator.clipboard.writeText(window.location.href.split(/[?#]/)[0]);
      setCopied(true);
    } catch {
      setCopied(false);
    }
  }

  return (
    <div className="mx-auto max-w-2xl text-center">
      {/* Row 1: what this system gets. */}
      <p className="min-h-16 text-balance text-xl font-bold leading-tight text-white sm:min-h-0 sm:text-2xl">
        {onWindows ? (
          "Free for Windows 10 and 11."
        ) : (
          <>Riffover isn&apos;t out for {NAMES[os]} yet.</>
        )}
      </p>
      <p className="mx-auto mt-2 min-h-12 max-w-lg text-balance text-sm leading-relaxed text-white/65 sm:min-h-6">
        {onWindows
          ? "No account needed to play, and no song packs to buy."
          : "It's on Windows today, and meant for every system. There's no date for this one yet. Want it on a Windows PC?"}
      </p>

      {/* Row 2: the button. */}
      <div className="mt-7 flex flex-col items-center gap-3">
        {build ? (
          <a
            href={build.installer.url}
            rel="noopener"
            data-kind="installer"
            onClick={downloaded}
            className={`btn btn-lg w-full gap-3 sm:w-auto sm:min-w-80 ${onWindows ? "btn-primary" : "btn-secondary"}`}
          >
            <DownloadIcon />
            Download for Windows
          </a>
        ) : (
          <span className="btn btn-lg w-full gap-3 bg-amber/10 text-amber sm:w-auto sm:min-w-80">
            <span className="size-2 animate-pulse rounded-full bg-amber" aria-hidden="true" />
            Builds on the way
          </span>
        )}
        <p className="font-mono text-xs text-white/60">{meta}</p>
      </div>

      {/* Row 3: after the click, or the other ways to get it. Always one line tall, so it can change in place. */}
      <p role="status" className="mx-auto mt-5 min-h-10 max-w-lg text-sm leading-relaxed text-white/70 sm:min-h-5">
        {started && build ? (
          <>
            Your download has started. Next,{" "}
            <a href="#install" className="font-semibold text-amber underline underline-offset-4 hover:text-amber-hot">
              run the installer
            </a>
            . Nothing yet?{" "}
            <a href={build.installer.url} rel="noopener" className="underline underline-offset-4 hover:text-white">
              Try again
            </a>
            .
          </>
        ) : os === "mobile" ? (
          <>
            <button type="button" onClick={copyLink} className="font-semibold text-amber underline underline-offset-4 hover:text-amber-hot">
              {copied ? "Link copied" : "Copy this page's link"}
            </button>{" "}
            to open it on your PC.
          </>
        ) : build?.portable ? (
          <>
            Or get the{" "}
            <a href={build.portable.url} rel="noopener" data-kind="zip" onClick={downloaded} className="underline underline-offset-4 hover:text-white">
              portable zip ({build.portable.size})
            </a>
            , which runs from any folder.{" "}
            <a href="#platforms" className="underline underline-offset-4 hover:text-white">
              Other systems
            </a>
          </>
        ) : (
          <a href="#platforms" className="underline underline-offset-4 hover:text-white">
            Other systems
          </a>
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
