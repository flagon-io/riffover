import { getSessionCookie } from "better-auth/cookies";
import { getAuth } from "@/lib/server/auth";

/** Better Auth's endpoints (sign-up, sign-in, two-factor, sessions, …), at /auth/*. */
async function handler(request: Request) {
  // Every page asks who's signed in (the header, the footer). Without a session cookie that's nobody, so answer as
  // Better Auth would without its rate limiter waking the database, which only sleeps when it's left alone.
  if (request.method === "GET" && new URL(request.url).pathname === "/auth/get-session" && !getSessionCookie(request, { cookiePrefix: "riffover" }))
    return Response.json(null, { headers: { "cache-control": "no-store" } });
  const auth = await getAuth();
  return auth.handler(request);
}

export { handler as GET, handler as POST };
