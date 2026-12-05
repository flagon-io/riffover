import Link from "next/link";
import { SectionHeading } from "@/components/ui";
import { lanes } from "@/lib/site";

/*
 * The home page's "more than a highway" section: the stage that plays along, and scores that count. Two
 * cards, each with what you get and a link to the details. Copy stays in step with the Features cards
 * ("A stage that plays along", "Runs on a laptop", "Scores that count") in lib/content.ts.
 */
const cards = [
  {
    color: lanes.blue,
    kicker: "The stage",
    title: "A band and a crowd that play along",
    body: "A band on the deck plays the song with you, and a low-poly crowd bounces to the beat. Both erupt at your streaks, your Surge and a strong finish.",
    points: [
      "Guitar, vocals, bass and drums on stage",
      "Real crowd recordings, and applause that follows how you played",
      "LOW, MEDIUM and HIGH graphics: LOW holds 60 fps on ordinary laptop graphics",
    ],
    link: { href: "/features", label: "All features" },
  },
  {
    color: lanes.orange,
    kicker: "Scores",
    title: "Scores that count, if you want them",
    body: "Accounts are optional. Sign the game in with a code and each run uploads as a replay that our server judges again, so the leaderboards only hold verified scores.",
    points: [
      "Boards for the free catalog and approved Discover charts, by part and difficulty",
      "A profile, an avatar and friends to follow",
      "Signed out or offline, your scores stay on your PC",
    ],
    link: { href: "/leaderboards", label: "See the leaderboards" },
  },
];

export default function Show() {
  return (
    <section className="bg-night px-5 py-24 sm:py-32" aria-labelledby="show-title">
      <SectionHeading eyebrow="The show" title="More than a highway." id="show-title" />
      <div className="mx-auto mt-12 grid max-w-6xl gap-6 sm:mt-16 md:grid-cols-2">
        {cards.map((c) => (
          <article key={c.title} className="reveal flex flex-col cut-xl border border-white/10 bg-ink p-6 sm:p-8">
            <p className="text-xs font-bold uppercase tracking-[0.22em]" style={{ color: c.color }}>
              {c.kicker}
            </p>
            <h3 className="mt-4 font-display text-3xl uppercase leading-[1.02] text-balance text-white sm:text-4xl">{c.title}</h3>
            <p className="mt-4 leading-relaxed text-white/75">{c.body}</p>
            <ul className="mt-6 space-y-2.5 border-t border-white/10 pt-6 text-sm leading-snug text-white/65">
              {c.points.map((pt) => (
                <li key={pt} className="flex gap-2.5">
                  <span aria-hidden="true" className="mt-1.5 size-1.5 shrink-0 rounded-full" style={{ background: c.color }} />
                  {pt}
                </li>
              ))}
            </ul>
            <Link
              href={c.link.href}
              className="mt-auto inline-flex w-fit items-center gap-2 pt-8 font-mono text-[11px] uppercase tracking-[0.24em] text-white/70 transition-colors hover:text-amber"
            >
              {c.link.label} <span aria-hidden="true">→</span>
            </Link>
          </article>
        ))}
      </div>
    </section>
  );
}
