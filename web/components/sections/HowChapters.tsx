import Link from "next/link";
import type { ReactNode } from "react";
import { SectionHeading } from "@/components/ui";
import { howChapters } from "@/lib/content";
import { lanes } from "@/lib/site";

/*
 * How it works, past the first song: STUDIO's versions, EXPLORE, scores and ratings, and what stays yours. Each
 * chapter sits beside a small mock of the game's own screen (the game's menus: Anton labels, an amber band on the
 * selected row, tracked-caps badges), so the page shows what the player will actually see. Copy: lib/content.ts.
 */
export default function HowChapters() {
  return (
    <section className="bg-night px-5 py-24 sm:py-32" aria-labelledby="chapters-title">
      <SectionHeading id="chapters-title" eyebrow="Past the first song" title="Make it yours. Find more. Prove it." />
      <div className="mx-auto mt-16 max-w-6xl space-y-20 sm:mt-20 sm:space-y-28">
        {howChapters.map((c, i) => (
          <article key={c.id} id={c.id} className="reveal grid scroll-mt-24 items-center gap-10 lg:grid-cols-2 lg:gap-16">
            <div className={`min-w-0 ${i % 2 === 1 ? "lg:order-2" : ""}`}>
              <p className="text-xs font-bold uppercase tracking-[0.22em]" style={{ color: c.color }}>
                {c.eyebrow}
              </p>
              <h3 className="mt-3 font-display text-4xl uppercase leading-none text-balance text-white sm:text-5xl">{c.title}</h3>
              <p className="mt-5 leading-relaxed text-white/75">{c.body}</p>
              <ul className="mt-6 space-y-2.5 border-t border-white/10 pt-6 text-sm leading-snug text-white/65">
                {c.points.map((pt) => (
                  <li key={pt} className="flex gap-2.5">
                    <span aria-hidden="true" className="mt-1.5 size-1.5 shrink-0 rounded-full" style={{ background: c.color }} />
                    {pt}
                  </li>
                ))}
              </ul>
              {c.soon && <p className="mt-6 border-l-2 border-hot pl-3 text-sm leading-snug text-white/70">{c.soon}</p>}
              <Link
                href={c.link.href}
                className="mt-8 inline-flex items-center gap-2 font-mono text-[11px] uppercase tracking-[0.24em] text-white/70 transition-colors hover:text-amber"
              >
                {c.link.label} <span aria-hidden="true">→</span>
              </Link>
            </div>
            <div className={`min-w-0 ${i % 2 === 1 ? "lg:order-1" : ""}`}>{screens[c.screen]}</div>
          </article>
        ))}
      </div>
    </section>
  );
}

/** A game screen's frame: eyebrow and title like the game's page headers, then its content. Decorative: hidden from screen readers. */
function Screen({ eyebrow, title, children, footer }: { eyebrow: string; title: string; children: ReactNode; footer: string }) {
  return (
    <div aria-hidden="true" className="cut-xl overflow-hidden border border-white/10 bg-[radial-gradient(90%_80%_at_70%_0%,#22163a,#0b0812)] select-none">
      <div className="px-6 pt-6 sm:px-8 sm:pt-7">
        <p className="text-[10px] font-bold uppercase tracking-[0.24em] text-amber">{eyebrow}</p>
        <p className="mt-1 truncate font-display text-3xl uppercase leading-none text-white sm:text-4xl">{title}</p>
      </div>
      <div className="mt-5 border-t border-white/10 px-6 py-5 sm:px-8">{children}</div>
      <p className="border-t border-white/10 px-6 py-3 font-mono text-[10px] uppercase tracking-widest text-white/50 sm:px-8">{footer}</p>
    </div>
  );
}

/** A menu row as the game draws it: the selected one sits on the amber band. */
function Row({ label, value, badge, on = false, dim = false }: { label: string; value?: string; badge?: string; on?: boolean; dim?: boolean }) {
  return (
    <div className={`-mx-3 flex items-center justify-between gap-3 cut-sm px-3 py-1.5 ${on ? "bg-amber text-ink" : dim ? "text-white/35" : "text-white"}`}>
      <span className="truncate font-display text-xl uppercase leading-tight sm:text-2xl">{label}</span>
      <span className="flex shrink-0 items-center gap-2">
        {value && <span className={`font-mono text-[11px] uppercase tracking-wider ${on ? "text-ink/70" : "text-white/50"}`}>{value}</span>}
        {badge && (
          <span className={`px-2 py-0.5 text-[9px] font-bold uppercase tracking-[0.2em] ${on ? "bg-ink/15 text-ink" : "bg-white/10 text-white/70"}`}>{badge}</span>
        )}
      </span>
    </div>
  );
}

