import { error, json, limit, requireUser } from "@/lib/server/http";
import { finalizeUpload } from "@/lib/server/submissions";

/**
 * POST /uploads/:id/finalize: after the browser has uploaded every file, the server reads each one back,
 * checks it and records its sha256. On success the package waits for review; on failure it's deleted.
 */
export async function POST(request: Request, { params }: { params: Promise<{ id: string }> }) {
  const guard = await requireUser(request);
  if (!guard.ok) return guard.response;
  const limited = await limit(`upload:finalize:${guard.user.id}`, 20, 60 * 60);
  if (limited) return limited;
  const { id } = await params;
  const result = await finalizeUpload(guard.user, id);
  if (!result.ok) return error(result.status, result.message, { errors: result.errors });
  return json(result.value);
}

/** Reading up to ~90 MB back from storage and hashing it takes a moment. */
export const maxDuration = 60;
