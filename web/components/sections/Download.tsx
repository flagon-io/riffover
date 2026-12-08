import Link from "next/link";
import type { ReactNode } from "react";
import { BadgeIcon } from "@/components/badges/Badges";
import { HeroBackdrop } from "@/components/PageHero";
import DownloadCard from "@/components/sections/DownloadCard";
import { installSteps } from "@/components/sections/install-steps";
import SupportForm from "@/components/sections/SupportForm";
import { formatBuildDate, formatSize, getDevBuild } from "@/lib/builds";
import { latest } from "@/lib/changelog";
import { requirements } from "@/lib/content";
import type { BuildPlatform } from "@/lib/builds";
import { downloadBuild, pageDownloads } from "@/lib/download-build";
import { comingToMacLinux, downloadPlatforms, fileLabel, listOf, platformNames } from "@/lib/downloads";
import { paymentsEnabled } from "@/lib/server/payments";
import { laneColors, site } from "@/lib/site";
import { formatDollars, support } from "@/lib/support";

/** The download button on its own, from the newest build, for the thank-you page (no ask: they just gave). */
export async function DownloadNow() {
  return <DownloadCard build={downloadBuild(await getDevBuild())} plain />;
}

const link = "underline underline-offset-4 hover:text-white";

/** What each system's row says while the dev release has no build for it (macOS and Linux until the next one). */
const comingSoon: Record<BuildPlatform, string> = {
  windows: "Pre-alpha builds are on the way.",
  macos: "The macOS build is coming in the next dev build.",
  linux: "The Linux build is coming in the next dev build.",
};

/** What each system's row adds once it has a build: what's still to come there. */
const availableNote: Record<BuildPlatform, string | null> = {
  windows: null,
  macos: "Apple silicon and Intel. It's unsigned, so the first time, right-click Riffover and choose Open. Following your music app comes later.",
  linux: "Extract it and run Riffover.x86_64 (needs Vulkan). Following your music app comes later.",
};

const platformIcons: Record<BuildPlatform, () => ReactNode> = { windows: WindowsIcon, macos: LaptopIcon, linux: TerminalIcon };

/** What to try with friends once it's installed: on one PC, online, head to head, and sharing songs. */
const friendIdeas = [
  {
    title: "Pass out the controllers",
    body: "Pick a song, and on part select each extra player presses Green or Start on their guitar, or Enter on the keyboard. Up to four on one PC, each on their own highway. Nobody has to sign in.",
  },
  {
    title: "Open a room",
    body: "PLAY → PLAY ONLINE → OPEN A ROOM (signed in), then send the code or invite link. Friends join from their own PCs with this same free download, as guests if they like. A free song from EXPLORE is the easiest first pick: friends without it get it while the room waits.",
  },
  {
    title: "Go head to head",
    body: "On the room's page, set MODE to HEAD TO HEAD: everyone's scores side by side, and a winner at the end. Or stay a BAND and see how the band did.",
  },
  {
    title: "Share your songs",
    body: "Signed in, turn on Settings → SONGS & MUSIC → SHARE MY SONGS and your songs folders show up in your friends' EXPLORE, no port forwarding. Only share songs you have the rights to share.",
  },
];

/**
 * The download page: a hero with the download card for your system (with Stripe set up, $10 is the amount we
 * ask, at the button, and "Download free" sits right beside it; nothing stands in front of the free file), then
 * what happens after the click, why we ask (only when Stripe is set up), what you need, every system, and the
 * build's details.
 */
