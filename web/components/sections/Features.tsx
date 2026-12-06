import type { CSSProperties, ReactNode } from "react";
import {
  EditorScreen,
  ExploreScreen,
  FilesScreen,
  Pill,
  ResultsScreen,
  Row,
  Screen,
  fretColors,
} from "@/components/sections/GameScreen";
import Stage from "@/components/stage/Stage";
import { Eyebrow, GemRow } from "@/components/ui";
import { type FeatureChapter, type FeatureVisual, featureChapters, featuresIntro } from "@/lib/content";
import { lanes } from "@/lib/site";

/*
 * The Features page: a title with an index of four chapters (PLAY, FIND, MAKE, YOURS), then each chapter with a
 * big headline, its hero features beside mocks of the game's screens, and the rest as a light list. The chapters
 * switch between night and paper like the home page, and each lays its heroes out differently, so the page has a
 * rhythm instead of a wall of equal cards. Copy: featureChapters in lib/content.ts.
 */
export default function Features() {
  return (
    <>
      <FeaturesTop />
      {featureChapters.map((c, i) => (
        <Chapter key={c.id} chapter={c} number={i + 1} light={i % 2 === 1} />
      ))}
    </>
  );
}

function FeaturesTop() {
  return (
    <section className="relative isolate overflow-hidden bg-ink px-5 pt-32 pb-16 sm:pt-40 sm:pb-20" aria-labelledby="features-title">
      <div
        aria-hidden="true"
        className="absolute inset-0 -z-10 bg-[radial-gradient(55%_60%_at_85%_0%,rgb(139_92_246/0.28),transparent_70%),radial-gradient(40%_50%_at_10%_10%,rgb(255_46_136/0.18),transparent_70%)]"
      />
      <div className="reveal mx-auto max-w-6xl">
        <Eyebrow className="text-amber">Features</Eyebrow>
        <h1 id="features-title" className="mt-5 max-w-5xl font-display text-[clamp(3.25rem,9vw,8rem)] uppercase leading-[0.92] text-white">
          Built for the living-room <span className="gold">headliner</span>
        </h1>
        <p className="mt-7 max-w-2xl text-lg leading-relaxed text-white/75 sm:text-xl">{featuresIntro}</p>
        <GemRow className="mt-9" size={14} />
      </div>
      <nav aria-label="Chapters" className="reveal mx-auto mt-14 max-w-6xl sm:mt-20">
        <ol className="grid grid-cols-2 border-t border-white/10 lg:grid-cols-4">
          {featureChapters.map((c, i) => (
            <li key={c.id} className={`border-b border-white/10 lg:border-b-0 ${i % 2 === 1 ? "border-l pl-5" : "pr-5"} lg:border-l lg:px-6 lg:first:border-l-0 lg:first:pl-0`}>
              <a href={`#${c.id}`} className="group block py-6">
                <span className="font-mono text-xs tracking-[0.2em]" style={{ color: c.color }}>
                  {String(i + 1).padStart(2, "0")}
                </span>
                <span className="mt-2 block font-display text-3xl uppercase leading-none text-white transition-colors group-hover:text-amber sm:text-4xl">
                  {c.label} <span aria-hidden="true" className="inline-block text-xl transition-transform group-hover:translate-y-1">↓</span>
                </span>
                <span className="mt-2 block text-sm leading-snug text-white/60">{c.pitch}</span>
              </a>
            </li>
          ))}
        </ol>
      </nav>
    </section>
  );
}

/** Colors for one chapter's tone: paper chapters carry dark text, and lane colors only as dots and bars. */
function tone(light: boolean) {
  return light
    ? { section: "bg-paper text-neutral-950", body: "text-neutral-700", soft: "text-neutral-600", rule: "border-neutral-300", label: "text-neutral-600" }
    : { section: "bg-night text-white", body: "text-white/75", soft: "text-white/60", rule: "border-white/10", label: "" };
}

