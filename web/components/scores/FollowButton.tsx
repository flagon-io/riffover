"use client";

import { useState, useTransition } from "react";
import { setFollowing } from "@/app/u/actions";

/** Follow / Unfollow on a profile. Following someone who follows you back makes you friends. */
export default function FollowButton({ username, following: initial, followsYou }: { username: string; following: boolean; followsYou: boolean }) {
  const [following, setState] = useState(initial);
  const [message, setMessage] = useState("");
  const [pending, start] = useTransition();
  return (
    <div className="flex flex-wrap items-center gap-3">
      <button
        type="button"
        disabled={pending}
        aria-pressed={following}
        onClick={() =>
          start(async () => {
            const r = await setFollowing(username, !following);
            setMessage(r.message);
            if (r.ok) setState(!following);
          })
        }
        className={
          following
            ? "cut inline-flex h-10 min-w-32 items-center justify-center border border-white/25 px-5 font-mono text-[12px] font-semibold uppercase tracking-[0.2em] text-white hover:border-lane-red/70 hover:text-lane-red disabled:opacity-50"
            : "cut cut-chip inline-flex h-10 min-w-32 items-center justify-center bg-amber px-5 font-mono text-[12px] font-semibold uppercase tracking-[0.2em] text-ink hover:bg-amber-hot disabled:opacity-50"
        }
      >
        {pending ? "…" : following ? "Following" : followsYou ? "Follow back" : "Follow"}
      </button>
      <span role="status" className="text-sm text-white/60">
        {message || (followsYou && !following ? "Follows you" : following && followsYou ? "Friends" : "")}
      </span>
    </div>
  );
}
