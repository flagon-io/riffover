import { siteOrigin } from "@/lib/server/explore-api";
import { readJson } from "@/lib/server/http";
import { allowOnly, error, json, throttle, withDevice } from "@/lib/server/players-api";
import { listPublished, MAX_BODY_BYTES, parsePublish, publishChart, publishedJson } from "@/lib/server/published-charts";

/**
 * api.riffover.com/me/charts: charts the player published from the game's STUDIO (docs/api.md#publishing-charts).
 * GET lists them, so the game can say which version is on Explore and whether a newer one is waiting. POST
 * publishes a version of a chart, or updates the listing the player already has for that song.
 */
export const GET = withDevice("charts:write", async ({ request }, caller) => {
    const limited = await throttle(`charts:read:${caller.userId}`, 600, 60 * 60);
    if (limited) return limited;
    const site = siteOrigin(request);
    return json({
        charts: (await listPublished(caller.userId)).map((c) => publishedJson(c, site)),
    });
});

export const POST = withDevice("charts:write", async ({ request }, caller) => {
    const limited = await throttle(`charts:publish:${caller.userId}`, 30, 60 * 60);
    if (limited) return limited;
    const read = await readJson(request, MAX_BODY_BYTES);
    if (!read.ok) return read.response;
    const parsed = parsePublish(read.body);
    if (!parsed.ok) return error(parsed.status, parsed.message, { errors: parsed.errors });
    const r = await publishChart(caller, parsed.value);
    if (!r.ok) return error(r.status, r.message, { errors: r.errors });
    return json(
        {
            ...publishedJson(r.chart, siteOrigin(request)),
            changed: r.changed,
            previous_version: r.previousVersion,
        },
        { status: r.created ? 201 : 200 },
    );
});

export const { OPTIONS, HEAD, PUT, PATCH, DELETE } = allowOnly(["GET", "POST"]);