function Chapter({ chapter: c, number, light }: { chapter: FeatureChapter; number: number; light: boolean }) {
  const t = tone(light);
  const [first, second] = c.heroes;
  return (
    <section
      id={c.id}
      aria-labelledby={`${c.id}-title`}
      className={`scroll-mt-16 px-5 py-24 sm:py-32 ${t.section}`}
      style={{ "--c": c.color } as CSSProperties}
    >
      <div className="mx-auto max-w-6xl">
        <ChapterHeader chapter={c} number={number} light={light} centered={c.id === "find"} />

        {c.id === "play" && (
          <div className="mt-16 space-y-20 sm:mt-20 sm:space-y-28">
            <Split hero={first} light={light} visual={visuals[first.visual]} />
            <Split hero={second} light={light} visual={visuals[second.visual]} flip />
          </div>
        )}

        {c.id === "find" && (
          <div className="mt-16 grid gap-14 sm:mt-20 md:grid-cols-2 md:gap-10 lg:gap-16">
            {c.heroes.map((h) => (
              <article key={h.title} className="reveal flex min-w-0 flex-col">
                {visuals[h.visual]}
                <HeroText hero={h} light={light} className="mt-8" />
              </article>
            ))}
          </div>
        )}

        {c.id === "make" && (
          <div className="mt-16 space-y-16 sm:mt-20 sm:space-y-24">
            <Split hero={first} light={light} visual={visuals[first.visual]} />
            <Slab hero={second} />
          </div>
        )}

        {c.id === "yours" && (
          <>
            {c.stats && <Stats stats={c.stats} />}
            <div className="mt-20 space-y-20 sm:mt-28 sm:space-y-28">
              <Split hero={first} light={light} visual={visuals[first.visual]} />
              <Split hero={second} light={light} visual={visuals[second.visual]} flip />
            </div>
          </>
        )}

        <More items={c.more} light={light} />
      </div>
    </section>
  );
}

function ChapterHeader({ chapter: c, number, light, centered }: { chapter: FeatureChapter; number: number; light: boolean; centered: boolean }) {
  const t = tone(light);
  return (
    <header className={`reveal max-w-3xl ${centered ? "mx-auto text-center" : ""}`}>
      <p className={`flex items-center gap-3 font-mono text-xs font-medium uppercase tracking-[0.24em] ${centered ? "justify-center" : ""} ${t.label}`}>
        <span className="size-2.5 rounded-full bg-(--c) shadow-[0_0_12px_var(--c)]" aria-hidden="true" />
        <span>
          {String(number).padStart(2, "0")} · {c.label}
        </span>
      </p>
      <h2 id={`${c.id}-title`} className="mt-5 font-display text-[clamp(3rem,8vw,6rem)] uppercase leading-[0.92]">
        {c.title}
      </h2>
      <p className={`mt-6 text-lg leading-relaxed sm:text-xl ${t.body} ${centered ? "mx-auto max-w-2xl" : "max-w-2xl"}`}>{c.intro}</p>
    </header>
  );
}

type Hero = FeatureChapter["heroes"][number];

function HeroText({ hero, light, className = "" }: { hero: Hero; light: boolean; className?: string }) {
  const t = tone(light);
  return (
    <div className={`min-w-0 ${className}`}>
      <p className={`text-xs font-bold uppercase tracking-[0.22em] ${light ? "text-neutral-600" : "text-(--c)"}`}>{hero.eyebrow}</p>
      <h3 className="mt-3 font-display text-4xl uppercase leading-[0.98] text-balance sm:text-5xl">{hero.title}</h3>
      <p className={`mt-5 leading-relaxed sm:text-lg ${t.body}`}>{hero.body}</p>
    </div>
  );
}

