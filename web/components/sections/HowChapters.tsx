import Link from "next/link";
import type { ReactNode } from "react";
import { SectionHeading } from "@/components/ui";
import { howChapters } from "@/lib/content";
import { lanes } from "@/lib/site";

/*
 * How it works, past the first song: STUDIO's versions, RECORD and the chart editor, EXPLORE, scores and ratings, and what stays yours. Each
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

/** Lane colors in fret order, for the editor's mini highway. */
const fretColors = [lanes.green, lanes.red, lanes.yellow, lanes.blue, lanes.orange];

/** The editor's highway from above: gems coming down toward the strike line (the cursor), where two sit lit. */
const editorNotes: { lane: number; y: number; len?: number; at?: boolean; hopo?: boolean }[] = [
  { lane: 1, y: 82, at: true },
  { lane: 2, y: 82, at: true },
  { lane: 0, y: 66 },
  { lane: 1, y: 52, hopo: true },
  { lane: 2, y: 40, len: 18 },
  { lane: 3, y: 26 },
  { lane: 1, y: 14 },
  { lane: 4, y: 6 },
];

function EditorHighway() {
  return (
    <div className="relative mx-auto h-56 max-w-72 overflow-hidden border-x border-white/15 bg-[linear-gradient(to_bottom,transparent,rgb(255_255_255/0.05))]">
      {[1, 2, 3, 4].map((i) => (
        <span key={i} className="absolute inset-y-0 w-px bg-white/8" style={{ left: `${i * 20}%` }} />
      ))}
      {[10, 30, 50, 70].map((y) => (
        <span key={y} className="absolute inset-x-0 h-px bg-white/12" style={{ top: `${y}%` }} />
      ))}
      {editorNotes.map((n) => (
        <span key={`${n.lane}-${n.y}`}>
          {n.len && (
            <span
              className="absolute w-1.5 -translate-x-1/2 rounded-full opacity-70"
              style={{ left: `${n.lane * 20 + 10}%`, top: `${n.y - n.len}%`, height: `${n.len}%`, background: fretColors[n.lane] }}
            />
          )}
          <span
            className={`absolute size-6 -translate-x-1/2 -translate-y-1/2 rounded-full ${n.hopo ? "ring-4 ring-inset ring-white/80" : ""} ${n.at ? "shadow-[0_0_0_3px_white,0_0_18px_4px_rgb(255_255_255/0.6)]" : ""}`}
            style={{ left: `${n.lane * 20 + 10}%`, top: `${n.y}%`, background: fretColors[n.lane] }}
          />
        </span>
      ))}
      <span className="absolute inset-x-0 h-0.5 bg-white/70" style={{ top: "82%" }} />
      {fretColors.map((c, i) => (
        <span
          key={c + i}
          className="absolute size-7 -translate-x-1/2 -translate-y-1/2 rounded-full border-[3px]"
          style={{ left: `${i * 20 + 10}%`, top: "82%", borderColor: c }}
        />
      ))}
    </div>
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
  editor: (
    <Screen eyebrow="Studio · Chart editor" title="Escape from Chaosland" footer="↑↓ Step · A S D F G Toggle · Space Play · T Test · Esc Menu">
      <div className="mb-4 flex flex-wrap gap-2">
        <Pill on>Snap 1/16</Pill>
        <Pill>Bar 29.2</Pill>
        <Pill>Guitar expert</Pill>
        <Pill>Unsaved</Pill>
      </div>
      <EditorHighway />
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
