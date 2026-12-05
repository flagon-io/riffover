import { apiUrl, json, methodNotAllowed, preflight, route } from "@/lib/api";

/**
 * GET api.riffover.com: the API's resources, like GitHub's root: one absolute *_url per entry point,
 * named by what it returns (releases_url, charts_url, …). Only API resources belong here, not the
 * website's pages. Add each one as it ships, and to docs/api.md.
 */
const resources = (request: Request): Record<string, string> => ({
  // Riffover's official source (docs/search-protocol.md): the manifest, then /songs, /match, /suggest, /browse.
  discover_url: apiUrl(request, "/discover"),
});

export const GET = route(({ request }) => json(resources(request), { headers: { "cache-control": "public, max-age=60, s-maxage=60" } }));
export const OPTIONS = preflight(["GET", "HEAD", "OPTIONS"]);

const notAllowed = methodNotAllowed(["GET", "HEAD", "OPTIONS"]);
export { notAllowed as POST, notAllowed as PUT, notAllowed as PATCH, notAllowed as DELETE };
