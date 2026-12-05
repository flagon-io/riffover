import type { ReactNode } from "react";
import { Eyebrow } from "./ui";

/**
 * A legal page that hasn't been written yet: a visible draft banner and the outline the real text will
 * follow. Nothing here is a commitment; replace each section with reviewed text.
 */
export default function DraftLegal({ title, intro, sections }: { title: string; intro: ReactNode; sections: { heading: string; note: string }[] }) {
  return (
    <section className="relative overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <div className="relative mx-auto max-w-3xl">
        <p className="rounded-lg border border-amber/50 bg-amber/10 px-4 py-3 text-sm font-bold uppercase tracking-[0.12em] text-amber" role="note">
          Draft: pending legal review
        </p>
        <Eyebrow className="mt-10 text-amber">Flagon, Inc.</Eyebrow>
        <h1 className="mt-4 font-display text-5xl uppercase leading-[0.95] sm:text-6xl">{title}</h1>
        <div className="mt-5 text-lg text-white/70">{intro}</div>
        <ol className="mt-10 space-y-6">
          {sections.map((s, i) => (
            <li key={s.heading} className="rounded-2xl border border-white/10 bg-panel/60 p-6 sm:p-8">
              <h2 className="text-xl font-bold uppercase tracking-tight">
                {i + 1}. {s.heading}
              </h2>
              <p className="mt-3 italic leading-relaxed text-white/55">{s.note}</p>
            </li>
          ))}
        </ol>
      </div>
    </section>
  );
}
