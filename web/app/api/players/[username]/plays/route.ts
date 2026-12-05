import { route } from "@/lib/api";
import { findProfile } from "@/lib/server/profiles";
import { profileStats } from "@/lib/server/scores";
import { allowOnly, error, json, playJson, segment } from "@/lib/server/players-api";

/** GET api.riffover.com/players/{username}/plays?sort=top|recent|personal: up to ten verified plays. */
export const GET = route(async ({ request, url }) => {
  const sort = new URL(request.url).searchParams.get("sort") ?? "recent";
  if (sort !== "top" && sort !== "recent" && sort !== "personal") return error(422, "Some fields need fixing.", { errors: { sort: ["must be top, recent or personal"] } });
  const found = await findProfile(segment(request, "players"));
  if (found.kind !== "found" || !found.profile.isPublic) return error(404, "Not Found");
  const stats = await profileStats(found.profile.id);
  return json({ items: stats[sort].map((p) => playJson(p, url)) }, { headers: { "cache-control": "public, max-age=30, s-maxage=30" } });
});

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
