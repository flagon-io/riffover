import { Button } from "@/components/ui";
import { worksWith } from "@/lib/content";
import { payWhatYouWant } from "@/lib/server/price";

export function Statement() {
  const facts = ["Open source", payWhatYouWant() ? "Pay what you want" : "Free", "On Windows now, more to come", "Pre-alpha"];
  return (
    <section id="statement" className="bg-ink px-5 pt-20 pb-24 text-center sm:pt-24">
      <div className="reveal mx-auto max-w-3xl">
        <h2 className="text-3xl font-bold uppercase leading-[1.08] tracking-tight sm:text-5xl">
          Pick any song.
          <br />
          Learn it in one listen.
          <br />
          <span className="gold inline-block text-balance">Play it like a headliner.</span>
        </h2>
        <p className="mx-auto mt-8 max-w-2xl text-base leading-relaxed text-white/75 sm:text-lg">
          Riffover is a rhythm game that rides on top of{" "}
          <strong className="text-white">the music app you already use</strong>. No song packs, no licensing waits:{" "}
          <strong className="text-white">if your music app plays it, you can play it</strong>, on{" "}
          <strong className="text-white">guitar or drums</strong>, on your keyboard or a guitar controller, across{" "}
          <strong className="text-white">four difficulties</strong>.
        </p>
        {/* Each fact stays whole and keeps its dot, so a narrow screen breaks between facts, never mid-fact or before a dot. */}
        <p className="mt-8 text-sm font-bold uppercase tracking-[0.2em] text-balance text-white">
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
          Get Riffover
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
