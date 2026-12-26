import { route } from "@/lib/api";
import { allowOnly, boardJson, error, json } from "@/lib/server/players-api";
import { weeklyBoard } from "@/lib/server/weekly";

/** GET api.riffover.com/leaderboards/week: this week's song and its top runs since Monday (UTC), on any part. */
export const GET = route(async ({ url }) => {
  const week = await weeklyBoard();
  if (!week) return error(503, "The song list can't be read right now. Try again in a while.");
  return json(
    {
      song: { ref: `official:${week.song.id}`, title: week.song.title, artist: week.song.artist },
      starts_at: week.start.toISOString(),
      ends_at: week.end.toISOString(),
      items: week.entries.map((e) => boardJson(e, url)),
    },
    { headers: { "cache-control": "public, max-age=60, s-maxage=60" } },
  );
});

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
