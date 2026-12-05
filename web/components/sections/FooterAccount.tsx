"use client";

import Link from "next/link";
import { authClient } from "@/lib/auth-client";

const className = "inline-block py-1.5 text-white/70 transition-colors hover:text-white md:py-1";

/**
 * The footer's Account links. The footer is part of the static shell, so the session is read in the
 * browser: signed out (and while it loads) it offers sign-in and sign-up; signed in, your profile and
 * settings. Two links either way, so nothing shifts when the session arrives.
 */
export default function FooterAccount() {
  const { data } = authClient.useSession();
  const username = (data?.user as { username?: string | null } | undefined)?.username;
  const links = data
    ? [
        { href: username ? `/u/${username}` : "/settings/profile", label: "Your profile" },
        { href: "/settings", label: "Settings" },
      ]
    : [
        { href: "/sign-in", label: "Sign in" },
        { href: "/sign-up", label: "Create account" },
      ];
  return links.map((l) => (
    <li key={l.label}>
      <Link href={l.href} className={className}>
        {l.label}
      </Link>
    </li>
  ));
}
