import { removeInvite } from "@/lib/server/invites";
import { allowOnly, error, segment, withDevice } from "@/lib/server/players-api";

/** DELETE api.riffover.com/me/invites/{id}: the recipient dismisses (or accepted) an invite; the sender takes it back. */
export const DELETE = withDevice("friends:read", async ({ request }, caller) => {
  if (!(await removeInvite(caller.userId, segment(request, "invites")))) return error(404, "No invite by that id.");
  return new Response(null, { status: 204 });
});

export const { OPTIONS, GET, HEAD, POST, PUT, PATCH } = allowOnly(["DELETE"]);
