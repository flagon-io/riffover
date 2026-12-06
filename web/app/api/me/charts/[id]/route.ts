import { allowOnly, error, segment, withDevice } from "@/lib/server/players-api";
import { unpublish } from "@/lib/server/published-charts";

/** DELETE api.riffover.com/me/charts/{id}: take a chart the player published off Explore, for good. */
export const DELETE = withDevice("charts:write", async ({ request }, caller) => {
    const id = segment(request, "charts");
    if (!/^[0-9a-f-]{36}$/i.test(id) || !(await unpublish(caller.userId, id.toLowerCase()))) return error(404, "You haven't published a chart with that id.");
    return new Response(null, { status: 204 });
});

export const { OPTIONS, GET, HEAD, POST, PUT, PATCH } = allowOnly(["DELETE"]);
