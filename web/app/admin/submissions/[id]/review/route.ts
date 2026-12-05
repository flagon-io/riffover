import * as z from "zod";
import { issuesToErrors } from "@/lib/marketplace/package";
import { error, json, readJson, requireAdmin } from "@/lib/server/http";
import { review } from "@/lib/server/submissions";

const body = z.object({ action: z.enum(["approve", "reject"]), reason: z.string().max(1000).optional() });

/** POST /admin/submissions/:id/review: approve or reject (with a reason) a pending package. Admins with 2FA only. */
export async function POST(request: Request, { params }: { params: Promise<{ id: string }> }) {
  const guard = await requireAdmin(request);
  if (!guard.ok) return guard.response;
  const read = await readJson(request);
  if (!read.ok) return read.response;
  const parsed = body.safeParse(read.body);
  if (!parsed.success) return error(422, "Pick approve or reject.", { errors: issuesToErrors(parsed.error) });
  const { id } = await params;
  const result = await review(guard.user, id, parsed.data.action, parsed.data.reason);
  if (!result.ok) return error(result.status, result.message, { errors: result.errors });
  return json(result.value);
}
