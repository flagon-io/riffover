import { headers } from "next/headers";
import { redirect } from "next/navigation";
import { connection } from "next/server";
import { getCurrentUser } from "@/lib/server/session";

/** The signed-in user for a settings section, or off to sign-in (the proxy only checks a cookie is there). */
export async function settingsUser(path: string) {
  await connection();
  const user = await getCurrentUser(await headers());
  if (!user) redirect(`/sign-in?next=${encodeURIComponent(path)}`);
  return user;
}
