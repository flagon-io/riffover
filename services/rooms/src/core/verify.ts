/** Who a game sign-in token belongs to, or null to treat the PC as a guest. Never throws for a bad token. */
export type Verify = (token: string) => Promise<{ name: string } | null>;

/** Nobody is signed in: every PC is a guest. */
export const guestsOnly: Verify = async () => null;

type Fetch = (input: string, init: { headers: Record<string, string>; signal?: AbortSignal }) => Promise<{
  ok: boolean;
  json(): Promise<unknown>;
}>;

/**
 * Asks the Riffover API who a token is: `GET <api>/me` with the bearer token, taking `display_name`
 * (else `username`). With no API configured, or the API refusing the token or not answering, the PC is a
 * guest.
 */
export function apiVerify(api: string | undefined, fetchImpl: Fetch = fetch, timeoutMs = 5000): Verify {
  const base = api?.trim().replace(/\/+$/, "");
  if (!base) return guestsOnly;
  return async (token) => {
    try {
      const response = await fetchImpl(`${base}/me`, {
        headers: { Authorization: `Bearer ${token}`, Accept: "application/json" },
        signal: AbortSignal.timeout(timeoutMs),
      });
      if (!response.ok) return null;
      const body = (await response.json()) as { display_name?: unknown; username?: unknown } | null;
      const pick = (v: unknown) => (typeof v === "string" && v.trim().length > 0 ? v.trim() : null);
      const name = pick(body?.display_name) ?? pick(body?.username);
      return name ? { name } : null;
    } catch {
      return null;
    }
  };
}

/**
 * How a relay checks PCs, from its environment's RIFFOVER_API: tokens are checked against that API, and opening
 * a room then needs an account. With no API (local development) everyone is a guest and anyone may open a room.
 */
export function authFromApi(
  api: string | undefined,
  fetchImpl?: Fetch,
): { verify: Verify; requireAccountToOpen: boolean } {
  const configured = Boolean(api?.trim());
  return { verify: apiVerify(api, fetchImpl), requireAccountToOpen: configured };
}
