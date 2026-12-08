import Link from "next/link";
import { PartsScreen } from "@/components/sections/GameScreen";
import { Eyebrow } from "@/components/ui";
import { lanes } from "@/lib/site";

/*
 * The home page's multiplayer section: up to four players on one computer or online, beside a mock of part select with
 * three seats taken and the fourth open. Copy stays in step with the Features page's band hero (featureChapters in
 * lib/content.ts) and docs/getting-started.md (#local-multiplayer, #online-play).
 */
const points = [
  "Guitar, bass, drums and vocals at once, each player on their own highway",
  "Online rooms for up to four PCs: friends join with a code or an invite link, no account needed",
  "The host picks the song; a friend who doesn't have it gets it while the room waits",
  "Drop out and the band plays on; the song only ends if everyone does",
];

export default function Band() {
  return (
    <section className="relative isolate overflow-hidden bg-night px-5 py-24 sm:py-32" aria-labelledby="band-title">
      <div
        aria-hidden="true"
        className="absolute inset-0 -z-10 bg-[radial-gradient(50%_60%_at_85%_40%,rgb(77_171_247/0.16),transparent_70%),radial-gradient(40%_50%_at_10%_90%,rgb(61_220_132/0.1),transparent_70%)]"
      />
      <div className="mx-auto grid max-w-6xl items-center gap-12 lg:grid-cols-[5fr_6fr] lg:gap-16">
        <div className="reveal min-w-0">
          <Eyebrow className="text-amber">Local and online multiplayer</Eyebrow>
          <h2 id="band-title" className="mt-5 font-display text-[clamp(3.25rem,9vw,7rem)] uppercase leading-[0.92] text-white">
            Bring <span className="gold">the band.</span>
          </h2>
          <p className="mt-6 max-w-xl text-lg leading-relaxed text-white/75">
            Up to four players, each on their own part and difficulty. On one computer, grab a controller and press Green on
            part select. On their own computers, open a room with PLAY ONLINE, send the code, and play the song together.
          </p>
          <ul className="mt-8 space-y-2.5 border-t border-white/10 pt-6 text-sm leading-snug text-white/70 sm:text-base">
            {points.map((pt) => (
              <li key={pt} className="flex gap-2.5">
                <span aria-hidden="true" className="mt-1.5 size-1.5 shrink-0 rounded-full sm:mt-2" style={{ background: lanes.blue }} />
                {pt}
              </li>
            ))}
          </ul>
          <p className="mt-6 border-l-2 border-amber pl-3 text-sm leading-snug text-white/70">
            Signed in, FRIENDS on the main menu shows who&apos;s online and who&apos;s in a room. JOIN THEIR ROOM takes one press.
          </p>
          <Link
            href="/docs/getting-started#online-play"
            className="mt-8 inline-flex items-center gap-2 font-mono text-[11px] uppercase tracking-[0.24em] text-white/70 transition-colors hover:text-amber"
          >
            How to play together <span aria-hidden="true">→</span>
          </Link>
        </div>
        <div className="reveal min-w-0">
          <PartsScreen />
        </div>
      </div>
    </section>
  );
}
