import Link from "next/link";
import type { ActionResult } from "@/app/settings/actions";
import type { Person } from "@/lib/server/profiles";
import ActionButton from "./ActionButton";
import Avatar from "./Avatar";
import { Tag } from "./Section";

const when = (d: Date) => new Date(d).toLocaleDateString("en", { year: "numeric", month: "short", day: "numeric" });

const DOING = { menu: "Online", playing: "Playing a song", room: "In an online room" } as const;

/** "Last on 3 hours ago": rounded, never to the second. */
function ago(d: Date, now = Date.now()) {
  const min = Math.max(0, Math.round((now - new Date(d).getTime()) / 60_000));
  if (min < 1) return "just now";
  if (min < 60) return `${min} min ago`;
  const h = Math.round(min / 60);
  if (h < 24) return `${h} hour${h === 1 ? "" : "s"} ago`;
  const days = Math.round(h / 24);
  return days < 14 ? `${days} day${days === 1 ? "" : "s"} ago` : `on ${when(d)}`;
}

/** A friend's status: a green dot and what they're doing while online, else when they were last on. */
function Status({ person }: { person: Person }) {
  const p = person.presence;
  if (!p) return null;
  if (p.online)
    return (
      <span className="inline-flex items-center gap-1.5 text-sm text-emerald-300">
        <span aria-hidden className="size-2 rounded-full bg-emerald-400" />
        {p.activity ? DOING[p.activity] : "Online"}
      </span>
    );
  return <span className="text-sm text-white/60">{p.lastSeenAt ? `Last on ${ago(p.lastSeenAt)}` : "Not on Riffover yet"}</span>;
}

/** People, one row each: picture, name linking to their profile, a friend mark, and an optional action. */
export function PeopleList({
  people,
  verb,
  unfollow,
  followBack,
}: {
  people: Person[];
  verb: string;
  unfollow?: (username: string) => Promise<ActionResult>;
  followBack?: (username: string) => Promise<ActionResult>;
}) {
  return (
    <ul className="border-t border-white/8">
      {people.map((p) => (
        <li key={p.username} className="flex flex-col gap-3 border-b border-white/8 py-4 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex min-w-0 items-center gap-3">
            <Avatar url={p.avatarUrl} name={p.displayName} size={40} />
            <div className="min-w-0">
              <p className="flex flex-wrap items-center gap-2">
                <Link href={`/u/${p.username}`} className="truncate font-semibold text-white hover:text-amber">
                  {p.displayName}
                </Link>
                {p.mutual && <Tag tone="amber">Friend</Tag>}
              </p>
              <p className="mt-0.5 flex flex-wrap items-center gap-x-3 text-sm text-white/60">
                <Status person={p} />
                <span>
                  {verb} {when(p.since)}
                </span>
              </p>
            </div>
          </div>
          {followBack && !p.mutual && (
            <ActionButton action={followBack.bind(null, p.username)} label={`Follow ${p.displayName} back`}>
              Follow back
            </ActionButton>
          )}
          {unfollow && (
            <ActionButton action={unfollow.bind(null, p.username)} label={`Unfollow ${p.displayName}`}>
              Unfollow
            </ActionButton>
          )}
        </li>
      ))}
    </ul>
  );
}
