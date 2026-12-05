import Link from "next/link";
import { SectionHeading } from "@/components/ui";
import { lanes } from "@/lib/site";

/*
 * The three modes, as the game's main menu has them: PLAY (songs Riffover knows), STUDIO (charts for songs it
 * doesn't know yet, kept as versions) and EXPLORE (finding and managing songs). STUDIO's red is the recording light. Copy stays
 * in step with the FAQ's "What are PLAY, STUDIO and EXPLORE?" in lib/content.ts.
 */
const modes = [
  {
    color: lanes.green,
    name: "Play",
    title: "Songs Riffover knows",
    body: "Your setlist: every song you've charted, downloaded or imported. Pick guitar or drums and a difficulty, get counted in, and play.",
    points: ["Each part keeps its own best scores", "Verified leaderboards, if you sign in"],
    soon: null,
    link: { href: "/how-it-works", label: "How it works" },
  },
  {
    color: lanes.red,
    name: "Studio",
    title: "Songs it doesn't know yet",
    body: "Play any song in your music app, then open CREATE in STUDIO and choose AUTO CHART: Riffover listens once and charts it for guitar and drums. Or GET CHART when a source already has one for that recording.",
    points: [
      "Every chart you make is kept as a version: pick the one you play, delete the rest",
      "Scores are kept per version, and the song's best says which one it was set on",
      "The audio stays on your PC and is gone once the chart is built",
    ],
    soon: "EDIT IT opens any chart in the editor, right on the highway: fix notes with your keyboard or guitar and test from any spot. Coming next: PUBLISH, to share a version on Explore.",
    link: { href: "/docs/getting-started", label: "Getting started" },
  },
  {
    color: lanes.blue,
    name: "Explore",
    title: "Find and manage your songs",
    body: "Free, openly licensed songs that play right inside Riffover, and charts from every source you've added, rated by the players who finished them. ON THIS PC lists everything Riffover keeps, biggest first, to clear space.",
    points: ["Every free song comes with a hand-made chart", "Several charts for one song? The best rated comes first", "Add any source: the protocol is open"],
    soon: null,
    link: { href: "/explore", label: "Browse Explore" },
  },
];

export default function Modes() {
  return (
    <section className="bg-night px-5 py-24 sm:py-32" aria-labelledby="modes-title">
      <SectionHeading eyebrow="Three ways in" title="Play. Studio. Explore." id="modes-title" />
      <div className="mx-auto mt-12 grid max-w-6xl gap-6 sm:mt-16 lg:grid-cols-3">
        {modes.map((m) => (
          <article key={m.name} className="reveal flex flex-col cut-xl border border-white/10 bg-ink p-6 sm:p-8">
            <p className="font-display text-4xl uppercase leading-none sm:text-5xl" style={{ color: m.color }}>
              {m.name}
            </p>
            <h3 className="mt-3 text-lg font-bold text-balance text-white">{m.title}</h3>
            <p className="mt-3 leading-relaxed text-white/75">{m.body}</p>
            <ul className="mt-6 space-y-2.5 border-t border-white/10 pt-6 text-sm leading-snug text-white/65">
              {m.points.map((pt) => (
                <li key={pt} className="flex gap-2.5">
                  <span aria-hidden="true" className="mt-1.5 size-1.5 shrink-0 rounded-full" style={{ background: m.color }} />
                  {pt}
                </li>
              ))}
            </ul>
            {m.soon && <p className="mt-6 border-l-2 border-hot pl-3 text-sm leading-snug text-white/70">{m.soon}</p>}
            <Link
              href={m.link.href}
              className="mt-auto inline-flex w-fit items-center gap-2 pt-8 font-mono text-[11px] uppercase tracking-[0.24em] text-white/70 transition-colors hover:text-amber"
            >
              {m.link.label} <span aria-hidden="true">→</span>
            </Link>
          </article>
        ))}
      </div>
    </section>
  );
}
