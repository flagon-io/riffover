import { listFollows } from "@/lib/server/profiles";
import { allowOnly, json, personJson, withDevice } from "@/lib/server/players-api";

/** GET api.riffover.com/me/followers: who follows the signed-in player (friend: they follow back). */
export const GET = withDevice("friends:read", async ({ url }, caller) => json({ items: (await listFollows(caller.userId, "followers")).map((p) => personJson(p, url)) }));

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
