import { MAX_PING_BYTES, parsePing, toDataPoint } from "./ping.ts";

export interface Env {
  COUNTS: AnalyticsEngineDataset;
  LIMIT: RateLimit;
}

/** POST / with a ping: counted, 204. Nothing about the request itself (address, country, headers) is stored. */
export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    if (new URL(request.url).pathname !== "/") return new Response(null, { status: 404 });
    if (request.method !== "POST") return new Response(null, { status: 405, headers: { Allow: "POST" } });
    // Before reading: a body that doesn't say its size, or is too big, isn't the game's.
    const length = Number(request.headers.get("Content-Length") ?? Number.NaN);
    if (!(length > 0 && length <= MAX_PING_BYTES)) return new Response(null, { status: 413 });

    const { success } = await env.LIMIT.limit({ key: request.headers.get("CF-Connecting-IP") ?? "" });
    if (!success) return new Response(null, { status: 429 });

    const ping = parsePing(await request.text());
    if (!ping) return new Response(null, { status: 400 });
    env.COUNTS.writeDataPoint(toDataPoint(ping));
    return new Response(null, { status: 204 });
  },
} satisfies ExportedHandler<Env>;
