import { allowOnly, json, throttle, withDevice } from "@/lib/server/players-api";
import { changesSince } from "@/lib/server/songlists";

/** GET api.riffover.com/me/songlists: every list and song (tombstones too), like a sync from rev 0 that sends nothing. */
export const GET = withDevice(["library:write", "profile:read"], async (_ctx, caller) => {
  const limited = await throttle(`songlists:${caller.userId}`, 600, 60 * 60);
  if (limited) return limited;
  return json({ ...(await changesSince(caller.userId, 0)), skipped: 0 });
});

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
