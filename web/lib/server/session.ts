import { getAuth } from "./auth";

/** The signed-in user, as the rest of the server sees it: only what pages and checks need. */
export type CurrentUser = {
  id: string;
  email: string;
  emailVerified: boolean;
  username: string;
  displayUsername: string;
  role: "user" | "admin";
  twoFactorEnabled: boolean;
  country: string | null;
  marketingOptIn: boolean;
};

/** Reads the session cookie from request headers. Null when nobody is signed in. */
export async function getCurrentUser(headers: Headers): Promise<CurrentUser | null> {
  const auth = await getAuth();
  const result = await auth.api.getSession({ headers });
  if (!result) return null;
  const u = result.user as typeof result.user & {
    username?: string | null;
    displayUsername?: string | null;
    role?: string | null;
    twoFactorEnabled?: boolean | null;
    country?: string | null;
    marketingOptIn?: boolean | null;
  };
  return {
    id: u.id,
    email: u.email,
    emailVerified: !!u.emailVerified,
    username: u.username ?? u.name,
    displayUsername: u.displayUsername ?? u.username ?? u.name,
    role: u.role === "admin" ? "admin" : "user",
    twoFactorEnabled: !!u.twoFactorEnabled,
    country: u.country ?? null,
    marketingOptIn: !!u.marketingOptIn,
  };
}

/** Admin pages and actions need the admin role and two-factor auth turned on. */
export function isActiveAdmin(user: CurrentUser | null): user is CurrentUser {
  return !!user && user.role === "admin" && user.twoFactorEnabled;
}
