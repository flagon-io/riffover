import Link from "next/link";
import type { ReactNode } from "react";
import { PartsScreen, RoomScreen } from "@/components/sections/GameScreen";
import { Eyebrow } from "@/components/ui";
import { lanes } from "@/lib/site";

/*
 * The home page's multiplayer section, one of its pillars: up to four players on one PC (beside a mock of part
 * select) and online across up to four PCs (beside a mock of the room's page), then what makes a room work. Copy
 * stays in step with the Features page's TOGETHER chapter (featureChapters in lib/content.ts) and
 * docs/getting-started.md (#local-multiplayer, #online-play, #friends).
 */
const local = [
  "Each player picks a part and a difficulty on their own controller",
  "A drum kit is its own player, and starts on drums",
  "Drop out and the band plays on; the song only ends if everyone does",
  "Nobody has to sign in, and there's no setup",
];

const online = [
  "Up to four PCs, and one PC can bring more than one player",
  "Opening a room needs a free Riffover account; joining works as a guest",
  "WHO CAN JOIN MY ROOMS: friends and the code, or the code only. Rooms are never public",
];

const details = [
  {
    title: "Friends in one press",
    body: "Signed in, FRIENDS shows who's online, playing a song or in a room. JOIN THEIR ROOM takes one press, and INVITE TO MY ROOM asks a friend into yours.",
  },
  {
    title: "Missing the song? Get it in the room",
    body: "A friend who doesn't have the host's pick gets it while the room waits: a free song from EXPLORE, or the host's imported song with its own audio, from the host's PC. Only share songs you have the rights to share.",
  },
  {
    title: "Band or head to head",
    body: "Play as one BAND, with the band's results at the end, or HEAD TO HEAD, with scores side by side and a winner.",
  },
  {
    title: "The network never touches your timing",
    body: "Each PC judges its own players against its own audio. A friend across the country can't make your notes late.",
  },
  {
    title: "Late, or crashed? Get back in",
    body: "JOIN THE SONG brings you in where the song is. If the game closes while you're in a room, REJOIN is waiting the next time it starts.",
  },
  {
    title: "Your friends' songs",
    body: "SHARE MY SONGS puts your songs folders in your friends' EXPLORE through Riffover's relay. No port forwarding, nothing to set up on their side.",
  },
];

export default function Band() {
  return (
    <section id="band" className="relative isolate scroll-mt-16 overflow-hidden bg-night px-5 py-24 sm:py-32" aria-labelledby="band-title">
      <div
        aria-hidden="true"
        className="absolute inset-0 -z-10 bg-[radial-gradient(50%_40%_at_85%_20%,rgb(77_171_247/0.16),transparent_70%),radial-gradient(40%_35%_at_10%_60%,rgb(61_220_132/0.1),transparent_70%)]"
      />
      <div className="mx-auto max-w-6xl">
        <header className="reveal max-w-3xl">
          <Eyebrow className="text-amber">Local and online multiplayer</Eyebrow>
          <h2 id="band-title" className="mt-5 font-display text-[clamp(3.25rem,9vw,7rem)] uppercase leading-[0.92] text-white">
            Bring <span className="gold">the band.</span>
          </h2>
          <p className="mt-6 max-w-2xl text-lg leading-relaxed text-white/75">
            Up to four players, each on their own highway with their own part, difficulty, score, Surge and crowd meter. Guitar, bass, drums
            and vocals, any mix. Sit together at one PC, or play from four.
          </p>
        </header>

        <div className="mt-16 space-y-20 sm:mt-20 sm:space-y-28">
          <Split
            kicker="On one PC"
            color={lanes.green}
            title="Pass out the controllers."
            body="On part select, another player presses Green or Start on their guitar, or Enter on the keyboard, and their panel opens. The song starts when everyone is ready."
            points={local}
            visual={<PartsScreen />}
            link={{ href: "/docs/getting-started#local-multiplayer", label: "Local multiplayer" }}
          />
          <Split
            flip
            kicker="Online"
            color={lanes.blue}
            title="Four PCs. One band."
            body="Choose PLAY, then PLAY ONLINE, and open a room. Send friends its code or invite link, or invite them from FRIENDS. The host picks the song, everyone picks a part and sees the others', and the host starts the song."
            points={online}
            visual={<RoomScreen />}
            link={{ href: "/docs/getting-started#online-play", label: "Play online" }}
          />
        </div>

        <ul className="reveal mt-20 grid gap-x-10 gap-y-9 border-t border-white/10 pt-10 sm:mt-24 sm:grid-cols-2 lg:grid-cols-3">
          {details.map((d) => (
            <li key={d.title} className="flex gap-3.5">
              <span aria-hidden="true" className="mt-1.5 size-2 shrink-0 rounded-full" style={{ background: lanes.blue }} />
              <div className="min-w-0">
                <h3 className="text-sm font-bold uppercase tracking-[0.12em] text-white">{d.title}</h3>
                <p className="mt-2 text-sm leading-relaxed text-white/65">{d.body}</p>
              </div>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

function Split({
  kicker,
  color,
  title,
  body,
  points,
  visual,
  link,
  flip = false,
}: {
  kicker: string;
  color: string;
  title: string;
  body: string;
  points: string[];
  visual: ReactNode;
  link: { href: string; label: string };
  flip?: boolean;
}) {
  return (
    <article className="reveal grid items-center gap-10 lg:grid-cols-[5fr_6fr] lg:gap-16">
      <div className={`min-w-0 ${flip ? "lg:order-2" : ""}`}>
        <p className="flex items-center gap-2.5 text-xs font-bold uppercase tracking-[0.22em]" style={{ color }}>
          <span aria-hidden="true" className="size-2.5 rounded-full" style={{ background: color, boxShadow: `0 0 12px ${color}` }} />
          {kicker}
        </p>
        <h3 className="mt-4 font-display text-4xl uppercase leading-[0.98] text-balance text-white sm:text-5xl">{title}</h3>
        <p className="mt-5 leading-relaxed text-white/75 sm:text-lg">{body}</p>
        <ul className="mt-6 space-y-2.5 border-t border-white/10 pt-6 text-sm leading-snug text-white/70 sm:text-base">
          {points.map((pt) => (
            <li key={pt} className="flex gap-2.5">
              <span aria-hidden="true" className="mt-1.5 size-1.5 shrink-0 rounded-full sm:mt-2" style={{ background: color }} />
              {pt}
            </li>
          ))}
        </ul>
        <Link
          href={link.href}
          className="mt-8 inline-flex items-center gap-2 font-mono text-[11px] uppercase tracking-[0.24em] text-white/70 transition-colors hover:text-amber"
        >
          {link.label} <span aria-hidden="true">→</span>
        </Link>
      </div>
      <div className={`min-w-0 ${flip ? "lg:order-1" : ""}`}>{visual}</div>
    </article>
  );
}
