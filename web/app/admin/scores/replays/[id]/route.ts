import { headers } from "next/headers";
import { replayText } from "@/lib/server/scores";
import { getCurrentUser, isActiveAdmin } from "@/lib/server/session";

/** A stored replay as JSON, for reviewers (admins with two-factor). */
export async function GET(_request: Request, { params }: { params: Promise<{ id: string }> }) {
  const user = await getCurrentUser(await headers());
  if (!isActiveAdmin(user)) return new Response("Not found", { status: 404 });
  const { id } = await params;
  if (!/^[\w-]{1,64}$/.test(id)) return new Response("Not found", { status: 404 });
  const text = await replayText(id);
  if (!text) return new Response("Not found", { status: 404 });
  return new Response(text, {
    headers: { "content-type": "application/json; charset=utf-8", "content-disposition": `attachment; filename="replay-${id}.json"`, "cache-control": "no-store" },
  });
}
