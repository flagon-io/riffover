import { route } from "@/lib/api";
import { siteOrigin } from "@/lib/server/devices";
import { findProfile } from "@/lib/server/profiles";
import { profileStats } from "@/lib/server/scores";
import { allowOnly, error, json, profileJson, segment } from "@/lib/server/players-api";

/** GET api.riffover.com/players/{username}: a public profile. A private one answers only the name. */
export const GET = route(async ({ request, url }) => {
  const found = await findProfile(segment(request, "players"));
  if (found.kind === "moved") return new Response(null, { status: 308, headers: { location: url(`/players/${found.username}`) } });
  if (found.kind === "missing") return error(404, "Not Found");
  const p = found.profile;
  return json(profileJson(p, p.isPublic ? await profileStats(p.id) : null, url, siteOrigin(request)), { headers: { "cache-control": "public, max-age=30, s-maxage=30" } });
});

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
