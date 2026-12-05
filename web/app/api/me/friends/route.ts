import { listFollows } from "@/lib/server/profiles";
import { allowOnly, json, personJson, withDevice } from "@/lib/server/players-api";

/** GET api.riffover.com/me/friends: people the signed-in player follows who follow back. */
export const GET = withDevice("friends:read", async ({ url }, caller) =>
  json({ items: (await listFollows(caller.userId, "following")).filter((p) => p.mutual).map((p) => personJson(p, url)) }),
);

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
