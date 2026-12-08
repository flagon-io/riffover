import { allowOnly, error, json, throttle, withDevice } from "@/lib/server/players-api";
import { replaceShareCode, shareJson } from "@/lib/server/shares";

/** POST api.riffover.com/me/share/code: a new share code. The old one stops working at once. */
export const POST = withDevice("profile:read", async (_ctx, caller) => {
  const limited = await throttle(`share-code:${caller.userId}`, 10, 60 * 60);
  if (limited) return limited;
  const share = await replaceShareCode(caller.userId);
  return share ? json(shareJson(share)) : error(404, "No player by that name.");
});

export const { OPTIONS, GET, HEAD, PUT, PATCH, DELETE } = allowOnly(["POST"]);
