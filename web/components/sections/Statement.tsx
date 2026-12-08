import { Button } from "@/components/ui";
import { worksWith } from "@/lib/content";
import { lanes } from "@/lib/site";

/*
 * The home page's promise, right under the hero: what makes Riffover more than another rhythm game, as four pillars
 * (your music, your band, your charts, yours to keep). Each links down to the section that shows it.
 */
const pillars = [
  {
    href: "#your-music",
    color: lanes.green,
    label: "Your music",
    title: "Play the songs you love",
    body: "If your music app plays it, Riffover can chart it in one listen. No setlist someone else picked.",
  },
  {
    href: "#band",
    color: lanes.blue,
    label: "Your band",
    title: "Four players, one PC or four",
    body: "Pass out controllers on the couch, or open a room and send the code to friends on their own PCs.",
  },
  {
    href: "#make",
    color: "#ff2e88",
    label: "Your charts",
    title: "Make charts, not just play them",
    body: "RECORD a chart by playing along, fix any note in the editor, and PUBLISH it to EXPLORE.",
  },
  {
    href: "#yours",
    color: lanes.orange,
    label: "Yours to keep",
    title: "Accounts optional, no online check",
    body: "Plays offline, keeps working if our servers go away, and your files stay on your PC.",
  },
];

export function Statement() {
  const facts = ["Free", "Open source", "Up to 4 players", "Online with friends", "Plays offline", "Windows, macOS & Linux"];
  return (
    <section id="statement" className="bg-ink px-5 pt-20 pb-24 sm:pt-24" aria-labelledby="statement-title">
      <div className="reveal mx-auto max-w-3xl text-center">
        <p className="text-xs font-bold uppercase tracking-[0.22em] text-amber">Why Riffover</p>
        <h2 id="statement-title" className="mt-4 text-3xl font-bold uppercase leading-[1.08] tracking-tight sm:text-5xl">
          Your songs.
          <br />
          Your band.
          <br />
          <span className="gold inline-block text-balance">Your charts.</span>
        </h2>
        <p className="mx-auto mt-8 max-w-2xl text-base leading-relaxed text-white/75 sm:text-lg">
          Riffover is a rhythm game built around <strong className="text-white">the music you already listen to</strong> and{" "}
          <strong className="text-white">the people you play it with</strong>. Chart a song from your music app, play it on a keyboard, a
          guitar controller or a drum kit, and call in friends, in the same room or on their own PCs.
        </p>
      </div>
      <ul className="reveal mx-auto mt-14 grid max-w-6xl gap-px overflow-hidden border border-white/10 bg-white/10 sm:grid-cols-2 lg:grid-cols-4">
        {pillars.map((p) => (
          <li key={p.label} className="bg-ink">
            <a href={p.href} className="group flex h-full flex-col gap-3 p-6 transition-colors hover:bg-white/4 sm:p-7">
              <span className="flex items-center gap-2.5 text-xs font-bold uppercase tracking-[0.22em]" style={{ color: p.color }}>
                <span aria-hidden="true" className="size-2.5 rounded-full" style={{ background: p.color, boxShadow: `0 0 12px ${p.color}` }} />
                {p.label}
              </span>
              <span className="font-display text-3xl uppercase leading-[1.02] text-balance text-white">{p.title}</span>
              <span className="text-sm leading-relaxed text-white/70">{p.body}</span>
              <span aria-hidden="true" className="mt-auto pt-2 font-mono text-[11px] uppercase tracking-[0.24em] text-white/50 transition-colors group-hover:text-amber">
                See it ↓
              </span>
            </a>
          </li>
        ))}
      </ul>
      <div className="reveal mx-auto max-w-3xl text-center">
        {/* Each fact stays whole and keeps its dot, so a narrow screen breaks between facts, never mid-fact or before a dot. */}
        <p className="mt-12 text-sm font-bold uppercase tracking-[0.2em] text-balance text-white">
          {facts.map((f, i) => (
            <span key={f}>
              <span className="whitespace-nowrap">
                {f}
                {i < facts.length - 1 && " ·"}
              </span>{" "}
            </span>
          ))}
        </p>
        <Button href="/download" className="mt-6">
          Download free
        </Button>
      </div>
    </section>
  );
}

const icons: Record<(typeof worksWith)[number]["icon"], React.ReactNode> = {
  disc: (
    <>
      <circle cx="24" cy="24" r="17" />
      <circle cx="24" cy="24" r="5" />
      <path d="M24 11a13 13 0 0 1 13 13" opacity=".5" />
    </>
  ),
  window: (
    <>
      <rect x="8" y="10" width="32" height="26" rx="2.5" />
      <path d="M8 17h32M14 40h20" />
    </>
  ),
  guitar: (
    <>
      <path d="M30 18 40 8M37 5l6 6" />
      <path d="M28 20c-3-3-8-2-9 2-1 3-4 3-7 4-5 2-5 9-1 13s11 4 13-1c1-3 1-6 4-7 4-1 5-6 2-9" />
      <circle cx="20" cy="30" r="2.5" />
    </>
  ),
  keys: (
    <>
      <rect x="5" y="14" width="38" height="20" rx="3" />
      <path d="M11 21h3M17 21h3M23 21h3M29 21h3M35 21h2M13 27h22" />
    </>
  ),
};

export function WorksWith() {
  return (
    <section className="bg-paper px-5 py-20 text-neutral-950 sm:py-24">
      <div className="reveal mx-auto max-w-5xl text-center">
        <p className="text-xs font-bold uppercase tracking-[0.22em] text-neutral-600">Works with</p>
        <h2 className="mt-3 text-3xl font-bold uppercase tracking-tight sm:text-4xl">What you already have</h2>
      </div>
      <ul className="reveal mx-auto mt-12 grid max-w-5xl grid-cols-2 border border-amber/70 md:grid-cols-4">
        {worksWith.map((w) => (
          <li
            key={w.label}
            className="group flex aspect-square flex-col items-center justify-center gap-2.5 overflow-hidden border border-amber/40 bg-neutral-950 p-3 text-center sm:gap-4 sm:p-5 text-white transition-colors hover:bg-black"
          >
            <svg
              viewBox="0 0 48 48"
              className="size-9 shrink-0 text-white transition-transform duration-300 group-hover:scale-110 sm:size-14"
              fill="none"
              stroke="currentColor"
              strokeWidth="2.2"
              strokeLinecap="round"
              strokeLinejoin="round"
              aria-hidden="true"
            >
              {icons[w.icon]}
            </svg>
            <div>
              <p className="text-xs leading-tight font-bold uppercase tracking-wide text-balance sm:text-base">{w.label}</p>
              <p className="mt-1 text-[11px] leading-snug text-white/55 sm:text-xs">{w.sub}</p>
            </div>
          </li>
        ))}
      </ul>
    </section>
  );
}