/** A hero feature beside its visual; `flip` puts the visual first from lg up. */
function Split({ hero, light, visual, flip = false }: { hero: Hero; light: boolean; visual: ReactNode; flip?: boolean }) {
  return (
    <article className="reveal grid items-center gap-10 lg:grid-cols-2 lg:gap-16">
      <HeroText hero={hero} light={light} className={flip ? "lg:order-2" : ""} />
      <div className={`min-w-0 ${flip ? "lg:order-1" : ""}`}>{visual}</div>
    </article>
  );
}

/** The full-width moment of MAKE: RECORD and the editor in one dark panel lit with the recording light. */
function Slab({ hero }: { hero: Hero }) {
  return (
    <article className="reveal relative isolate overflow-hidden cut-xl border border-white/10 bg-ink px-6 py-10 sm:px-10 sm:py-14 lg:px-14">
      <div
        aria-hidden="true"
        className="absolute inset-0 -z-10 bg-[radial-gradient(60%_70%_at_0%_0%,rgb(255_46_136/0.22),transparent_70%),radial-gradient(50%_60%_at_100%_100%,rgb(255_178_46/0.12),transparent_70%)]"
      />
      <div className="grid items-center gap-10 lg:grid-cols-[5fr_7fr] lg:gap-12">
        <div className="min-w-0">
          <p className="flex items-center gap-2.5 text-xs font-bold uppercase tracking-[0.22em] text-hot">
            <span aria-hidden="true" className="size-2.5 animate-pulse rounded-full bg-hot shadow-[0_0_12px_var(--color-hot)]" />
            {hero.eyebrow}
          </p>
          <h3 className="mt-4 font-display text-[clamp(3rem,7vw,5.5rem)] uppercase leading-[0.92] text-white">{hero.title}</h3>
          <p className="mt-6 leading-relaxed text-white/75 sm:text-lg">{hero.body}</p>
        </div>
        <div className="grid min-w-0 gap-5 sm:grid-cols-2 sm:items-start">
          <TakeScreen />
          <EditorScreen />
        </div>
      </div>
    </article>
  );
}

/** The big-number strip in YOURS: each stat under a lane-colored bar. */
function Stats({ stats }: { stats: NonNullable<FeatureChapter["stats"]> }) {
  return (
    <ul className="reveal mt-16 grid gap-x-8 gap-y-10 sm:mt-20 sm:grid-cols-2 lg:grid-cols-4">
      {stats.map((s, i) => (
        <li key={s.value} className="border-t-4 pt-5" style={{ borderColor: fretColors[i % fretColors.length] }}>
          <p className="font-display text-6xl uppercase leading-none text-neutral-950 sm:text-7xl">{s.value}</p>
          <p className="mt-3 max-w-64 text-sm leading-snug text-neutral-700">{s.label}</p>
        </li>
      ))}
    </ul>
  );
}

/** The chapter's other features: a light list under a rule, a dot, a title and a line each. */
function More({ items, light }: { items: FeatureChapter["more"]; light: boolean }) {
  const t = tone(light);
  return (
    <ul
      className={`reveal mt-20 grid gap-x-10 gap-y-9 border-t pt-10 sm:mt-24 sm:grid-cols-2 ${items.length === 4 ? "lg:grid-cols-4" : "lg:grid-cols-3"} ${t.rule}`}
    >
      {items.map((m) => (
        <li key={m.title} className="flex gap-3.5">
          <span aria-hidden="true" className="mt-1.5 size-2 shrink-0 rounded-full bg-(--c)" />
          <div className="min-w-0">
            <h3 className="text-sm font-bold uppercase tracking-[0.12em]">{m.title}</h3>
            <p className={`mt-2 text-sm leading-relaxed ${t.soft}`}>{m.line}</p>
          </div>
        </li>
      ))}
    </ul>
  );
}

/** The live stage with the game's HUD, the same one How it works opens with, framed like the game screens. */
function StageFrame() {
  return (
    <div aria-hidden="true" className="relative aspect-[4/3] overflow-hidden cut-xl border border-white/10 select-none">
      <Stage variant="game" />
    </div>
  );
}

