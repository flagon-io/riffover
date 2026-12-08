import { route } from "@/lib/api";
import { parseVote, RATEABLE_ID, voteName } from "@riffover/source/ratings";
import { authenticate } from "@/lib/server/devices";
import { readJson } from "@/lib/server/http";
import { allowOnly, clientIp, error, json, segment, throttle, withDevice } from "@/lib/server/players-api";
import { castVote, clearVote, isListed, ratingOf, type RatingView, type VoteResult } from "@/lib/server/ratings";

/*
 * api.riffover.com/explore/{id}/rating: 👍/👎 on an Explore listing of Riffover's own source, {id} being
 * "official:<catalog id>" or "community:<listing id>" (URL-encoded or not). PUT {"vote":"up"|"down"} and
 * DELETE need the game's bearer token and a finished run of the chart (docs/api.md). GET answers the counts,
 * and the caller's own vote with a token.
 */

const NOT_LISTED = () => error(404, "That isn't a listing on Explore.");
const body = (id: string, r: RatingView) => json({ id, up: r.up, down: r.down, vote: voteName(r.vote) });

function answer(id: string, r: VoteResult) {
  if (r.ok) return body(id, r.rating);
  if (r.reason === "finish_a_run") return error(403, "Finish a run of this chart to rate it.", { code: "finish_a_run" });
  return NOT_LISTED();
}

const listingId = (request: Request) => segment(request, "explore");

export const GET = route(async ({ request }) => {
  const id = listingId(request);
  const signedIn = request.headers.has("authorization");
  const caller = signedIn ? await authenticate(request) : null;
  if (signedIn && !caller) return error(401, "Sign in from the game first, or the token has expired: refresh it.", { headers: { "www-authenticate": 'Bearer realm="riffover", error="invalid_token"' } });
  const limited = await throttle(caller ? `ratings-read:${caller.userId}` : `ratings-read-ip:${clientIp(request)}`, 600, 60 * 60);
  if (limited) return limited;
  if (!RATEABLE_ID.test(id) || !(await isListed(id))) return NOT_LISTED();
  return body(id, await ratingOf(id, caller?.userId ?? null));
});

export const PUT = withDevice("scores:write", async ({ request }, caller) => {
  const id = listingId(request);
  const limited = await throttle(`ratings:${caller.userId}`, 120, 60 * 60);
  if (limited) return limited;
  if (!RATEABLE_ID.test(id)) return NOT_LISTED();
  const read = await readJson(request);
  if (!read.ok) return read.response;
  const vote = parseVote((read.body as { vote?: unknown } | null)?.vote);
  if (vote === null) return error(422, "The given data was invalid.", { errors: { vote: ['must be "up" or "down"'] } });
  return answer(id, await castVote(caller.userId, id, vote));
});

export const DELETE = withDevice("scores:write", async ({ request }, caller) => {
  const id = listingId(request);
  const limited = await throttle(`ratings:${caller.userId}`, 120, 60 * 60);
  if (limited) return limited;
  if (!RATEABLE_ID.test(id)) return NOT_LISTED();
  return answer(id, await clearVote(caller.userId, id));
});

export const { OPTIONS, HEAD, POST, PATCH } = allowOnly(["GET", "PUT", "DELETE"]);
