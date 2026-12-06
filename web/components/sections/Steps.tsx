import Stage from "@/components/stage/Stage";
import { PageHero } from "@/components/PageHero";
import { type HeadingLevel, SectionHeading, subheading } from "@/components/ui";
import { steps, stepsIntro } from "@/lib/content";
import { laneColors } from "@/lib/site";

export default function Steps({ as = "h2" }: { as?: HeadingLevel }) {
  const Title = subheading(as);
  const visuals = [<Learn key="learn" />, <CountIn key="count" />, <Stage key="hw" variant="game" />];
  // On its own page it opens with the site's page hero; on the home page, with a section heading.
  const page = as === "h1";
  const eyebrow = "How it works";
  const title = "Any song to the stage in three steps.";
  return (
    <>
      {page && <PageHero glow="steps" seed={59} size="lg" width="max-w-6xl" eyebrow={eyebrow} title={title} lede={stepsIntro} />}
      <section id="how" className={`bg-paper px-5 text-neutral-950 ${page ? "py-14 sm:py-20" : "py-24 sm:py-32"}`}>
      {!page && (
        <>
          <SectionHeading as={as} tone="light" eyebrow={eyebrow} title={title} />
          <p className="reveal mx-auto mt-6 max-w-2xl text-center text-base leading-relaxed text-neutral-700 sm:text-lg">{stepsIntro}</p>
        </>
      )}
      <ol className={`mx-auto grid max-w-6xl gap-6 md:grid-cols-3 ${page ? "" : "mt-12 sm:mt-16"}`}>
        {steps.map((s, i) => (
          // From md up the cards share row tracks (subgrid), so each row (picture, number, title, body, points)
          // lines up across all three, and the rule above the points sits at one height.
          <li key={s.title} className="reveal group flex flex-col overflow-hidden cut-xl bg-neutral-950 text-white md:row-span-5 md:grid md:grid-rows-subgrid md:gap-0">
            <div className="relative aspect-[4/3] overflow-hidden border-b border-white/10 bg-[radial-gradient(80%_70%_at_50%_100%,#22163a,#0b0812)]">
              {visuals[i]}
            </div>
            <div className="flex items-baseline gap-3 px-6 pt-6 sm:px-7 sm:pt-7">
              <span className="font-display text-5xl leading-none" style={{ color: laneColors[i * 2] }}>
                {String(i + 1).padStart(2, "0")}
              </span>
              <span className="text-xs font-bold uppercase tracking-[0.22em] text-white/60">{s.kicker}</span>
            </div>
            <Title className="mt-4 px-6 text-2xl font-bold uppercase tracking-tight sm:px-7">{s.title}</Title>
            <p className="mt-3 px-6 leading-relaxed text-white/75 sm:px-7">{s.body}</p>
            <ul className="mx-6 mt-5 mb-6 space-y-2 self-start border-t border-white/10 pt-5 text-sm leading-snug text-white/60 sm:mx-7 sm:mb-7">
              {s.points.map((pt) => (
                <li key={pt} className="flex gap-2.5">
                  <span aria-hidden="true" className="mt-1.5 size-1.5 shrink-0 rounded-full" style={{ background: laneColors[i * 2] }} />
                  {pt}
                </li>
              ))}
            </ul>
          </li>
        ))}
      </ol>
      </section>
    </>
  );
}

/** A waveform being scanned, with onsets popping out as gems. */
function Learn() {
  const bars = Array.from({ length: 36 }, (_, i) => 0.25 + 0.75 * Math.abs(Math.sin(i * 1.7) * Math.cos(i * 0.45)));
  return (
    <div className="absolute inset-0 flex flex-col justify-center px-8">
      <div className="relative flex h-28 items-center gap-[3px]">
        {bars.map((h, i) => (
          <span
            key={i}
            className="block flex-1 origin-center rounded-full bg-gradient-to-t from-hot to-amber"
            style={{
              height: `${h * 100}%`,
              animation: `eq ${0.9 + (i % 5) * 0.17}s ease-in-out ${i * -0.07}s infinite`,
            }}
          />
        ))}
        {/* The track spans the waveform and slides by its own width, so the scan is a transform (no layout per frame). */}
        <span className="pointer-events-none absolute inset-y-[-12px] inset-x-0" style={{ animation: "scan 3.2s linear infinite" }}>
          <span className="absolute inset-y-0 left-0 w-0.5 bg-white shadow-[0_0_16px_4px_rgb(255_255_255/0.6)]" />
        </span>
      </div>
      <div className="mt-6 flex items-center justify-between font-mono text-[11px] uppercase tracking-widest text-white/60">
        <span className="flex items-center gap-2">
          <span className="size-2 animate-pulse rounded-full bg-lane-red" /> Learning
        </span>
        <span>beat · onsets · pitch</span>
      </div>
    </div>
  );
}