function Pill({ children, on = false }: { children: ReactNode; on?: boolean }) {
  return (
    <span className={`cut-sm px-3 py-1.5 text-[10px] font-bold uppercase tracking-[0.18em] ${on ? "bg-amber text-ink" : "bg-white/12 text-white"}`}>{children}</span>
  );
}

const screens: Record<(typeof howChapters)[number]["screen"], ReactNode> = {
  versions: (
    <Screen eyebrow="Studio · Your charts" title="Escape from Chaosland" footer="↑↓ Choose · Enter Select · Esc Back">
      <Row label="Version 3" value="Auto chart · 12 KB" badge="In use" on />
      <Row label="Version 2" value="Auto chart · 11 KB" />
      <Row label="Version 1" value="Hand-made · 19 KB" />
      <Row label="Back" />
      <p className="mt-4 text-sm leading-snug text-white/60">Your best on the song: 182,400 · 96% Expert, on version 2.</p>
    </Screen>
  ),
  explore: (
    <Screen eyebrow="Charts for the song playing" title="Explore" footer="◀▶ Choose button · Enter Get · Esc Back to list">
      <div className="mb-4 flex gap-5 text-[10px] font-bold uppercase tracking-[0.2em] text-white/45">
        <span>Catalog</span>
        <span className="border-b-2 border-amber pb-1 text-white">For this song</span>
        <span>On this PC</span>
      </div>
      {[
        { by: "Hand-made · by a charter", rating: "94% ▲ · 210", on: true },
        { by: "Hand-made · by another charter", rating: "81% ▲ · 32", on: false },
        { by: "Generated", rating: "No ratings yet", on: false },
      ].map((r) => (
        <div key={r.by} className={`-mx-3 cut-sm px-3 py-2 ${r.on ? "bg-white/10" : ""}`}>
          <p className="font-display text-xl uppercase leading-tight text-white">Your song</p>
          <p className="text-xs text-white/55">
            {r.by} · <span style={{ color: r.on ? lanes.green : undefined }}>{r.rating}</span>
          </p>
        </div>
      ))}
      <div className="mt-4 flex flex-wrap gap-2">
        <Pill on>Get · 9.6 MB</Pill>
        <Pill>Switch source</Pill>
        <Pill>Delete</Pill>
      </div>
    </Screen>
  ),
  results: (
    <Screen eyebrow="Your song · Encore!" title="183,489" footer="↑↓ Choose · Enter Select · Esc Main menu">
      <div className="mb-4 flex gap-6 font-display text-2xl text-white">
        <span>
          91%<span className="block font-sans text-[9px] font-bold uppercase tracking-[0.2em] text-white/45">Accuracy</span>
        </span>
        <span>
          87<span className="block font-sans text-[9px] font-bold uppercase tracking-[0.2em] text-white/45">Best streak</span>
        </span>
        <span className="text-amber">
          #4<span className="block font-sans text-[9px] font-bold uppercase tracking-[0.2em] text-white/45">Verified rank</span>
        </span>
      </div>
      <Row label="Play again" value="Guitar expert" />
      <Row label="▲ Good chart" badge="Your rating" on />
      <Row label="▼ Bad chart" />
      <Row label="Main menu" />
    </Screen>
  ),
  files: (
    <Screen eyebrow="On your PC" title="Riffover" footer="Plain files · back them up, move them, open them anywhere">
      <ul className="space-y-1.5 font-mono text-sm text-white/75">
        {[
          ["charts/", "songs you charted, every version"],
          ["songs/", "free songs you downloaded"],
          ["explore/", "what came from your sources"],
          ["replays/", "your runs, waiting to upload"],
          ["scores.json", "every best, per version"],
        ].map(([name, what]) => (
          <li key={name} className="flex flex-col sm:flex-row sm:justify-between sm:gap-4">
            <span className="text-white">{name}</span>
            <span className="text-white/45 sm:text-right">{what}</span>
          </li>
        ))}
      </ul>
    </Screen>
  ),
};
