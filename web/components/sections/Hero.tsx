import Stage from "@/components/stage/Stage";
import { Button, GemRow } from "@/components/ui";
import Wordmark from "@/components/Wordmark";

export default function Hero() {
  return (
    <section className="relative -mt-16 h-[100svh] min-h-[640px] overflow-hidden" aria-labelledby="hero-title">
      <Stage variant="hero" />

      {/* Legibility: darken the top behind the wordmark and the bottom into the next section. */}
      <div className="pointer-events-none absolute inset-x-0 top-0 h-48 bg-gradient-to-b from-ink/80 to-transparent" />
      <div className="pointer-events-none absolute inset-x-0 top-[6vh] mx-auto h-[38vh] max-w-5xl bg-[radial-gradient(closest-side,rgb(6_4_10/0.75),transparent)]" />
      <div className="pointer-events-none absolute inset-x-0 bottom-0 h-40 bg-gradient-to-t from-ink to-transparent" />

      <div className="relative z-10 flex h-full flex-col items-center px-3 pt-[14vh] text-center sm:pt-[12vh]">
        <h1 id="hero-title" className="flex flex-col items-center">
          <span className="sr-only">Riffover: play any song, and bring the band</span>
          <span aria-hidden="true" className="logo-in block w-[min(94vw,900px)]">
            <Wordmark svgClassName="drop-shadow-[0_24px_40px_rgb(0_0_0/0.7)]" />
          </span>
          <GemRow className="logo-in mt-4 [animation-delay:250ms] sm:mt-6" size={18} />
        </h1>
        {/* On a panel of its own: notes, lane lines and the crowd move right behind it. */}
        <div className="logo-in mt-5 max-w-2xl cut-sm bg-ink/85 px-5 py-4 [animation-delay:250ms] sm:mt-6 sm:px-8 sm:py-5">
          <span aria-hidden="true" className="block text-balance text-sm font-bold uppercase tracking-[0.2em] text-white sm:text-base sm:tracking-[0.32em]">
            Play any song. Bring the band.
          </span>
          <p className="mt-2.5 text-balance text-base leading-relaxed text-white sm:text-lg">
            If your music app plays it, Riffover can chart it for guitar, bass and drums. Then bring up to three friends, on one PC or online.
          </p>
        </div>

        <div className="mt-auto mb-[13vh] flex w-full max-w-xs flex-col items-stretch gap-3 sm:w-auto sm:max-w-none sm:flex-row sm:items-center">
          <Button href="/download" size="lg">
            Download free
          </Button>
          <Button href="/how-it-works" variant="ghost" size="lg">
            See how it works
          </Button>
        </div>
      </div>

      <a
        href="#statement"
        aria-label="Scroll to learn more"
        className="absolute bottom-6 left-1/2 z-10 grid size-11 -translate-x-1/2 place-items-center cut-sm bg-white text-black transition-transform hover:translate-y-0.5"
      >
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5" aria-hidden="true">
          <path d="m6 9 6 6 6-6" />
        </svg>
      </a>
    </section>
  );
}
