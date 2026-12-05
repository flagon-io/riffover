import { route } from "@/lib/api";
import { isFingerprint } from "@/lib/scores/chart";
import { authenticate } from "@/lib/server/devices";
import { leaderboard, rankedInfo } from "@/lib/server/scores";
import { allowOnly, boardJson, error, json, segment } from "@/lib/server/players-api";

/**
 * GET api.riffover.com/leaderboards/{fingerprint}?scope=friends&limit=50: a chart part's board, each player's
 * best. scope=friends (bearer token) narrows it to the caller and their friends.
 */
export const GET = route(async ({ request, url }) => {
  const fp = segment(request, "leaderboards");
  if (!isFingerprint(fp)) return error(404, "Not Found");
  const info = await rankedInfo(fp);
  if (!info) return error(404, "That chart has no leaderboard (it isn't a catalog song or an approved Discover upload).");
  const params = new URL(request.url).searchParams;
  const friends = params.get("scope") === "friends";
  const caller = friends ? await authenticate(request) : null;
  if (friends && !caller) return error(401, "The friends board needs a signed-in player (bearer token).");
  const limit = Math.max(1, Math.min(100, Number(params.get("limit")) || 50));
  const items = await leaderboard(fp, { viewerId: caller?.userId, friends, limit });
  return json(
    { fingerprint: fp, song: { ref: info.songRef, title: info.title, artist: info.artist }, instrument: info.instrument, difficulty: info.difficulty, items: items.map((e) => boardJson(e, url)) },
    { headers: { "cache-control": friends ? "no-store" : "public, max-age=30, s-maxage=30" } },
  );
});

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
