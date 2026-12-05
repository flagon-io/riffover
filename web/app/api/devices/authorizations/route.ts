import { route } from "@/lib/api";
import { startAuthorization } from "@/lib/server/devices";
import { allowOnly, clientIp, error, json, throttle } from "@/lib/server/players-api";
import { readJson } from "@/lib/server/http";

/**
 * POST api.riffover.com/devices/authorizations: the game starts signing in (OAuth 2.0 device authorization,
 * RFC 8628). Body: { device_name, platform }. Answers the device_code to poll /devices/tokens with, the
 * user_code to show, and the page to approve it at (verification_uri_complete has the code filled in).
 */
export const POST = route(async ({ request }) => {
  const limited = await throttle(`device-start:${clientIp(request)}`, 10, 10 * 60);
  if (limited) return limited;
  const body = await readJson(request);
  if (!body.ok) return body.response;
  const started = await startAuthorization(request, (body.body ?? {}) as Record<string, unknown>);
  if ("error" in started) return error(422, "Some fields need fixing.", { errors: started.error });
  return json(started, { status: 201 });
});

export const { OPTIONS, GET, HEAD, PUT, PATCH, DELETE } = allowOnly(["POST"]);
