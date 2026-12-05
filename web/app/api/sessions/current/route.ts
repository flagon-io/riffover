import { signOutDevice } from "@/lib/server/devices";
import { allowOnly, withDevice } from "@/lib/server/players-api";

/** DELETE api.riffover.com/sessions/current: the game signs itself out (its tokens stop working). */
export const DELETE = withDevice("profile:read", async (_ctx, caller) => {
  await signOutDevice(caller.sessionId);
  return new Response(null, { status: 204 });
});

export const { OPTIONS, GET, HEAD, POST, PUT, PATCH } = allowOnly(["DELETE"]);
