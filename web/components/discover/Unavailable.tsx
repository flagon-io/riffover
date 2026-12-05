/** Nothing could be loaded: say so plainly. The game keeps working without the site. */
export default function Unavailable() {
  return (
    <div role="status" className="border-y border-white/10 py-16 text-center">
      <p className="eyebrow text-amber">Discover · Listings unavailable</p>
      <p className="mt-3 font-display text-4xl text-white uppercase sm:text-5xl">Listings unavailable right now</p>
      <p className="mx-auto mt-4 max-w-xl text-white/65">
        Riffover&apos;s listings can&apos;t be reached at the moment. Try again in a few minutes. In the game, your setlist, downloaded songs, STUDIO and
        your songs folders all keep working without it.
      </p>
    </div>
  );
}
