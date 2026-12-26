import Link from "next/link";
import { EditorScreen, TakeScreen } from "@/components/sections/GameScreen";
import { Eyebrow } from "@/components/ui";

/*
 * The home page's STUDIO pillar: Riffover makes charts as well as playing them. Four steps from a song to a
 * published chart, beside RECORD's TAKE page and the chart editor, lit with the recording light. Copy stays in step
 * with the Features page's MAKE chapter (featureChapters in lib/content.ts) and docs/creating-content.md.
 */
const steps = [
  {
    name: "Auto chart",
    body: "Riffover listens once and writes guitar, bass and drums at four difficulties. Your audio is never saved or uploaded.",
  },
  {
    name: "Record",
    body: "Play along and every strum, chord, hold, hammer-on and drum hit is written down. Keep the take you love: Hard, Medium and Easy are made from it.",
  },
  {
    name: "Edit it",
    body: "Fix any chart right on the highway: step through the song, toggle notes with your keyboard or guitar, and TEST FROM HERE.",
  },
  {
    name: "Publish",
    body: "Signed in, put your chart on EXPLORE with your name on it. Publish a newer version and the same listing updates.",
  },
];

export default function Make() {
  return (
    <section id="make" className="relative isolate scroll-mt-16 overflow-hidden bg-ink px-5 py-24 sm:py-32" aria-labelledby="make-title">
      <div
        aria-hidden="true"
        className="absolute inset-0 -z-10 bg-[radial-gradient(50%_50%_at_0%_10%,rgb(255_46_136/0.16),transparent_70%),radial-gradient(45%_50%_at_100%_100%,rgb(255_178_46/0.1),transparent_70%)]"
      />
      <div className="mx-auto grid max-w-6xl items-center gap-12 lg:grid-cols-[5fr_7fr] lg:gap-16">
        <div className="reveal min-w-0">
          <Eyebrow className="flex items-center gap-2.5 text-hot">
            <span aria-hidden="true" className="size-2.5 animate-pulse rounded-full bg-hot shadow-[0_0_12px_var(--color-hot)]" />
            Studio
          </Eyebrow>
          <h2 id="make-title" className="mt-5 font-display text-[clamp(2.75rem,7vw,4.75rem)] uppercase leading-[0.92] text-white">
            Don&apos;t just play charts. <span className="gold">Make them.</span>
          </h2>
          <p className="mt-6 max-w-xl text-lg leading-relaxed text-white/75">
            STUDIO is where a song becomes a chart, and the chart becomes yours. Every chart is kept as a version, so trying again never loses
            the one you had.
          </p>
          <ol className="mt-8 space-y-5 border-t border-white/10 pt-6">
            {steps.map((s, i) => (
              <li key={s.name} className="flex gap-4">
                <span aria-hidden="true" className="w-7 shrink-0 font-display text-2xl leading-none text-hot">
                  {String(i + 1).padStart(2, "0")}
                </span>
                <div className="min-w-0">
                  <h3 className="text-sm font-bold uppercase tracking-[0.16em] text-white">{s.name}</h3>
                  <p className="mt-1.5 text-sm leading-relaxed text-white/70">{s.body}</p>
                </div>
              </li>
            ))}
          </ol>
          <Link
            href="/docs/creating-content"
            className="mt-8 inline-flex items-center gap-2 font-mono text-[11px] uppercase tracking-[0.24em] text-white/70 transition-colors hover:text-amber"
          >
            Make songs and charts <span aria-hidden="true">→</span>
          </Link>
        </div>
        <div className="reveal grid min-w-0 gap-5 sm:grid-cols-2 sm:items-start">
          <TakeScreen />
          <EditorScreen />
        </div>
      </div>
    </section>
  );
}
