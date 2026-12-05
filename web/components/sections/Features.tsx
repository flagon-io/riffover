import type { CSSProperties } from "react";
import { type HeadingLevel, SectionHeading, subheading } from "@/components/ui";
import { features } from "@/lib/content";

export default function Features({ as = "h2" }: { as?: HeadingLevel }) {
  const Title = subheading(as);
  return (
    <section id="features" className="bg-paper px-5 py-24 text-neutral-950 sm:py-32">
      <SectionHeading as={as} tone="light" eyebrow="Backstage pass" title={"Built for the living-\u2060room headliner"} />
      {/* Dividers are real borders on each cell (left + top), so each one is painted by the cell after it and
          a neighbor's pixel-snapped background can't cover it. The grid overhangs left/top by 1px so the outer
          edge's copies are clipped. A gap-px over a colored background drops lines at fractional widths. */}
      <div className="mx-auto mt-16 max-w-6xl overflow-hidden cut-xl border border-neutral-300">
        <div className="-ml-px -mt-px grid sm:grid-cols-2 lg:grid-cols-3">
        {features.map((f, i) => (
          <article
            key={f.title}
            className="reveal group relative border-l border-t border-neutral-300 bg-paper p-8 transition-colors duration-300 hover:bg-white sm:p-10"
            style={{ "--c": f.color } as CSSProperties}
          >
            <span className="absolute inset-x-0 top-0 h-1 origin-left scale-x-0 bg-[var(--c)] transition-transform duration-500 group-hover:scale-x-100" />
            <div className="flex items-center gap-3">
              <span
                className="block size-5 rounded-full shadow-[inset_0_3px_0_rgb(255_255_255/0.5),0_4px_12px_-2px_var(--c)]"
                style={{ background: "var(--c)" }}
                aria-hidden="true"
              />
              <span className="font-mono text-xs text-neutral-600" aria-hidden="true">{String(i + 1).padStart(2, "0")}</span>
            </div>
            <Title className="mt-6 text-xl font-bold uppercase tracking-tight">{f.title}</Title>
            <p className="mt-3 leading-relaxed text-neutral-600">{f.body}</p>
          </article>
        ))}
        </div>
      </div>
    </section>
  );
}
