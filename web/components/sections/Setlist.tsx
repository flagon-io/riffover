import type { CSSProperties } from "react";

/** Deterministic pseudo-random, so every render (server and client) draws the same wall. */
function rng(seed: number) {
  return () => ((seed = (seed * 16807) % 2147483647) - 1) / 2147483646;
}

const palettes = [
  ["#ff2e88", "#2b0b3d", "#ffb22e"],
  ["#4dabf7", "#0b1a33", "#e8f4ff"],
  ["#3ddc84", "#08261a", "#d8ffe9"],
  ["#ff922b", "#2d1203", "#ffe1c2"],
  ["#8b5cf6", "#140a2e", "#ff8fc7"],
  ["#ffd43b", "#1f1a05", "#ff4d5e"],
  ["#f2f0ec", "#111111", "#ff4d5e"],
  ["#ff4d5e", "#1a0508", "#ffd43b"],
];

function cover(r: () => number): CSSProperties {
  const [a, b, c] = palettes[Math.floor(r() * palettes.length)];
  const x = Math.round(r() * 100);
  const y = Math.round(r() * 100);
  const style = Math.floor(r() * 5);
  switch (style) {
    case 0:
      return { background: `radial-gradient(circle at ${x}% ${y}%, ${a} 0 18%, ${b} 19% 100%)` };
    case 1:
      return { background: `repeating-linear-gradient(${Math.round(r() * 180)}deg, ${a} 0 10px, ${b} 10px 22px)` };
    case 2:
      return { background: `linear-gradient(${Math.round(r() * 360)}deg, ${a}, ${b} 60%, ${c})` };
    case 3:
      return {
        background: `radial-gradient(circle at 50% 50%, ${c} 0 6%, ${b} 6.5% 30%, ${a} 30.5% 34%, ${b} 34.5% 100%)`,
      };
    default:
      return {
        background: `conic-gradient(from ${Math.round(r() * 360)}deg at ${x}% ${y}%, ${a}, ${b}, ${c}, ${a})`,
      };
  }
}

const COLUMNS = 8;
const PER_COLUMN = 7;

const wall = Array.from({ length: COLUMNS }, (_, ci) => {
  const r = rng(101 + ci * 977);
  return Array.from({ length: PER_COLUMN }, () => cover(r));
});

export default function Setlist() {
  return (
    <section id="your-music" className="relative isolate scroll-mt-16 overflow-hidden bg-ink py-36 sm:py-48" aria-labelledby="setlist-title">
      <div
        className="absolute inset-0 -z-10 flex -rotate-6 scale-125 justify-center gap-4 opacity-55"
        aria-hidden="true"
      >
        {wall.map((col, ci) => (
          <div key={ci} className={`w-36 shrink-0 sm:w-44 ${ci < 2 || ci >= COLUMNS - 2 ? "max-sm:hidden" : ""}`}>
            <div className={`flex flex-col gap-4 ${ci % 2 ? "animate-marquee-down" : "animate-marquee-up"}`}>
              {[...col, ...col].map((s, i) => (
                <div key={i} className="aspect-square cut-sm shadow-2xl ring-1 ring-white/10" style={s} />
              ))}
            </div>
          </div>
        ))}
      </div>
      <div className="absolute inset-0 -z-10 bg-[radial-gradient(70%_60%_at_50%_50%,rgb(6_4_10/0.55),rgb(6_4_10/0.97))]" />

      <div className="reveal mx-auto max-w-5xl px-5 text-center">
        <p className="text-xs font-bold uppercase tracking-[0.22em] text-amber">Bring your own music</p>
        <h2
          id="setlist-title"
          className="mt-5 font-display text-[clamp(3.5rem,11vw,9.5rem)] uppercase leading-[0.95] text-white"
        >
          Your library
          <br />
          <span className="gold">is the setlist</span>
        </h2>
        <p className="mx-auto mt-8 max-w-xl text-lg text-white/75">
          Deep cuts, new releases, that one song you&apos;ve had on repeat since 2009. If your music app can play it, Riffover
          can chart it. Play a song, open STUDIO and choose AUTO CHART: one listen later it&apos;s in your setlist, and PLAY IT
          plays along with your music app.
        </p>
        <p className="mx-auto mt-6 max-w-xl text-sm leading-relaxed text-white/75">
          No music app needed for the free songs in EXPLORE or the song folders you already have. Following your music app works on
          Windows today, and it&apos;s coming soon to macOS and Linux.
        </p>
      </div>
    </section>
  );
}
