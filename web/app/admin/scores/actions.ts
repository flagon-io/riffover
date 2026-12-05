"use server";

import { headers } from "next/headers";
import { revalidatePath } from "next/cache";
import type { ActionResult } from "@/app/settings/actions";
import { rankChart, reviewPlay } from "@/lib/server/scores";
import { getCurrentUser, isActiveAdmin } from "@/lib/server/session";

async function admin() {
  const user = await getCurrentUser(await headers());
  return isActiveAdmin(user) ? user : null;
}

export async function reviewScore(playId: string, action: "approve" | "remove"): Promise<ActionResult> {
  const user = await admin();
  if (!user) return { ok: false, message: "Admins with two-factor only." };
  const done = await reviewPlay(user.id, playId, action);
  revalidatePath("/admin/scores");
  return done ? { ok: true, message: action === "approve" ? "Approved: back on the boards." : "Removed from every board." } : { ok: false, message: "That run is gone." };
}

export async function rankSongChart(fingerprint: string, songRef: string, title: string, artist: string): Promise<ActionResult> {
  const user = await admin();
  if (!user) return { ok: false, message: "Admins with two-factor only." };
  if (!/^(official|community):[\w.-]+$/.test(songRef)) return { ok: false, message: "Not a catalog or Discover song." };
  const done = await rankChart(user.id, fingerprint, songRef, title, artist);
  revalidatePath("/admin/scores");
  return done ? { ok: true, message: "Ranked. Eligible runs joined its board." } : { ok: false, message: "No stored chart with that fingerprint." };
}
