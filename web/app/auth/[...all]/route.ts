import { getAuth } from "@/lib/server/auth";

/** Better Auth's endpoints (sign-up, sign-in, two-factor, sessions, …), at /auth/*. */
async function handler(request: Request) {
  const auth = await getAuth();
  return auth.handler(request);
}

export { handler as GET, handler as POST };
