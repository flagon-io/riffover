import { followUser, unfollowUser } from "@/lib/server/profiles";
import { allowOnly, error, segment, withDevice } from "@/lib/server/players-api";

/** PUT / DELETE api.riffover.com/me/following/{username}: follow or unfollow a player from the game. */
export const PUT = withDevice("friends:read", async ({ request }, caller) => {
  const r = await followUser(caller.userId, segment(request, "following"));
  if (!r.ok) return error(r.message === "No player by that name." ? 404 : 422, r.message ?? "Couldn't follow.");
  return new Response(null, { status: 204 });
});

export const DELETE = withDevice("friends:read", async ({ request }, caller) => {
  if (!(await unfollowUser(caller.userId, segment(request, "following")))) return error(404, "No player by that name.");
  return new Response(null, { status: 204 });
});

export const { OPTIONS, GET, HEAD, POST, PATCH } = allowOnly(["PUT", "DELETE"]);
