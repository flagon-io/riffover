import { headers } from "next/headers";
import { redirect } from "next/navigation";
import { connection } from "next/server";
import type { ReactNode } from "react";
import { safeNext } from "@/lib/safe-next";
import { getCurrentUser } from "@/lib/server/session";

/**
 * Sign-in and sign-up are for signed-out visitors. Signed in, you go where `next`
 * points (or Settings) instead of seeing a form that would sign you in again or make a second account.
 */
export async function SignedOutOnly({ searchParams, children }: { searchParams: Promise<{ next?: string | string[] }>; children: ReactNode }) {
  await connection();
  if (await getCurrentUser(await headers())) {
    const next = (await searchParams).next;
    redirect(safeNext(typeof next === "string" ? next : null));
  }
  return children;
}