export default async function Download() {
  const dev = await getDevBuild();
  const pay = paymentsEnabled();
  const files = dev ? pageDownloads(dev) : [];
  const has = (p: BuildPlatform) => files.some((f) => f.platform === p);
  const amount = formatDollars(support.suggested);

  return (
    <>
      <section className="relative isolate overflow-hidden bg-night px-5 pt-16 pb-16 sm:pt-20 sm:pb-20">
        <HeroBackdrop glow="stage" align="center" seed={17} intensity={0.9} />
        <div className="mx-auto max-w-3xl text-center">
          <p className="eyebrow text-[11px] text-amber">Pre-alpha dev build</p>
          <h1 className="mt-4 font-display text-6xl uppercase leading-[0.95] text-balance sm:text-8xl">Download Riffover</h1>
          <p className="mx-auto mt-5 max-w-xl text-lg text-white/70">
            Free, and it&apos;s the whole game. Play the songs you love on a keyboard, a guitar controller or a drum kit, alone or with up to
            three friends, on one PC or online.
          </p>
        </div>

        <div id="get" className="mx-auto mt-8 max-w-3xl scroll-mt-24 cut-xl border border-white/12 bg-panel/85 px-4 py-8 sm:px-10 sm:py-10">
          <DownloadCard build={downloadBuild(dev)} support={pay} />
        </div>

        <div className="mx-auto mt-8 max-w-3xl cut-lg border border-hot/60 bg-hot/8 px-5 py-4 text-left sm:px-6">
          <p className="text-xs font-bold uppercase tracking-[0.2em] text-[#ff8ac0]">Pre-alpha · unstable · not even early access</p>
          <p className="mt-2 text-sm leading-relaxed text-white/75">
            These builds come straight from the work in progress, and nobody plays them first. Things will break: between builds, in menus, mid-song.
            Grab one to see where Riffover is headed and help find what&apos;s broken, not for a finished game.{" "}
            <a href={`${site.repo}/issues`} rel="noopener" className={link}>
              Report a bug
            </a>
          </p>
        </div>
      </section>

      <section id="install" aria-labelledby="install-title" className="scroll-mt-20 bg-ink px-5 py-20 sm:py-24">
        <div className="mx-auto max-w-5xl">
          <h2 id="install-title" className="text-center text-3xl font-bold uppercase tracking-tight sm:text-4xl">
            After you download
          </h2>
          <ol className="mt-10 grid gap-4 md:grid-cols-3">
            {installSteps("any").map((s, i) => (
              <Step key={s.title} n={i + 1} title={s.title}>
                {s.body}
              </Step>
            ))}
          </ol>
          {(has("macos") || has("linux")) && (
            <ul className="mx-auto mt-6 max-w-3xl space-y-2 text-sm leading-relaxed text-white/70">
              {has("macos") && (
                <li>
                  <b className="text-white">On a Mac:</b> open the zip to get Riffover.app. The first time, right-click it and choose <b className="text-white">Open</b>,
                  then Open again (or System Settings → Privacy &amp; Security → <b className="text-white">Open Anyway</b>).
                </li>
              )}
              {has("linux") && (
                <li>
                  <b className="text-white">On Linux:</b> extract the tar.gz and run <span className="font-mono text-xs">Riffover/Riffover.x86_64</span> (
                  <span className="font-mono text-xs">chmod +x</span> it first if it lost the executable bit).
                </li>
              )}
            </ul>
          )}
          <p className="mt-8 text-center text-sm text-white/60">
            Stuck?{" "}
            <Link href="/docs" className={link}>
              The docs
            </Link>{" "}
            walk through it, and the{" "}
            <Link href="/faq" className={link}>
              FAQ
            </Link>{" "}
            covers the usual questions.
          </p>
        </div>
      </section>

      <section id="friends" aria-labelledby="friends-title" className="scroll-mt-20 bg-night px-5 py-20 sm:py-24">
        <div className="mx-auto max-w-5xl">
          <p className="eyebrow text-center text-[11px] text-amber">Then call in the band</p>
          <h2 id="friends-title" className="mt-3 text-center text-3xl font-bold uppercase tracking-tight sm:text-4xl">
            Try it with friends
          </h2>
          <ul className="mt-10 grid gap-4 sm:grid-cols-2">
            {friendIdeas.map((f, i) => (
              <li key={f.title} className="cut-xl border border-white/12 bg-panel/70 p-6">
                <span aria-hidden="true" className="block h-1 w-10" style={{ background: laneColors[i % laneColors.length] }} />
                <h3 className="mt-4 text-xl font-bold uppercase tracking-tight">{f.title}</h3>
                <p className="mt-2 text-sm leading-relaxed text-white/70">{f.body}</p>
              </li>
            ))}
          </ul>
          <p className="mt-8 text-center text-sm text-white/60">
            The details are in{" "}
            <Link href="/docs/getting-started#online-play" className={link}>
              Play online
            </Link>{" "}
            and{" "}
            <Link href="/docs/getting-started#local-multiplayer" className={link}>
              Local multiplayer
            </Link>
            .
          </p>
        </div>
      </section>

      {pay && (
        <section id="support" aria-labelledby="support-title" className="scroll-mt-20 bg-ink px-5 py-20 sm:py-24">
          <div className="mx-auto grid max-w-5xl gap-10 md:grid-cols-2 md:gap-16">
            <div>
              <p className="eyebrow text-[11px] text-amber">Why we ask {amount}</p>
              <h2 id="support-title" className="mt-3 text-3xl font-bold uppercase tracking-tight sm:text-4xl">
                Support Riffover
              </h2>
              <p className="mt-5 leading-relaxed text-white/70">
                Riffover is open source (MIT), and the free download is the whole game. We suggest {amount} to support it: that&apos;s what keeps
                development going. Give more, less, or nothing at all.
              </p>
              <ul className="mt-6 space-y-4">
                <li className="flex gap-3">
                  <BadgeIcon id="supporter" size="sm" />
                  <span className="text-sm leading-relaxed text-white/70">
                    <b className="text-white">A SUPPORTER badge</b> on your profile, linked by your account or the email you give Stripe.
                  </span>
                </li>
                <li className="flex gap-3">
                  <span aria-hidden="true" className="mt-2 size-2 shrink-0 rounded-full bg-lane-green" />
                  <span className="text-sm leading-relaxed text-white/70">
                    <b className="text-white">It unlocks nothing in the game.</b> Everyone plays the same Riffover, whatever they gave.
                  </span>
                </li>
                <li className="flex gap-3">
                  <span aria-hidden="true" className="mt-2 size-2 shrink-0 rounded-full bg-lane-blue" />
                  <span className="text-sm leading-relaxed text-white/70">
                    <b className="text-white">Your download comes straight after.</b> Stripe takes the card, then the thank-you page has the download.
                  </span>
                </li>
              </ul>
              <p className="mt-6 text-sm leading-relaxed text-white/60">
                Already downloaded? You can chip in any time. We keep the email and amount to link your badge; amounts are never shown.{" "}
                <Link href="/privacy" className={link}>
                  Privacy
                </Link>
              </p>
            </div>
            <div className="cut-xl border border-white/12 bg-panel/70 p-6 sm:p-8">
              <SupportForm notice={false} />
            </div>
          </div>
        </section>
      )}

      <section aria-labelledby="needs-title" className={`px-5 py-20 sm:py-24 ${pay ? "bg-night" : "bg-ink"}`}>
        <div className="mx-auto max-w-5xl">
          <h2 id="needs-title" className="text-center text-3xl font-bold uppercase tracking-tight sm:text-4xl">
            What you need
          </h2>
          <ul className="mt-10 grid gap-x-8 gap-y-6 sm:grid-cols-2">
            {requirements.map((r, i) => (
              <li key={r.label} className="flex gap-3">
                <span aria-hidden="true" className="mt-2 size-2 shrink-0 rounded-full" style={{ background: laneColors[i % laneColors.length] }} />
                <span>
                  <span className="block font-bold text-white">{r.label}</span>
                  <span className="mt-1 block text-sm leading-relaxed text-white/65">{r.sub}</span>
                </span>
              </li>
            ))}
          </ul>
        </div>
      </section>

      <section id="platforms" aria-labelledby="platforms-title" className={`scroll-mt-20 px-5 py-20 sm:py-24 ${pay ? "bg-ink" : "bg-night"}`}>
        <div className="mx-auto max-w-3xl">
          <h2 id="platforms-title" className="text-center text-3xl font-bold uppercase tracking-tight sm:text-4xl">
            Every system
          </h2>
          <p className="mx-auto mt-4 max-w-xl text-center text-white/65">
            Riffover is meant for every system.{" "}
            {listOf(platformsWithFiles(files).map((p) => platformNames[p].short)) || "Windows"} {platformsWithFiles(files).length > 1 ? "are" : "is"} where
            it runs today.
          </p>
          <ul className="mt-10 divide-y divide-white/10 cut-xl border border-white/12 bg-panel/70">
            {downloadPlatforms.map((p) => {
              const own = files.filter((f) => f.platform === p);
              const Icon = platformIcons[p];
              return (
                <Platform key={p} icon={<Icon />} name={platformNames[p].long} status={own.length ? "Available" : p === "windows" ? "Not yet" : "Next build"}>
                  {own.length ? (
                    <>
                      {own.map((f, i) => (
                        <span key={f.url}>
                          {i > 0 && " · "}
                          <a href={f.url} rel="noopener" className={link}>
                            {fileLabel(f)} ({formatSize(f.size)})
                          </a>
                        </span>
                      ))}
                      {availableNote[p] && (
                        <span className="mt-1 block">
                          {availableNote[p]}{" "}
                          <Link href={comingToMacLinux} className={link}>
                            What works today
                          </Link>
                        </span>
                      )}
                    </>
                  ) : (
                    comingSoon[p]
                  )}
                </Platform>
              );
            })}
            <Platform icon={<PhoneIcon />} name="Phones and tablets" status="Not yet">
              Not out yet.
            </Platform>
          </ul>
          <p className="mt-6 text-center text-sm text-white/60">
            Follow along in the{" "}
            <Link href="/changelog" className={link}>
              changelog
            </Link>{" "}
            (v{latest.version}) or on{" "}
            <a href={site.company.discord} rel="noopener" className={link}>
              Discord
            </a>
            .
          </p>
        </div>
      </section>

      <section aria-labelledby="details-title" className="bg-ink px-5 pt-4 pb-24">
        <div className="mx-auto max-w-3xl border-t border-white/10 pt-10">
          <h2 id="details-title" className="text-xs font-bold uppercase tracking-[0.2em] text-white/60">
            About this build
          </h2>
          <dl className="mt-5 grid gap-x-8 gap-y-4 text-sm sm:grid-cols-[10rem_1fr]">
            <Detail term="Publisher">
              <a href={site.company.url} rel="noopener" className={link}>
                {site.company.name}
              </a>
            </Detail>
            {dev && (
              <>
                <Detail term="Build">
                  #{dev.build} · {formatBuildDate(dev.date)} · commit{" "}
                  <a href={`${site.repo}/commit/${dev.commit}`} rel="noopener" className={`font-mono ${link}`}>
                    {dev.commit}
                  </a>
                </Detail>
                <Detail term="SHA-256">
                  <span className="block space-y-2">
                    {files.map((f) => (
                      <span key={f.url} className="block">
                        <span className="text-white/85">
                          {platformNames[f.platform].short} {fileLabel(f).toLowerCase()}:
                        </span>{" "}
                        <span className="font-mono text-xs break-all">{f.sha256}</span>
                      </span>
                    ))}
                  </span>
                </Detail>
              </>
            )}
            <Detail term="Signing">Unsigned for now. On Windows, if SmartScreen warns you, choose More info, then Run anyway. On a Mac, right-click Riffover and choose Open the first time.</Detail>
            <Detail term="Servers">Riffover never needs ours to play. An account is optional.</Detail>
            <Detail term="Source">
              MIT licensed.{" "}
              <a href={site.repo} rel="noopener" className={link}>
                Build it from source
              </a>
              ,{" "}
              <a href={site.downloads.builds} rel="noopener" className={link}>
                read the build notes
              </a>{" "}
              or{" "}
              <a href={`${site.repo}/releases`} rel="noopener" className={link}>
                see every build
              </a>
              .
            </Detail>
          </dl>
        </div>
      </section>
    </>
  );
}

