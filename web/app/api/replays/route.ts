import { refreshGravatarLater } from "@/lib/server/avatars";
import { ingestReplay, readReplayBody } from "@/lib/server/scores";
import { allowOnly, error, json, playJson, throttle, withDevice } from "@/lib/server/players-api";

/**
 * POST api.riffover.com/replays: upload a replay (docs/accounts-and-scores.md). The server re-judges it and
 * answers the play it recorded: its own score, never the game's. 201 for a new play, 200 when this replay was
 * uploaded before. JSON, optionally gzip (Content-Encoding: gzip), up to 4 MB.
 */
export const POST = withDevice("scores:write", async ({ request, url }, caller) => {
  const limited = await throttle(`replays:${caller.userId}`, 120, 60 * 60);
  if (limited) return limited;
  const body = await readReplayBody(request);
  if (!body.ok) return error(body.status, body.message);
  const r = await ingestReplay(caller.userId, body.body);
  // Players who only ever play from the game still get their Gravatar on the boards (checked at most weekly).
  refreshGravatarLater(caller.userId);
  if (!r.ok) return error(r.status, r.message, { errors: r.errors });
  return json({ ...playJson(r.value, url), rank: r.value.rank, personal_best: r.value.personalBest }, { status: r.created ? 201 : 200 });
});

export const { OPTIONS, GET, HEAD, PUT, PATCH, DELETE } = allowOnly(["POST"]);
