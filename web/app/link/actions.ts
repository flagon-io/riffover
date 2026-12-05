"use server";

import { headers } from "next/headers";
import { decide, findPending } from "@/lib/server/devices";
import { hit } from "@/lib/server/rate-limit";
import { getCurrentUser } from "@/lib/server/session";

export type LinkResult = { ok: true; approved: boolean; device: string } | { ok: false; message: string };

/** Approve or turn down a device's code. Signed in only; a few tries a minute, so codes can't be guessed. */
export async function answerDevice(code: string, approve: boolean): Promise<LinkResult> {
  const user = await getCurrentUser(await headers());
  if (!user) return { ok: false, message: "Your session ended. Sign in again." };
  const limited = await hit(`link:${user.id}`, 20, 10 * 60);
  if (!limited.ok) return { ok: false, message: `Too many tries. Wait ${limited.retryAfterSec} seconds.` };
  const pending = await findPending(code);
  if (!pending) return { ok: false, message: "That code has expired or was already used. Start signing in again in the game." };
  if (!(await decide(user.id, code, approve))) return { ok: false, message: "That code has expired or was already used. Start signing in again in the game." };
  return { ok: true, approved: approve, device: pending.deviceName };
}
