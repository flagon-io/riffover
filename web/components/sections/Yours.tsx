import Link from "next/link";
import { laneColors } from "@/lib/site";

/*
 * The home page's last pillar: Riffover stays yours. Play without signing in, no online check, and it keeps working if
 * our servers go away. Copy stays in step with the Features page's YOURS chapter (featureChapters in lib/content.ts)
 * and docs/works-without-riffover.md.
 */
const promises = [
  {
    title: "Play without signing in",
    body: "Charting, playing, getting songs from EXPLORE and keeping your scores all work signed out. A free account adds online rooms, friends and verified scores.",
  },
  {
    title: "Plays offline",
    body: "There's no online check to launch. Offline, replays for the leaderboards wait on your PC and upload later.",
  },
  {
    title: "Works without us",
    body: "If our servers ever go away, the game keeps playing and says plainly what it can't reach. Add any song source you like: the protocol is open.",
  },
  {
    title: "Your files, open code",
    body: "Charts, songs and scores are plain files on your PC. The game is open source, and the code and every build are on GitHub.",
  },
];

export default function Yours() {
  return (
    <section id="yours" className="scroll-mt-16 bg-paper px-5 py-24 text-neutral-950 sm:py-32" aria-labelledby="yours-title">
      <div className="mx-auto max-w-6xl">
        <header className="reveal max-w-4xl">
          <p className="text-xs font-bold uppercase tracking-[0.22em] text-neutral-600">Yours to keep</p>
          <h2 id="yours-title" className="mt-4 font-display text-[clamp(2.75rem,7vw,5rem)] uppercase leading-[0.92] text-balance">
            Accounts optional. No online check. Nothing that expires.
          </h2>
          <p className="mt-6 max-w-2xl text-lg leading-relaxed text-neutral-700">
            We agree with Stop Killing Games: a game you have should keep working after its makers stop supporting it. Riffover is built that
            way from the start.
          </p>
        </header>
        <ul className="reveal mt-14 grid gap-x-8 gap-y-10 sm:mt-16 sm:grid-cols-2 lg:grid-cols-4">
          {promises.map((p, i) => (
            <li key={p.title} className="border-t-4 pt-5" style={{ borderColor: laneColors[i % laneColors.length] }}>
              <h3 className="font-display text-3xl uppercase leading-none">{p.title}</h3>
              <p className="mt-3 text-sm leading-relaxed text-neutral-700">{p.body}</p>
            </li>
          ))}
        </ul>
        <Link
          href="/docs/works-without-riffover"
          className="reveal mt-12 inline-flex items-center gap-2 font-mono text-[11px] uppercase tracking-[0.24em] text-neutral-700 transition-colors hover:text-neutral-950"
        >
          Works without our servers <span aria-hidden="true">→</span>
        </Link>
      </div>
    </section>
  );
}
