"use server";

import { headers } from "next/headers";
import { revalidatePath } from "next/cache";
import { reportAvatar } from "@/lib/server/avatars";
import { hit } from "@/lib/server/rate-limit";
import { followUser, unfollowUser } from "@/lib/server/profiles";
import { reportPlay } from "@/lib/server/scores";
import { getCurrentUser } from "@/lib/server/session";

export type Answer = { ok: boolean; message: string };

const signedOut: Answer = { ok: false, message: "Sign in first." };

export async function setFollowing(username: string, follow: boolean): Promise<Answer> {
  const user = await getCurrentUser(await headers());
  if (!user) return signedOut;
  const limited = await hit(`follow:${user.id}`, 60, 60);
  if (!limited.ok) return { ok: false, message: `Slow down: try again in ${limited.retryAfterSec} seconds.` };
  if (follow) {
    const r = await followUser(user.id, username);
    if (!r.ok) return { ok: false, message: r.message ?? "Couldn't follow." };
    revalidatePath(`/u/${username.toLowerCase()}`);
    return { ok: true, message: r.mutual ? "Following. You're friends now." : "Following." };
  }
  await unfollowUser(user.id, username);
  revalidatePath(`/u/${username.toLowerCase()}`);
  return { ok: true, message: "Unfollowed." };
}

export async function report(playId: string, reason: string): Promise<Answer> {
  const user = await getCurrentUser(await headers());
  if (!user) return signedOut;
  const limited = await hit(`report:${user.id}`, 10, 60 * 60);
  if (!limited.ok) return { ok: false, message: `Too many reports. Try again in ${limited.retryAfterSec} seconds.` };
  return reportPlay(user.id, playId, String(reason ?? ""));
}

export async function reportAvatarOf(username: string, reason: string): Promise<Answer> {
  const user = await getCurrentUser(await headers());
  if (!user) return signedOut;
  const limited = await hit(`report:${user.id}`, 10, 60 * 60);
  if (!limited.ok) return { ok: false, message: `Too many reports. Try again in ${limited.retryAfterSec} seconds.` };
  return reportAvatar(user.id, String(username ?? ""), String(reason ?? ""));
}
