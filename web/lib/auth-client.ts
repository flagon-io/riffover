"use client";

import { inferAdditionalFields, twoFactorClient, usernameClient } from "better-auth/client/plugins";
import { createAuthClient } from "better-auth/react";

/** The browser side of Better Auth, talking to /auth/* on this site. */
export const authClient = createAuthClient({
  basePath: "/auth",
  plugins: [
    // The extra user fields the server accepts as input (lib/server/auth.ts).
    inferAdditionalFields({ user: { country: { type: "string", required: false }, marketingOptIn: { type: "boolean", required: false } } }),
    usernameClient(),
    twoFactorClient({
      onTwoFactorRedirect() {
        const next = new URLSearchParams(window.location.search).get("next");
        // Outside React, so no router here; a full load also drops the half-finished sign-in form.
        // eslint-disable-next-line @next/next/no-location-assign-relative-destination
        window.location.href = `/sign-in/two-factor${next ? `?next=${encodeURIComponent(next)}` : ""}`;
      },
    }),
  ],
});

/** A readable message from a Better Auth error. */
export function authError(error: { message?: string; code?: string; status?: number } | null | undefined, fallback = "Something went wrong. Try again.") {
  if (!error) return fallback;
  if (error.status === 429) return "Too many tries. Wait a minute and try again.";
  return error.message || fallback;
}

/** Only follow `next` to a page on this site. */
export function safeNext(next: string | null | undefined, fallback = "/settings") {
  return next && next.startsWith("/") && !next.startsWith("//") && !next.startsWith("/\\") ? next : fallback;
}
