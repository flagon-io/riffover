"use server";

import { headers } from "next/headers";
import { revalidatePath } from "next/cache";
import { getAuth } from "@/lib/server/auth";
import { setUseGravatar } from "@/lib/server/avatars";
import { revokeBrowserSession } from "@/lib/server/browser-sessions";
import { revokeAllDeviceSessions, revokeDeviceSession } from "@/lib/server/devices";
import { changeUsername, followUser, unfollowUser, updateProfile } from "@/lib/server/profiles";
import { hit } from "@/lib/server/rate-limit";
import { getCurrentUser } from "@/lib/server/session";
import { replaceShareCode, sharePatchSchema, updateShare } from "@/lib/server/shares";
import { deleteSonglist as deleteList, removeSong, renameSonglist as renameList } from "@/lib/server/songlists";

/**
 * Server actions behind /settings. Each checks the session itself (an action is a public endpoint) and
 * answers a short message for the page to show.
 */

export type ActionResult = { ok: true; message: string } | { ok: false; message: string; errors?: Record<string, string> };

async function me() {
  return getCurrentUser(await headers());
}

const signedOut: ActionResult = { ok: false, message: "Your session ended. Sign in again." };

export async function saveProfile(input: { bio: string; mainInstrument: string; profilePublic: boolean }): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const errors = await updateProfile(user.id, {
    bio: String(input.bio ?? ""),
    mainInstrument: String(input.mainInstrument ?? ""),
    profilePublic: input.profilePublic === true,
  });
  if (errors) return { ok: false, message: "Some fields need fixing.", errors };
  revalidatePath("/settings", "layout");
  return { ok: true, message: input.profilePublic ? "Profile saved." : "Profile saved. It's private, so only your name shows." };
}

/** "Use my Gravatar": on looks it up now (from our server), off stops showing it. */
export async function saveUseGravatar(on: boolean): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const image = await setUseGravatar(user.id, on === true);
  revalidatePath("/settings", "layout");
  if (!on) return { ok: true, message: "Your Gravatar won't be used." };
  return { ok: true, message: image ? "Saved." : "Saved. No Gravatar was found for your email, so your letter shows." };
}

export async function saveUsername(username: string): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const problem = await changeUsername(user.id, String(username ?? ""));
  if (problem) return { ok: false, message: problem };
  revalidatePath("/settings", "layout");
  return { ok: true, message: "Username changed. Your old profile address points to the new one for 90 days." };
}

export async function signOutDevice(id: string): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const done = await revokeDeviceSession(user.id, String(id));
  revalidatePath("/settings/devices");
  return done ? { ok: true, message: "Signed out. The game there needs you to sign in again before it uploads scores." } : { ok: false, message: "That device was already signed out." };
}

export async function signOutBrowser(id: string): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const auth = await getAuth();
  const current = await auth.api.getSession({ headers: await headers() });
  if (current?.session.id === id) return { ok: false, message: "That's this browser. Use Sign out instead." };
  const done = await revokeBrowserSession(user.id, String(id));
  revalidatePath("/settings/devices");
  return done ? { ok: true, message: "Signed out of that browser." } : { ok: false, message: "That browser was already signed out." };
}

/** Every game install and every other browser. This browser stays signed in. */
export async function signOutEverywhereElse(): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  await revokeAllDeviceSessions(user.id, "signed-out-remotely");
  const auth = await getAuth();
  await auth.api.revokeOtherSessions({ headers: await headers() });
  revalidatePath("/settings/devices");
  return { ok: true, message: "Signed out everywhere else. This browser is still signed in." };
}

export async function unfollow(username: string): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  await unfollowUser(user.id, String(username));
  revalidatePath("/settings/friends");
  return { ok: true, message: `Unfollowed ${username}.` };
}

export async function followBack(username: string): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const r = await followUser(user.id, String(username));
  if (!r.ok) return { ok: false, message: r.message ?? "Couldn't follow." };
  revalidatePath("/settings/friends");
  return { ok: true, message: `Following ${username}. You're friends now.` };
}

/* Songlists: each edit is a new write (the server's time, a new rev), so the game picks it up on its next sync. */

export async function renameSonglist(id: string, name: string): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const r = await renameList(user.id, String(id), String(name ?? ""));
  revalidatePath("/settings/songlists");
  return r.ok ? { ok: true, message: "Renamed." } : r;
}

export async function deleteSonglist(id: string): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const r = await deleteList(user.id, String(id));
  revalidatePath("/settings/songlists");
  return r.ok ? { ok: true, message: "Deleted. The game removes it the next time it syncs." } : r;
}

export async function removeFromSonglist(listId: string, key: string): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const r = await removeSong(user.id, String(listId), String(key));
  revalidatePath("/settings/songlists");
  return r.ok ? { ok: true, message: "Removed." } : r;
}

/* Sharing: the same rules as PATCH /me/share and POST /me/share/code, which the game uses. */

export async function saveShare(input: { name?: string; followers?: boolean }): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  const parsed = sharePatchSchema.safeParse(input);
  if (!parsed.success) {
    const errors: Record<string, string> = {};
    for (const issue of parsed.error.issues) errors[String(issue.path[0] ?? "name")] ??= issue.message;
    return { ok: false, message: Object.values(errors)[0] ?? "Something needs fixing.", errors };
  }
  await updateShare(user.id, parsed.data);
  revalidatePath("/settings/sharing");
  if (parsed.data.followers === undefined) return { ok: true, message: "Name saved." };
  return { ok: true, message: parsed.data.followers ? "People who follow you see your songs." : "Only people with your code see your songs." };
}

export async function newShareCode(): Promise<ActionResult> {
  const user = await me();
  if (!user) return signedOut;
  // Shares its limit with POST /me/share/code.
  const limit = await hit(`api:share-code:${user.id}`, 10, 60 * 60);
  if (!limit.ok) return { ok: false, message: `Too many new codes. Try again in ${Math.ceil(limit.retryAfterSec / 60)} minutes.` };
  await replaceShareCode(user.id);
  revalidatePath("/settings/sharing");
  return { ok: true, message: "New code ready. The old one no longer works." };
}
