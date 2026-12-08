import { allowOnly, json, personJson, withDevice } from "@/lib/server/players-api";
import { displayCode, listFollowedShares, shareUrl } from "@/lib/server/shares";

/**
 * GET api.riffover.com/me/following/shares: people the signed-in player follows who share their songs with
 * followers, by display name, each with the share to add as a source.
 */
export const GET = withDevice("friends:read", async ({ url }, caller) =>
  json({
    items: (await listFollowedShares(caller.userId)).map((p) => ({
      ...personJson(p, url),
      share: { name: p.share.name, url: shareUrl(p.share.code), code: p.share.code, display_code: displayCode(p.share.code) },
    })),
  }),
);

export const { OPTIONS, HEAD, POST, PUT, PATCH, DELETE } = allowOnly(["GET"]);