/** The systems a build has files for, in the page's order. */
function platformsWithFiles(files: { platform: BuildPlatform }[]): BuildPlatform[] {
  return downloadPlatforms.filter((p) => files.some((f) => f.platform === p));
}

function Step({ n, title, children }: { n: number; title: string; children: ReactNode }) {
  return (
    <li className="cut-xl border border-white/12 bg-panel/70 p-6">
      <span className="font-display text-4xl leading-none" style={{ color: laneColors[(n - 1) * 2] }} aria-hidden="true">
        {String(n).padStart(2, "0")}
      </span>
      <h3 className="mt-4 text-xl font-bold uppercase tracking-tight">
        <span className="sr-only">Step {n}: </span>
        {title}
      </h3>
      <p className="mt-2 text-sm leading-relaxed text-white/70">{children}</p>
    </li>
  );
}

function Platform({ icon, name, status, children }: { icon: ReactNode; name: string; status: "Available" | "Next build" | "Not yet"; children: ReactNode }) {
  const on = status === "Available";
  return (
    <li className="flex gap-4 px-5 py-5 sm:px-6">
      <span className={`mt-0.5 size-7 shrink-0 [&>svg]:size-7 ${on ? "text-white" : "text-white/55"}`}>{icon}</span>
      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
          <h3 className="font-bold text-white">{name}</h3>
          <span className={`text-[11px] font-bold uppercase tracking-[0.16em] ${on ? "text-lane-green" : status === "Next build" ? "text-amber" : "text-white/60"}`}>{status}</span>
        </div>
        <p className="mt-1 text-sm leading-relaxed text-white/65">{children}</p>
      </div>
    </li>
  );
}

