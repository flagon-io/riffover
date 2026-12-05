import type { Metadata } from "next";
import Link from "next/link";
import { Button, GemRow } from "@/components/ui";
import { laneColors, pages } from "@/lib/site";

export const metadata: Metadata = {
  title: "Page not found",
  robots: { index: false },
};

/** A missed note: the five-lane strike line with every gem flying past, and the way back. */
export default function NotFound() {
  return (
    <section className="relative isolate overflow-hidden bg-ink px-5 pt-24 pb-28 text-center sm:pt-32 sm:pb-36">
      <div
        className="pointer-events-none absolute inset-x-0 top-0 -z-10 h-[32rem] bg-[radial-gradient(60%_60%_at_50%_0%,rgb(255_77_94/0.18),transparent)]"
        aria-hidden="true"
      />

      <p className="text-xs font-bold uppercase tracking-[0.22em] text-amber">404 · Missed note</p>
      <h1 className="mt-5 font-display text-[clamp(3.5rem,13vw,9rem)] uppercase leading-[0.95]">
        Wrong <span className="gold">note.</span>
      </h1>
      <p className="mx-auto mt-6 max-w-md text-lg text-white/70">
        There&apos;s no page at this address. It may have moved, or the link has a typo. Your streak is safe.
      </p>

      {/* The strike line: five empty rings, the gems that should have landed there drifting off below. */}
      <div className="mx-auto mt-12 flex w-fit gap-3 sm:gap-4" aria-hidden="true">
        {laneColors.map((c, i) => (
          <span key={c} className="relative block size-11 sm:size-14">
            <span className="absolute inset-0 rounded-full border-[3px]" style={{ borderColor: c, boxShadow: `0 0 18px -4px ${c}` }} />
            <span
              className="absolute inset-2 rounded-full opacity-25"
              style={{ background: c, transform: `translateY(${18 + ((i * 7) % 11)}px)` }}
            />
          </span>
        ))}
      </div>

      <div className="mx-auto mt-14 flex w-full max-w-xs flex-col items-stretch gap-3 sm:w-auto sm:max-w-none sm:flex-row sm:items-center sm:justify-center">
        <Button href="/" size="lg">
          Back to the stage
        </Button>
        <Button href="/download" variant="ghost" size="lg">
          Get Riffover
        </Button>
      </div>

      <nav aria-label="Pages" className="mt-14">
        <GemRow size={9} className="mb-5" />
        <ul className="flex flex-wrap justify-center gap-x-6 gap-y-2 text-sm text-white/60">
          {pages.map((p) => (
            <li key={p.href}>
              <Link href={p.href} className="hover:text-white">
                {p.label}
              </Link>
            </li>
          ))}
        </ul>
      </nav>
    </section>
  );
}