/** Surge from behind the strike line: a glowing phrase coming down a tilted highway, the meter charging. */
const surgeNotes: { lane: number; y: number; len?: number; glow?: boolean }[] = [
  { lane: 0, y: 8 },
  { lane: 3, y: 18 },
  { lane: 1, y: 30, glow: true },
  { lane: 2, y: 42, glow: true },
  { lane: 3, y: 54, glow: true, len: 14 },
  { lane: 1, y: 72, glow: true },
  { lane: 2, y: 72, glow: true },
];

function SurgeVisual() {
  return (
    <div
      aria-hidden="true"
      className="relative aspect-[4/3] overflow-hidden cut-xl border border-white/10 bg-[radial-gradient(80%_70%_at_50%_100%,#0f2a52,#0b0812)] select-none"
    >
      <div className="absolute inset-x-0 -bottom-[6%] top-[8%] [perspective:520px]">
        <div className="relative mx-auto h-full w-[62%] origin-bottom [transform:rotateX(50deg)] border-x-2 border-lane-blue/70 bg-[linear-gradient(to_bottom,transparent,rgb(77_171_247/0.2))] shadow-[0_0_60px_-10px_var(--color-lane-blue)]">
          {[1, 2, 3, 4].map((i) => (
            <span key={i} className="absolute inset-y-0 w-px bg-white/10" style={{ left: `${i * 20}%` }} />
          ))}
          {[12, 36, 60].map((y) => (
            <span key={y} className="absolute inset-x-0 h-px bg-white/15" style={{ top: `${y}%` }} />
          ))}
          {surgeNotes.map((n) => (
            <span key={`${n.lane}-${n.y}`}>
              {n.len && (
                <span
                  className="absolute w-2 -translate-x-1/2 rounded-full bg-lane-blue shadow-[0_0_14px_4px_rgb(77_171_247/0.7)]"
                  style={{ left: `${n.lane * 20 + 10}%`, top: `${n.y - n.len}%`, height: `${n.len}%` }}
                />
              )}
              <span
                className={`absolute size-9 -translate-x-1/2 -translate-y-1/2 rounded-full border-4 ${n.glow ? "border-lane-blue shadow-[0_0_22px_6px_rgb(77_171_247/0.75)]" : "border-white/30"}`}
                style={{ left: `${n.lane * 20 + 10}%`, top: `${n.y}%`, background: fretColors[n.lane] }}
              />
            </span>
          ))}
          <span className="absolute inset-x-0 h-1 bg-white/80 shadow-[0_0_16px_2px_rgb(255_255_255/0.6)]" style={{ top: "86%" }} />
          {fretColors.map((c, i) => (
            <span
              key={c}
              className="absolute size-10 -translate-x-1/2 -translate-y-1/2 rounded-full border-4 bg-ink/70"
              style={{ left: `${i * 20 + 10}%`, top: "86%", borderColor: c }}
            />
          ))}
        </div>
      </div>
      <div className="absolute inset-x-5 top-5 flex items-start justify-between gap-4 sm:inset-x-7 sm:top-6">
        <div className="w-1/2 max-w-48">
          <p className="text-[10px] font-bold uppercase tracking-[0.24em] text-lane-blue">Surge</p>
          <div className="mt-2 flex gap-1">
            {Array.from({ length: 8 }, (_, i) => (
              <span key={i} className={`h-2 flex-1 cut-xs ${i < 6 ? "bg-lane-blue shadow-[0_0_8px_rgb(77_171_247/0.8)]" : "bg-white/12"}`} />
            ))}
          </div>
        </div>
        <p className="font-display text-4xl leading-none text-white sm:text-5xl">
          8<span className="text-lane-blue">×</span>
        </p>
      </div>
      <p className="absolute inset-x-0 bottom-4 text-center font-mono text-[10px] uppercase tracking-widest text-white/60">
        Tilt up · Select · Shift to unleash
      </p>
    </div>
  );
}

