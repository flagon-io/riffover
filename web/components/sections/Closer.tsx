import type { CSSProperties } from "react";
import { Button, GemRow } from "@/components/ui";
import { laneColors } from "@/lib/site";

export default function Closer() {
  return (
    <section className="relative isolate overflow-hidden bg-ink px-5 pt-32 pb-0 text-center sm:pt-40">
      {/* Five lane-colored beams sweeping up from below the crowd. */}
      <div className="absolute inset-x-0 bottom-0 -z-10 h-full" aria-hidden="true">
        {laneColors.map((c, i) => (
          <span
            key={c}
            className="beam absolute bottom-0 block h-[130%] w-40 origin-bottom opacity-40 mix-blend-screen blur-xl"
            style={
              {
                left: `${12 + i * 19}%`,
                marginLeft: "-5rem",
                background: `linear-gradient(to top, ${c}, transparent 75%)`,
                clipPath: "polygon(42% 100%, 58% 100%, 100% 0, 0 0)",
                "--from": `${-14 + i * 7}deg`,
                "--to": `${14 - i * 7}deg`,
                animation: `beam ${7 + i}s ease-in-out infinite`,
              } as CSSProperties
            }
          />
        ))}
      </div>

      <div className="reveal mx-auto max-w-5xl">
        <GemRow size={16} />
        <h2 className="mt-8 font-display text-[2.5rem] uppercase leading-[0.95] min-[400px]:text-[clamp(3rem,9vw,8rem)]">
          Your next show
          <br />
          starts with your
          <br />
          <span className="gold">next song.</span>
        </h2>
        <div className="mt-10 flex flex-col items-center justify-center gap-3 sm:flex-row">
          <Button href="/download" size="lg">
            Download free
          </Button>
        </div>
      </div>

      <Crowd />
    </section>
  );
}

/** A silhouette crowd strip, seeded so it never repeats visibly but renders the same everywhere. It bleeds through the section's side padding to both edges. */
const people = (() => {
  let seed = 9;
  const rand = () => ((seed = (seed * 16807) % 2147483647) - 1) / 2147483646;
  return Array.from({ length: 72 }, (_, i) => ({
    x: -80 + i * 25 + rand() * 10,
    h: 70 + rand() * 40,
    up: rand() < 0.28,
    side: rand() < 0.5 ? -1 : 1,
  }));
})();

function Crowd() {
  return (
    <svg
      viewBox="0 0 1600 160"
      preserveAspectRatio="xMidYMax slice"
      className="relative -mx-5 mt-24 block h-40 w-[calc(100%+2.5rem)] max-w-none text-black sm:h-52"
      aria-hidden="true"
    >
      <rect x="-400" y="132" width="2400" height="40" fill="currentColor" />
      {people.map((p, i) => (
        <g key={i} fill="currentColor" transform={`translate(${p.x} ${160 - p.h})`}>
          <circle cx="0" cy="14" r="12" />
          <rect x="-17" y="28" width="34" height={p.h} rx="16" />
          {p.up && (
            <path
              d={`M${p.side * 10} 34 L${p.side * 26} -26`}
              stroke="currentColor"
              strokeWidth="9"
              strokeLinecap="round"
            />
          )}
        </g>
      ))}
    </svg>
  );
}
