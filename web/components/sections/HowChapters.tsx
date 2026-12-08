import Link from "next/link";
import type { ReactNode } from "react";
import { EditorScreen, ExploreScreen, FilesScreen, PartsScreen, ResultsScreen, RoomScreen, Row, Screen } from "@/components/sections/GameScreen";
import { SectionHeading } from "@/components/ui";
import { howChapters } from "@/lib/content";

/*
 * How it works, past the first song: local and online multiplayer, STUDIO's versions, RECORD and the chart editor, EXPLORE, scores and ratings, and what stays yours. Each
 * chapter sits beside a small mock of the game's own screen (the game's menus: Anton labels, an amber band on the
 * selected row, tracked-caps badges), so the page shows what the player will actually see. Copy: lib/content.ts.
 */
export default function HowChapters() {
  return (
    <section className="bg-night px-5 py-24 sm:py-32" aria-labelledby="chapters-title">
      <SectionHeading id="chapters-title" eyebrow="Past the first song" title="Bring the band. Make it yours. Prove it." />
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
  editor: <EditorScreen />,
  parts: <PartsScreen />,
  room: <RoomScreen />,
  explore: <ExploreScreen />,
  results: <ResultsScreen />,
  files: <FilesScreen />,
};