/** AUTO CHART listening to the song: the waveform, then what it's finding for each part. */
function LearnScreen() {
  const bars = Array.from({ length: 40 }, (_, i) => 0.22 + 0.78 * Math.abs(Math.sin(i * 1.7) * Math.cos(i * 0.45)));
  return (
    <Screen eyebrow="Studio · Create · Auto chart" title="Your song" footer="Let the song play to the end · Esc Cancel">
      <div className="flex h-20 items-center gap-[3px]">
        {bars.map((h, i) => (
          <span
            key={i}
            className="block flex-1 origin-center rounded-full bg-gradient-to-t from-hot to-amber"
            style={{ height: `${h * 100}%`, animation: `eq ${0.9 + (i % 5) * 0.17}s ease-in-out ${i * -0.07}s infinite` }}
          />
        ))}
      </div>
      <div className="mt-3 flex items-center justify-between font-mono text-[10px] uppercase tracking-widest text-white/55">
        <span className="flex items-center gap-2">
          <span className="size-2 animate-pulse rounded-full bg-lane-red" /> Listening
        </span>
        <span>1:42 / 3:58</span>
      </div>
      <div className="mt-4">
        <Row label="Beat" badge="Found" />
        <Row label="Guitar" value="Following the melody" on />
        <Row label="Drums" value="Kick · snare · hats" />
      </div>
    </Screen>
  );
}

/** RECORD's TAKE page, after the song ends: save the take as a version, line it up, or go again. */
function TakeScreen() {
  return (
    <Screen eyebrow="Studio · Record" title="Take 2" footer="↑↓ Choose · Enter Select">
      <Row label="Save as a version" on />
      <Row label="Line up notes" value="Gently" />
      <Row label="Try again" />
      <Row label="Take 1" dim />
      <p className="mt-4 text-sm leading-snug text-white/60">Hard, Medium and Easy are made from your Expert.</p>
    </Screen>
  );
}

/** EXPLORE's free catalog: openly licensed songs, each with a hand-made chart. */
function CatalogScreen() {
  const songs = [
    { title: "Escape from Chaosland", by: "Sectoid", license: "MIT", on: true },
    { title: "Armygeddon", by: "Muldjord", license: "CC BY-SA 3.0", on: false },
    { title: "Metal Madness", by: "Sectoid", license: "MIT", on: false },
  ];
  return (
    <Screen eyebrow="Free songs, ready to play" title="Explore" footer="↑↓ Choose · Enter Open · Esc Back">
      <div className="mb-4 flex gap-5 text-[10px] font-bold uppercase tracking-[0.2em] text-white/45">
        <span className="border-b-2 border-amber pb-1 text-white">Catalog</span>
        <span>For this song</span>
        <span>On this PC</span>
      </div>
      {songs.map((s) => (
        <div key={s.title} className={`-mx-3 flex items-center justify-between gap-3 cut-sm px-3 py-2 ${s.on ? "bg-white/10" : ""}`}>
          <div className="min-w-0">
            <p className="truncate font-display text-xl uppercase leading-tight text-white">{s.title}</p>
            <p className="truncate text-xs text-white/55">
              {s.by} · {s.license} · <span style={{ color: s.on ? lanes.green : undefined }}>Hand-made chart</span>
            </p>
          </div>
          {s.on && <Pill on>Play</Pill>}
        </div>
      ))}
    </Screen>
  );
}

const visuals: Record<FeatureVisual, ReactNode> = {
  stage: <StageFrame />,
  surge: <SurgeVisual />,
  learn: <LearnScreen />,
  record: <EditorScreen />,
  catalog: <CatalogScreen />,
  getchart: <ExploreScreen />,
  files: <FilesScreen />,
  results: <ResultsScreen />,
};
