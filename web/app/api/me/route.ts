import { siteOrigin } from "@/lib/server/devices";
import { findProfile } from "@/lib/server/profiles";
import { profileStats } from "@/lib/server/scores";
import { allowOnly, error, json, profileJson, withDevice } from "@/lib/server/players-api";

/** GET api.riffover.com/me: the signed-in player's profile and stats (bearer token). */
export const GET = withDevice("profile:read", async ({ request, url }, caller) => {
  const found = await findProfile(caller.username);
  if (found.kind !== "found") return error(404, "Not Found");
  const body = profileJson(found.profile, await profileStats(found.profile.id, true), url, siteOrigin(request));
  return json({ ...body, scope: caller.scope.join(" ") });
});

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
