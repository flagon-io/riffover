import { readJson } from "@/lib/server/http";
import { allowOnly, error, json, throttle, withDevice } from "@/lib/server/players-api";
import { parseSync, sync } from "@/lib/server/songlists";

/**
 * POST api.riffover.com/me/songlists/sync: the game's favorites and songlists (docs/api.md). It sends what
 * changed since it last synced and `since`, the highest rev it has; the server keeps the newest of each row
 * (last write wins by `updated_at`) and answers every row written after `since`, its own edits included.
 */
export const POST = withDevice("library:write", async ({ request }, caller) => {
  const limited = await throttle(`songlists:${caller.userId}`, 600, 60 * 60);
  if (limited) return limited;
  const read = await readJson(request, 4 * 1024 * 1024);
  if (!read.ok) return read.response;
  const parsed = parseSync(read.body);
  if (!parsed.ok) return error(parsed.status, parsed.message, { errors: parsed.errors });
  return json(await sync(caller.userId, parsed.value));
});

export const { OPTIONS, GET, HEAD, PUT, PATCH, DELETE } = allowOnly(["POST"]);
