/** A player's picture, or their first letter on a square when they haven't set one. */
export default function Avatar({ url, name, size = 40 }: { url: string | null; name: string; size?: number }) {
  if (url)
    // eslint-disable-next-line @next/next/no-img-element -- any https address the player chose; not ours to optimize
    return <img src={url} alt="" width={size} height={size} className="shrink-0 bg-white/10 object-cover" style={{ width: size, height: size }} referrerPolicy="no-referrer" />;
  return (
    <span aria-hidden="true" className="flex shrink-0 items-center justify-center bg-amber/15 font-display text-amber uppercase" style={{ width: size, height: size, fontSize: size * 0.5 }}>
      {name.slice(0, 1)}
    </span>
  );
}
