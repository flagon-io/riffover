import Link from "next/link";
import { SectionHeading } from "@/components/ui";
import { lanes } from "@/lib/site";

/*
 * The three modes, in the game's main menu order: PLAY (songs Riffover knows), EXPLORE (finding and managing songs)
 * and STUDIO (charts for songs it doesn't know yet, kept as versions). STUDIO's red is the recording light. Every card
 * has the same parts, so none runs longer. Copy stays in step with the FAQ's "What are PLAY, EXPLORE and STUDIO?" in
 * lib/content.ts.
 */
const modes = [
  {
    color: lanes.green,
    name: "Play",
    title: "Songs Riffover knows",
    body: "Your setlist: every song you've charted, downloaded or imported. Pick a part and a difficulty, get counted in, and play. Friends join on part select, or from their own PCs with PLAY ONLINE.",
    points: ["Up to four players, on one PC or online", "Each part keeps its own best scores", "Verified leaderboards, if you sign in"],
    link: { href: "/how-it-works", label: "How it works" },
  },
  {
    color: lanes.blue,
    name: "Explore",
    title: "Find more to play",
    body: "Free, openly licensed songs that play right inside Riffover, and community charts from every source you add, rated by the players who finished them.",
    points: [
      "Every free song comes with a hand-made chart",
      "Open in Riffover, straight from riffover.com",
      "Several charts for one song? The best rated comes first",
      "Add any source: the protocol is open",
    ],
    link: { href: "/explore", label: "Browse Explore" },
  },
  {
    color: lanes.red,
    name: "Studio",
    title: "Make the chart yours",
    body: "Play any song in your music app and AUTO CHART it in one listen. Or RECORD your own take, fix it note by note, and PUBLISH it to Explore.",
    points: [
      "Every chart is kept as a version: pick the one you play",
      "EDIT IT fixes any chart right on the highway, with your keyboard or guitar",
      "GET CHART grabs a shared chart for the song that's playing",
      "AUTO CHART never saves or uploads your audio",
    ],
    link: { href: "/docs/getting-started", label: "Getting started" },
  },
];

export default function Modes() {
  return (
    <section className="bg-night px-5 py-24 sm:py-32" aria-labelledby="modes-title">
      <SectionHeading eyebrow="Three ways in" title="Play. Explore. Studio." id="modes-title" />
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