function Detail({ term, children }: { term: string; children: ReactNode }) {
  return (
    <>
      <dt className="font-semibold text-white/85">{term}</dt>
      <dd className="-mt-3 text-white/65 sm:mt-0">{children}</dd>
    </>
  );
}

const iconProps = {
  viewBox: "0 0 48 48",
  fill: "none",
  stroke: "currentColor",
  strokeWidth: 2.2,
  strokeLinecap: "round" as const,
  strokeLinejoin: "round" as const,
  "aria-hidden": true,
};

function WindowsIcon() {
  return (
    <svg {...iconProps}>
      <rect x="7" y="9" width="34" height="26" rx="2.5" />
      <path d="M7 16h34M16 41h16M24 35v6" />
      <path d="M21 22l4 4 6-7" />
    </svg>
  );
}

function LaptopIcon() {
  return (
    <svg {...iconProps}>
      <rect x="10" y="11" width="28" height="19" rx="2" />
      <path d="M5 36h38l-3 3H8z" />
    </svg>
  );
}

function TerminalIcon() {
  return (
    <svg {...iconProps}>
      <rect x="6" y="9" width="36" height="30" rx="3" />
      <path d="M13 19l6 5-6 5M23 30h10" />
    </svg>
  );
}

function PhoneIcon() {
  return (
    <svg {...iconProps}>
      <rect x="14" y="5" width="20" height="38" rx="3" />
      <path d="M21 37h6" />
    </svg>
  );
}
