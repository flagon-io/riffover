import { error, json, limit, readJson, requireUser } from "@/lib/server/http";
import { startUpload } from "@/lib/server/submissions";

/**
 * POST /uploads: start a marketplace upload. Takes the attribution and the list of files (role, name,
 * size); answers with the submission id and one short-lived upload URL per file. Signed-in users only.
 */
export async function POST(request: Request) {
  const guard = await requireUser(request);
  if (!guard.ok) return guard.response;
  const limited = (await limit(`upload:start:${guard.user.id}`, 10, 60 * 60)) ?? (await limit(`upload:day:${guard.user.id}`, 20, 60 * 60 * 24));
  if (limited) return limited;
  const body = await readJson(request);
  if (!body.ok) return body.response;
  const result = await startUpload(guard.user, body.body);
  if (!result.ok) return error(result.status, result.message, { errors: result.errors });
  return json(result.value, { status: 201 });
}
