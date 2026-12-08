import { issuesToErrors } from "@/lib/explore/package";
import { readJson } from "@/lib/server/http";
import { inviteSchema, listInvites, sendInvite } from "@/lib/server/invites";
import { allowOnly, error, inviteJson, json, withDevice } from "@/lib/server/players-api";
import { hit } from "@/lib/server/rate-limit";

/*
 * api.riffover.com/me/invites: room invites between friends (docs/api.md). POST invites a friend into the caller's
 * online room; GET lists the invites the caller has, which their game shows for 10 minutes.
 */

export const GET = withDevice("friends:read", async ({ url }, caller) => json({ items: (await listInvites(caller.userId)).map((i) => inviteJson(i, url)) }));

export const POST = withDevice("friends:read", async ({ request, url }, caller) => {
  const limited = await hit(`invite:${caller.userId}`, 20, 60);
  if (!limited.ok) return error(429, "Slow down.", { headers: { "retry-after": String(limited.retryAfterSec) } });
  const read = await readJson(request);
  if (!read.ok) return read.response;
  const parsed = inviteSchema.safeParse(read.body);
  if (!parsed.success) return error(422, "The given data was invalid.", { errors: issuesToErrors(parsed.error) });
  const sent = await sendInvite(caller.userId, parsed.data);
  if (!sent.ok) return error(sent.status, sent.message);
  return json(inviteJson(sent.invite, url), { status: 201 });
});

export const { OPTIONS, HEAD, PUT, PATCH, DELETE } = allowOnly(["GET", "POST"]);
