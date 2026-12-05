import { route } from "@/lib/api";
import { leaderboard, songBoards } from "@/lib/server/scores";
import { allowOnly, boardJson, error, json } from "@/lib/server/players-api";

const SONG = /^(official:[a-z0-9][a-z0-9-]{0,63}|community:[0-9a-f-]{36})$/;

/** GET api.riffover.com/leaderboards?song=official:<id>: a song's ranked parts, each with its top five. */
export const GET = route(async ({ request, url }) => {
  const song = new URL(request.url).searchParams.get("song") ?? "";
  if (!SONG.test(song)) return error(422, "Some fields need fixing.", { errors: { song: ["must be official:<catalog id> or community:<listing id>"] } });
  const boards = await songBoards(song);
  const items = [];
  for (const b of boards)
    items.push({ fingerprint: b.fingerprint, instrument: b.instrument, difficulty: b.difficulty, url: url(`/leaderboards/${b.fingerprint}`), top: (await leaderboard(b.fingerprint, { limit: 5 })).map((e) => boardJson(e, url)) });
  return json({ song, items }, { headers: { "cache-control": "public, max-age=30, s-maxage=30" } });
});

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