/**
 * What PLAY does, as a 6-second loop: the music app is paused, the crowd swells, four stick clicks
 * on the song's beat, and on the downbeat the song comes back in. The last frame (playing) is the
 * still shown with reduced motion.
 */
function CountIn() {
  // "both" holds the last frame once a run ends: reduced motion cuts each animation to one instant run, and
  // without it every layer snapped back to its base style, so Paused and Playing showed on top of each other.
  const loop = "6s infinite both";
  return (
    <div className="absolute inset-0 overflow-hidden">
      {/* Crowd: dark heads along the bottom, lit from behind as they swell */}
      <div
        className="absolute inset-x-0 bottom-0 h-1/2 bg-[radial-gradient(70%_90%_at_50%_100%,#ff7a1a,#8b5cf6_45%,transparent_75%)]"
        style={{ animation: `ci-crowd ${loop}` }}
      />
      <div className="absolute inset-x-0 bottom-0 h-14 bg-[repeating-radial-gradient(circle_at_50%_150%,rgb(0_0_0)_0_14px,rgb(20_12_32)_14px_15px)]" />

      <div className="absolute inset-x-7 top-6 flex flex-col gap-6">
        {/* The music app's now-playing card */}
        <div className="flex items-center gap-3 cut-lg border border-white/10 bg-black/70 p-3 sm:bg-black/55 sm:backdrop-blur-sm">
          <div className="size-11 shrink-0 cut-sm bg-[linear-gradient(135deg,#ff2e88,#8b5cf6_55%,#ffb020)]" />
          <div className="min-w-0 flex-1">
            <div className="flex items-center justify-between gap-2">
              <span className="truncate text-sm font-bold">Your song</span>
              <span className="relative h-5 w-24 shrink-0 font-mono text-[10px] uppercase tracking-widest">
                <span className="absolute inset-0 grid place-items-center rounded-full bg-white/10 text-white/70" style={{ animation: `ci-paused ${loop}` }}>
                  ❚❚ Paused
                </span>
                <span className="absolute inset-0 grid place-items-center rounded-full bg-lane-green/20 text-lane-green" style={{ animation: `ci-playing ${loop}` }}>
                  ▶ Playing
                </span>
              </span>
            </div>
            <div className="mt-2 h-1 overflow-hidden rounded-full bg-white/15">
              <div className="h-full origin-left rounded-full bg-white" style={{ animation: `ci-progress ${loop} linear` }} />
            </div>
          </div>
        </div>

        {/* Four stick clicks on the beat, then the downbeat */}
        <div className="flex items-center justify-center gap-4">
          {[0, 1, 2, 3].map((i) => (
            <span
              key={i}
              className="grid size-10 place-items-center rounded-full border-2 border-amber font-display text-lg text-amber"
              style={{ animation: `ci-click ${loop}`, animationDelay: `${i * 0.5}s` }}
            >
              {i + 1}
            </span>
          ))}
        </div>
        <p className="text-center font-mono text-[11px] uppercase tracking-widest text-white/60">
          <span className="relative inline-block h-4 w-56">
            <span className="absolute inset-0" style={{ animation: `ci-paused ${loop}` }}>
              Crowd up · count-in
            </span>
            <span className="absolute inset-0 text-amber" style={{ animation: `ci-playing ${loop}` }}>
              Song in on the downbeat
            </span>
          </span>
        </p>
      </div>
    </div>
  );
}
