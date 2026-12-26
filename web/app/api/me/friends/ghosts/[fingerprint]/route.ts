import { isFingerprint } from "@/lib/scores/chart";
import { allowOnly, error, json, segment, throttle, withDevice } from "@/lib/server/players-api";
import { friendGhost } from "@/lib/server/scores";

/**
 * GET api.riffover.com/me/friends/ghosts/{fingerprint}?above=<score>: a friend's best run on a chart part, to race:
 * the one just above `above` (the caller's best), else the best of them all. Only its score over time, as
 * [milliseconds of song, score] steps: never the replay. 404 when no friend has played it.
 */
export const GET = withDevice("friends:read", async ({ request, url }, caller) => {
  const limited = await throttle(`ghosts:${caller.userId}`, 600, 60 * 60);
  if (limited) return limited;
  const fp = segment(request, "ghosts");
  if (!isFingerprint(fp)) return error(404, "Not Found");
  const above = Math.max(0, Math.floor(Number(new URL(request.url).searchParams.get("above")) || 0));
  const ghost = await friendGhost(caller.userId, fp, above);
  if (!ghost) return error(404, "None of your friends have a run on that chart.");
  return json(
    { player: { username: ghost.username, display_name: ghost.displayName, url: url(`/players/${ghost.username}`) }, score: ghost.score, steps: ghost.steps },
    { headers: { "cache-control": "no-store" } },
  );
});

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
