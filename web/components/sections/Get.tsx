import { type HeadingLevel, SectionHeading, subheading } from "@/components/ui";
import Link from "next/link";
import DownloadPicker, { type OsInfo } from "@/components/sections/DownloadPicker";
import { formatBuildDate, formatSize, getDevBuild } from "@/lib/builds";
import { latest } from "@/lib/changelog";
import { requirements } from "@/lib/content";
import { site } from "@/lib/site";

export default async function Get({ as = "h2" }: { as?: HeadingLevel }) {
  const { builds, steam } = site.downloads;
  const dev = await getDevBuild();
  const systems: OsInfo[] = [
    {
      id: "windows",
      name: "Windows",
      supported: true,
      note: dev
        ? `Pre-alpha build #${dev.build} · ${formatBuildDate(dev.date)} · Windows 10 and 11. Steam much later, for pocket change.`
        : "Windows 10 and 11. Pre-alpha builds from GitHub are on the way; Steam much later, for pocket change.",
      options: [
        { label: dev ? `Pre-alpha installer · ${formatSize(dev.installer.size)}` : "Pre-alpha installer", href: dev?.installer.url ?? null, soon: "Builds on the way", primary: true },
        ...(dev?.portable ? [{ label: `Portable zip · ${formatSize(dev.portable.size)}`, href: dev.portable.url, soon: "" }] : []),
        { label: "Steam", href: steam, soon: "Coming to Steam" },
      ],
      callout: (
        <div className="mx-auto mt-8 max-w-xl border-t border-white/10 pt-6 text-left text-sm leading-relaxed">
          <p className="text-xs font-bold uppercase tracking-[0.16em] text-white/60">Before you install</p>
          <ul className="mt-3 space-y-1.5 text-white/60">
            <li>
              <b className="text-white/85">Unsigned:</b> if Windows SmartScreen warns you, choose More info, then Run anyway.
            </li>
            <li>
              <b className="text-white/85">Updates itself:</b> the installed game shows UPDATE on its menu when a newer build is out. The zip doesn&apos;t.
            </li>
            <li>
              <b className="text-white/85">Your stuff stays:</b> songs, scores and settings survive updates and uninstalls.
            </li>
          </ul>
          <p className="mt-3 text-white/50">
            <a href={builds} rel="noopener" className="underline underline-offset-4 hover:text-white">
              Build notes
            </a>
            {dev && (
              <>
                {" "}
                ·{" "}
                <a href={`${site.repo}/commit/${dev.commit}`} rel="noopener" className="font-mono underline underline-offset-4 hover:text-white">
                  {dev.commit}
                </a>
              </>
            )}{" "}
            ·{" "}
            <a href={`${site.repo}/issues`} rel="noopener" className="underline underline-offset-4 hover:text-white">
              Report a bug
            </a>
          </p>
        </div>
      ),
    },
    {
      id: "macos",
      name: "macOS",
      supported: false,
      note: "Planned. Charts and Discover songs carry straight over; following your music app and learning songs on a Mac are still to build.",
      options: [],
    },
    {
      id: "linux",
      name: "Linux",
      supported: false,
      note: "Planned. Charts and Discover songs carry straight over; following players over MPRIS and learning songs through PipeWire are still to build.",
      options: [],
    },
  ];

  return (
    <section id="get" className="relative overflow-hidden bg-night px-5 py-24 sm:py-32">
      <div className="pointer-events-none absolute -top-40 left-1/2 h-80 w-[60rem] -translate-x-1/2 rounded-full bg-hot/15 blur-3xl" />
      <SectionHeading as={as} eyebrow="Pre-alpha dev builds" title="Get Riffover" />
      <p className="reveal mx-auto mt-5 max-w-2xl text-center text-lg text-white/65">
        Start a song in your music app and play along. No account needed to play, and no song packs to buy.
      </p>

      <div className="reveal mx-auto mt-10 max-w-3xl rounded-2xl border-2 border-hot/70 bg-[repeating-linear-gradient(135deg,rgb(255_46_136/0.14)_0_14px,rgb(255_46_136/0.06)_14px_28px)] p-6 text-center sm:p-8">
        <p className="text-xs font-bold uppercase tracking-[0.24em] text-[#ff8ac0]">Pre-alpha · unstable</p>
        <p className="mt-3 text-2xl font-bold uppercase tracking-tight sm:text-3xl">This isn&apos;t early access. It&apos;s before that.</p>
        <p className="mx-auto mt-3 max-w-xl leading-relaxed text-white/75">
          These come straight from the work in progress, and nobody plays them first. Things will break: between builds, in menus, mid-song. Grab one if
          you want to see where Riffover is headed and help find what&apos;s broken, not if you want a finished game.
        </p>
      </div>

      <div className="reveal mt-12">
        <DownloadPicker
          systems={systems}
          headingLevel={subheading(as)}
          icons={{ windows: <WindowsIcon />, macos: <LaptopIcon />, linux: <TerminalIcon /> }}
          aside={
            <Link href="/changelog" className="flex items-center gap-2 px-2 text-xs font-bold uppercase tracking-[0.12em] text-white/55 transition-colors hover:text-white">
              <span className="size-1.5 rounded-full bg-amber" />v{latest.version}
              <span className="text-white/55">Changelog →</span>
            </Link>
          }
        />
      </div>

      <ul className="reveal mx-auto mt-10 grid max-w-3xl gap-x-8 gap-y-4 sm:grid-cols-3">
        {requirements.map((r) => (
          <li key={r.label} className="flex gap-2.5 text-sm">
            <span className="mt-1.5 size-1.5 shrink-0 rounded-full bg-lane-green shadow-[0_0_8px_#3ddc84]" />
            <span>
              <span className="block font-bold text-white/85">{r.label}</span>
              <span className="mt-0.5 block text-white/60">{r.short}</span>
            </span>
          </li>
        ))}
      </ul>

      <p className="reveal mt-12 text-center text-sm text-white/60">
        MIT licensed.{" "}
        <a href={site.repo} rel="noopener" className="underline underline-offset-4 hover:text-white">
          Build it from source
        </a>{" "}
        or{" "}
        <a href={`${site.repo}/releases`} rel="noopener" className="underline underline-offset-4 hover:text-white">
          see every build
        </a>
        .
      </p>
    </section>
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

