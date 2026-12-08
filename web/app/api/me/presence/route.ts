import { issuesToErrors } from "@/lib/explore/package";
import { readJson } from "@/lib/server/http";
import { allowOnly, error, json, withDevice } from "@/lib/server/players-api";
import { getPresence, presenceJson, presenceSchema, setPresence, signOff } from "@/lib/server/presence";
import { hit } from "@/lib/server/rate-limit";

/*
 * api.riffover.com/me/presence: who's online, for friends (docs/api.md). The game PUTs what the player is doing
 * about once a minute while it runs, and DELETEs when it closes. Friends see it in /me/friends; nobody else does.
 */

export const GET = withDevice("friends:read", async (_ctx, caller) => json(presenceJson(await getPresence(caller.userId))));

export const PUT = withDevice("friends:read", async ({ request }, caller) => {
  // A minute apart normally, sooner when the player starts a song or joins a room; never a flood.
  const limited = await hit(`presence:${caller.userId}`, 30, 60);
  if (!limited.ok) return error(429, "Slow down.", { headers: { "retry-after": String(limited.retryAfterSec) } });
  const read = await readJson(request);
  if (!read.ok) return read.response;
  const parsed = presenceSchema.safeParse(read.body);
  if (!parsed.success) return error(422, "The given data was invalid.", { errors: issuesToErrors(parsed.error) });
  await setPresence(caller.userId, parsed.data);
  return new Response(null, { status: 204 });
});

export const DELETE = withDevice("friends:read", async (_ctx, caller) => {
  await signOff(caller.userId);
  return new Response(null, { status: 204 });
});

export const { OPTIONS, HEAD, POST, PATCH } = allowOnly(["GET", "PUT", "DELETE"]);
