import { laneColors } from "@/lib/site";

const OURS = /^\/avatars\/[0-9a-f]{32}$/;

/** The stored size to load for a box this big (2x for sharp screens). */
const sizeFor = (px: number) => (px * 2 <= 48 ? 48 : px * 2 <= 128 ? 128 : 512);

/** One of the fret colors, always the same for a name. */
export function avatarTint(name: string) {
  let h = 0;
  for (const ch of name.toLowerCase()) h = (h * 31 + ch.charCodeAt(0)) >>> 0;
  return laneColors[h % laneColors.length];
}

/**
 * A player's picture: their avatar ("/avatars/<id>", from an upload or their Gravatar, served by us), or
 * their first letter on a square in one of the fret colors, the same color every time. Anything else in
 * `url` (an old address, something set from outside) is ignored: we only show images we've re-encoded.
 */
export default function Avatar({ url, name, size = 40 }: { url: string | null; name: string; size?: number }) {
  if (url && OURS.test(url))
    // eslint-disable-next-line @next/next/no-img-element -- already sized and cached by /avatars
    return <img src={`${url}/${sizeFor(size)}`} alt="" width={size} height={size} className="cut-sm shrink-0 bg-white/10 object-cover" style={{ width: size, height: size }} />;
  const color = avatarTint(name);
  return (
    <span
      aria-hidden="true"
      className="cut-sm flex shrink-0 items-center justify-center font-display uppercase"
      style={{ width: size, height: size, fontSize: size * 0.5, color, backgroundColor: `color-mix(in srgb, ${color} 16%, transparent)` }}
    >
      {name.slice(0, 1)}
    </span>
  );
}
