import { issuesToErrors } from "@/lib/explore/package";
import { readJson } from "@/lib/server/http";
import { allowOnly, error, json, withDevice } from "@/lib/server/players-api";
import { getOrCreateShare, sharePatchSchema, shareJson, updateShare } from "@/lib/server/shares";

/*
 * api.riffover.com/me/share: the signed-in player's shared songs (docs/api.md): the code friends add in EXPLORE,
 * the address the rooms relay serves it at, the name friends see and whether followers see it. Made on the
 * first GET. The relay calls GET with the sharer's token to learn which code it's serving.
 */

const NO_PLAYER = () => error(404, "No player by that name.");

export const GET = withDevice("profile:read", async (_ctx, caller) => {
  const share = await getOrCreateShare(caller.userId);
  return share ? json(shareJson(share)) : NO_PLAYER();
});

export const PATCH = withDevice("profile:read", async ({ request }, caller) => {
  const read = await readJson(request);
  if (!read.ok) return read.response;
  const parsed = sharePatchSchema.safeParse(read.body);
  if (!parsed.success) return error(422, "The given data was invalid.", { errors: issuesToErrors(parsed.error) });
  const share = await updateShare(caller.userId, parsed.data);
  return share ? json(shareJson(share)) : NO_PLAYER();
});

export const { OPTIONS, HEAD, POST, PUT, DELETE } = allowOnly(["GET", "PATCH"]);
