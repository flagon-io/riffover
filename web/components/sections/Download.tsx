import Link from "next/link";
import type { ReactNode } from "react";
import { BadgeIcon } from "@/components/badges/Badges";
import DownloadCard, { type DownloadBuild } from "@/components/sections/DownloadCard";
import { installSteps } from "@/components/sections/install-steps";
import SupportForm from "@/components/sections/SupportForm";
import { formatBuildDate, formatSize, getDevBuild, type DevBuild } from "@/lib/builds";
import { latest } from "@/lib/changelog";
import { requirements } from "@/lib/content";
import { paymentsEnabled } from "@/lib/server/payments";
import { laneColors, site } from "@/lib/site";

/** What the download button needs from the newest dev build, ready to pass to the client. */
export function downloadBuild(dev: DevBuild | null): DownloadBuild {
  if (!dev) return null;
  return {
    build: dev.build,
    date: formatBuildDate(dev.date),
    installer: { url: dev.installer.url, size: formatSize(dev.installer.size) },
    portable: dev.portable ? { url: dev.portable.url, size: formatSize(dev.portable.size) } : null,
  };
}

/** The download button on its own, from the newest build, for the thank-you page. */
export async function DownloadNow() {
  return <DownloadCard build={downloadBuild(await getDevBuild())} />;
}

const link = "underline underline-offset-4 hover:text-white";

/**
 * The download page: one button for your system up top (free, and nothing stands in front of it), then what
 * happens after the click, supporting Riffover (an optional tip, only when Stripe is set up), what you need,
 * every system, and the build's details.
 */
export default async function Download() {
  const dev = await getDevBuild();
  const pay = paymentsEnabled();

  return (
    <>
      <section className="relative overflow-hidden bg-night px-5 pt-20 pb-16 sm:pt-28 sm:pb-20">
        <div className="mx-auto max-w-3xl text-center">
          <p className="eyebrow text-[11px] text-amber">Pre-alpha dev build</p>
          <h1 className="mt-4 text-5xl font-bold uppercase leading-[1.02] tracking-tight sm:text-6xl md:text-7xl">Download Riffover</h1>
          <p className="mx-auto mt-5 max-w-xl text-lg text-white/65">Start a song in your music app and play along on your keyboard or a guitar controller.</p>
        </div>

        <div className="mt-10">
          <DownloadCard build={downloadBuild(dev)} />
        </div>

        <div className="mx-auto mt-10 max-w-2xl cut-lg border border-hot/60 bg-hot/8 px-5 py-4 text-left sm:px-6">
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

      {pay && (
        <section id="get" aria-labelledby="support-title" className="scroll-mt-20 bg-night px-5 py-20 sm:py-24">
          <div className="mx-auto grid max-w-5xl gap-10 md:grid-cols-2 md:gap-16">
            <div>
              <p className="eyebrow text-[11px] text-amber">Optional</p>
              <h2 id="support-title" className="mt-3 text-3xl font-bold uppercase tracking-tight sm:text-4xl">
                Support Riffover
              </h2>
              <p className="mt-5 leading-relaxed text-white/70">
                The download is free and it&apos;s the whole game. Riffover is open source (MIT). If you&apos;d like to help keep it going, chip in a tip:
                any amount helps.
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
                    <b className="text-white">It keeps development going.</b> It unlocks nothing in the game: everyone plays the same Riffover.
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
              <SupportForm />
            </div>
          </div>
        </section>
      )}

      <section aria-labelledby="needs-title" className={`px-5 py-20 sm:py-24 ${pay ? "bg-ink" : "bg-night"}`}>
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

      <section id="platforms" aria-labelledby="platforms-title" className={`scroll-mt-20 px-5 py-20 sm:py-24 ${pay ? "bg-night" : "bg-ink"}`}>
        <div className="mx-auto max-w-3xl">
          <h2 id="platforms-title" className="text-center text-3xl font-bold uppercase tracking-tight sm:text-4xl">
            Every system
          </h2>
          <p className="mx-auto mt-4 max-w-xl text-center text-white/65">Riffover is meant for every system. Windows is where it runs today.</p>
          <ul className="mt-10 divide-y divide-white/10 cut-xl border border-white/12 bg-panel/70">
            <Platform icon={<WindowsIcon />} name="Windows 10 and 11" status="Available">
              {dev ? (
                <>
                  <a href={dev.installer.url} rel="noopener" className={link}>
                    Installer ({formatSize(dev.installer.size)})
                  </a>
                  {dev.portable && (
                    <>
                      {" · "}
                      <a href={dev.portable.url} rel="noopener" className={link}>
                        Portable zip ({formatSize(dev.portable.size)})
                      </a>
                    </>
                  )}
                </>
              ) : (
                "Pre-alpha builds are on the way."
              )}
            </Platform>
            <Platform icon={<LaptopIcon />} name="macOS" status="Not yet">
              Following your music app and learning songs on a Mac are still to build.
            </Platform>
            <Platform icon={<TerminalIcon />} name="Linux" status="Not yet">
              Following players over MPRIS and learning songs through PipeWire are still to build.
            </Platform>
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
                <Detail term="Installer SHA-256">
                  <span className="font-mono text-xs break-all">{dev.installer.sha256}</span>
                </Detail>
              </>
            )}
            <Detail term="Signing">Unsigned, so Windows SmartScreen may warn you. Choose More info, then Run anyway.</Detail>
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

function Platform({ icon, name, status, children }: { icon: ReactNode; name: string; status: "Available" | "Not yet"; children: ReactNode }) {
  const on = status === "Available";
  return (
    <li className="flex gap-4 px-5 py-5 sm:px-6">
      <span className={`mt-0.5 size-7 shrink-0 [&>svg]:size-7 ${on ? "text-white" : "text-white/55"}`}>{icon}</span>
      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
          <h3 className="font-bold text-white">{name}</h3>
          <span className={`text-[11px] font-bold uppercase tracking-[0.16em] ${on ? "text-lane-green" : "text-white/60"}`}>{status}</span>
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
