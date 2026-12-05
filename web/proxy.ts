import { getSessionCookie } from "better-auth/cookies";
import { type NextRequest, NextResponse } from "next/server";

/**
 * Pages that need an account send signed-out visitors to sign-in here, before anything renders: no
 * loading skeleton for a page they're about to leave. It only checks that a session cookie is there
 * (the pages still check the session itself and redirect if it's expired or revoked). Add a gated
 * area to the matcher below and it gets this for free.
 */
export function proxy(request: NextRequest) {
  if (getSessionCookie(request, { cookiePrefix: "riffover" })) return NextResponse.next();
  const { pathname, search } = request.nextUrl;
  const signIn = new URL("/sign-in", request.url);
  signIn.searchParams.set("next", `${pathname}${search}`);
  return NextResponse.redirect(signIn);
}

export const config = {
  // Account-only areas. Not /discover/upload: signed out, it still shows the sharing rules.
  matcher: ["/account/:path*", "/settings/:path*", "/admin/:path*"],
};
