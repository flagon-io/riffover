import { route } from "@/lib/api";
import { DEVICE_CODE_GRANT, exchangeDeviceCode, refresh } from "@/lib/server/devices";
import { allowOnly, clientIp, json, throttle } from "@/lib/server/players-api";
import { readJson } from "@/lib/server/http";

/**
 * POST api.riffover.com/devices/tokens: the game's tokens.
 * - { grant_type: "urn:ietf:params:oauth:grant-type:device_code", device_code }: poll until the player approves.
 *   400 with error "authorization_pending" (keep polling), "slow_down" (wait 5 s longer), "access_denied" or
 *   "expired_token" (start again).
 * - { grant_type: "refresh_token", refresh_token }: a new pair. Each refresh token works once; presenting an old
 *   one again signs the device out (error "invalid_grant").
 * Errors carry RFC 8628's `error` code alongside the API's `message`.
 */
export const POST = route(async ({ request }) => {
  const limited = await throttle(`device-token:${clientIp(request)}`, 120, 60);
  if (limited) return limited;
  const body = await readJson(request);
  if (!body.ok) return body.response;
  const b = (body.body ?? {}) as Record<string, unknown>;
  let result;
  if (b.grant_type === DEVICE_CODE_GRANT && typeof b.device_code === "string" && b.device_code.length <= 100) result = await exchangeDeviceCode(request, b.device_code);
  else if (b.grant_type === "refresh_token" && typeof b.refresh_token === "string" && b.refresh_token.length <= 200) result = await refresh(request, b.refresh_token);
  else return json({ message: `Send grant_type "${DEVICE_CODE_GRANT}" with device_code, or "refresh_token" with refresh_token.`, error: "unsupported_grant_type" }, { status: 400 });
  if ("error" in result) return json({ message: result.message, error: result.error }, { status: 400 });
  return json(result);
});

export const { OPTIONS, GET, HEAD, PUT, PATCH, DELETE } = allowOnly(["POST"]);
