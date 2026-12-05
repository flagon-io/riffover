"use client";

import { authClient } from "@/lib/auth-client";

const OURS = /^\/avatars\/[0-9a-f]{32}$/;

/** The account button's picture: the signed-in player's avatar, else the person outline. Same 20px box either way. */
export default function NavAvatar() {
  const { data } = authClient.useSession();
  const image = data?.user.image;
  if (image && OURS.test(image))
    // eslint-disable-next-line @next/next/no-img-element -- sized and cached by /avatars
    return <img src={`${image}/48`} alt="" width={22} height={22} className="cut-xs size-[22px] object-cover" />;
  return (
    <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden="true">
      <circle cx="12" cy="8" r="4" />
      <path d="M4 21c0-4.4 3.6-7 8-7s8 2.6 8 7" />
    </svg>
  );
}
