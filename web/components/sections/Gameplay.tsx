import Stage from "@/components/stage/Stage";

export default function Gameplay() {
  return (
    <section className="relative h-[88svh] min-h-[560px] overflow-hidden bg-ink" aria-labelledby="gameplay-title">
      <Stage variant="closeup" />
      {/* Phones: the copy sits on top over a top-down fade, with the highway showing below it. Wider: a side fade. */}
      <div className="pointer-events-none absolute inset-0 bg-gradient-to-b from-ink via-ink/85 via-45% to-transparent md:bg-gradient-to-r md:from-ink/90 md:via-ink/30 md:via-50%" />
      <div className="pointer-events-none absolute inset-x-0 top-0 h-32 bg-gradient-to-b from-ink to-transparent" />
      <div className="pointer-events-none absolute inset-x-0 bottom-0 h-32 bg-gradient-to-t from-ink to-transparent" />

      <div className="relative z-10 mx-auto flex h-full max-w-7xl items-start px-5 pt-20 sm:px-8 md:items-center md:pt-0">
        <div className="reveal max-w-md">
          <p className="text-xs font-bold uppercase tracking-[0.22em] text-amber">Every note, charted for you</p>
          <h2 id="gameplay-title" className="mt-4 font-display text-6xl uppercase leading-[0.95] sm:text-7xl">
            Hit it on
            <br />
            the beat.
          </h2>
          <p className="mt-6 text-lg leading-relaxed text-white/75">
            Riffover finds the downbeat, every attack and the shape of the melody, then lays it out across five frets.
            Chords on the big hits, sustains on the long notes, runs where the song runs. Rather keep time? The drum
            part puts the kick, snare, hats and cymbals on four pads and a pedal.
          </p>
          <dl className="mt-8 grid grid-cols-3 gap-4 border-t border-white/15 pt-6">
            {[
              ["2", "Instruments"],
              ["4", "Difficulties"],
              ["1", "Listen to learn"],
            ].map(([n, l]) => (
              <div key={l}>
                <dt className="sr-only">{l}</dt>
                <dd className="font-display text-4xl text-white">{n}</dd>
                <dd className="mt-1 text-xs uppercase tracking-[0.14em] text-white/55">{l}</dd>
              </div>
            ))}
          </dl>
        </div>
      </div>
    </section>
  );
}
