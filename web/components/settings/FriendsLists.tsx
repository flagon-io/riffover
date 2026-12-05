import Link from "next/link";
import type { ActionResult } from "@/app/settings/actions";
import type { Person } from "@/lib/server/profiles";
import ActionButton from "./ActionButton";
import Avatar from "./Avatar";
import { Tag } from "./Section";

const when = (d: Date) => new Date(d).toLocaleDateString("en", { year: "numeric", month: "short", day: "numeric" });

/** People, one row each: picture, name linking to their profile, a friend mark, and an optional action. */
export function PeopleList({ people, verb, unfollow }: { people: Person[]; verb: string; unfollow?: (username: string) => Promise<ActionResult> }) {
  return (
    <ul className="border-t border-white/[0.08]">
      {people.map((p) => (
        <li key={p.username} className="flex flex-col gap-3 border-b border-white/[0.08] py-4 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex min-w-0 items-center gap-3">
            <Avatar url={p.avatarUrl} name={p.displayName} size={40} />
            <div className="min-w-0">
              <p className="flex flex-wrap items-center gap-2">
                <Link href={`/u/${p.username}`} className="truncate font-semibold text-white hover:text-amber">
                  {p.displayName}
                </Link>
                {p.mutual && <Tag tone="amber">Friend</Tag>}
              </p>
              <p className="mt-0.5 text-sm text-white/60">
                {verb} {when(p.since)}
              </p>
            </div>
          </div>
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
